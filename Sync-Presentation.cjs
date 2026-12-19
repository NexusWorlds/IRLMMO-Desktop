const fs=require('fs'),path=require('path');
const src=process.argv[2],out=process.argv[3];
const load=f=>fs.readFileSync(path.join(src,f+'.kt'),'utf8');
const v=load('CombatVfx').replace(/\/\/[^\n]*/g,'');
const table=(regex,text=v)=>Object.fromEntries([...text.matchAll(regex)].map(m=>[m[1],m[2]]));
const sizes=table(/const val (\w+) = (\d+)f/g), colors=table(/private val (\w+) = 0xFF([0-9A-Fa-f]{6})\.toInt\(\)/g);
const sheets={},profiles={},sounds={};
for(const m of v.matchAll(/CombatVfxDefinition\((\w+),\s*(EXTENDED_ROOT \+ )?"([^"]+)",\s*(\d+),\s*(\d+)f,\s*SizeDp\.(\w+),\s*CombatVfxBlendMode.ADDITIVE([^)]*)\)/g)){
 const [,key,ext,asset,count,fps,size,tail]=m;
 const opts=table(/(\w+) = (\d+)/g,tail);
 const file=(ext?'combat_vfx/magus_extended/':'')+asset;
 if(!fs.existsSync(path.join(process.argv[4],file))||!sizes[size])throw Error(file);
 sheets[key]={file,count:+count,fps:+fps,size:+sizes[size],offset:+(tail.match(/^,\s*(-?\d+)f/)?.[1]||0),cols:+(opts.columns||5),width:+(opts.frameWidthPx||192),height:+(opts.frameHeightPx||192),start:+(opts.sustainedLoopStartFrame||0),end:+(opts.sustainedLoopEndFrameExclusive||count)};
}
for(const m of v.matchAll(/private val (\w+Profiles): Map<String, List<CombatVfxCue>> = mapOf\(([\s\S]*?)\n    \)/g)){
 const group=profiles[m[1]]={};
 for(const row of m[2].split(/(?="\w+" to listOf\()/)){
  if(!row.trim())continue;
  const id=row.match(/^"(\w+)"/)?.[1]; if(!id)throw Error(row);
  group[id]=[...row.matchAll(/(actor|target)Cue\(CombatVfxCatalog\.(\w+)([^)]*)\)/g)].map(([,role,key,args])=>{
    const tint=args.match(/^,\s*(\w+)(?:,|$)/)?.[1];
    if(!sheets[key]||tint&&!colors[tint])throw Error(row);
    return {role,key,tint:tint?colors[tint]:null,delay:+(args.match(/delayMilliseconds = (\d+)L/)?.[1]||0)};
  });
  if(!group[id].length)throw Error(row);
 }
}
for(const file of ['GameEffectPlayer','GameplayAudioController']){
 for(const [,name,key,gain] of load(file).matchAll(/^\s*([A-Z_]+)\(R\.raw\.(\w+), ([\d.]+)f\)/gm)){
  if(Object.hasOwn(sounds,name))throw Error('Duplicate Android sound name in UI and combat tables: '+name);
  sounds[name]={key,gain:+gain};
 }
}
const mechanics={};
for(const [,name,args] of v.matchAll(/"(\w+)" to CombatEncounterMechanicVfxProfile\(([^)]*)\)/g)){
 const fields={icon:args.match(/iconResId = R\.drawable\.(\w+)/)?.[1]??'ability_necromancer_command_undead_violet'};
 for(const [,role,key] of args.matchAll(/(\w+)EffectId = CombatVfxCatalog\.(\w+)/g))fields[role]={key,tint:colors[args.match(new RegExp(role+'TintColor = (\\w+)'))?.[1]]};
 mechanics[name]=fields;
}
if(Object.keys(sheets).length!==34||Object.keys(profiles).length!==4||Object.keys(sounds).length<34)throw Error('Android catalogue changed. Review before importing.');
const sets={};
for(const [,name,body] of load("CombatCastPresentation").matchAll(/val (\w+) = setOf\(([^)]*)\)/g))
 sets["cast_"+name]=[...body.matchAll(/"(\w+)"/g)].map(m=>m[1]);
for(const [,name,body] of v.matchAll(/private val (\w+) = setOf\(([^)]*)\)/g))
 sets[name]=[...body.matchAll(/"(\w+)"/g)].map(m=>m[1]);
// Keep all cloud positions, periods, drift and opacity tied to Android's overlay.
const fog=Array.from(load('WorldEventFogOverlayView').matchAll(/CloudSpec\(CloudKind\.(\w+),([^)]+)\)/g),
 ([,kind,values])=>[kind.toLowerCase(),...values.split(',').map(x=>Number(x.trim().replace(/_/g,'').replace(/[fL]$/,'')))]);
if(!fog.length||fog.some(r=>r.length!==12||!r.slice(1).every(Number.isFinite))) throw Error('Unknown WorldEventFogOverlayView spec');
fs.writeFileSync(path.join(out,'combat-presentation.json'),JSON.stringify({sheets,profiles,colors,sounds,mechanics,sets,fog},null,2));
console.log('Android presentation',Object.keys(sheets).length,Object.entries(profiles).map(([k,v])=>[k,Object.keys(v).length]),Object.keys(sounds).length);
