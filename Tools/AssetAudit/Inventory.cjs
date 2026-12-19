'use strict';
// Read-only inventory. Never emit media bytes, embedded payloads or a release package.
const fs = require('node:fs'), path = require('node:path'), crypto = require('node:crypto');
const out = path.resolve(process.argv[2]);
const src = 'IRLMMO.Android/app/src', desktop = 'IRLMMO.Desktop', root = desktop+'/Client/Content';
const load = p => fs.readFileSync(p,'utf8').replace(/^\uFEFF/, '');
const hash = data => crypto.createHash('sha256').update(data).digest('hex');
const std = p => p.replaceAll('\\','/');
const files = p => fs.readdirSync(p,{recursive:true,withFileTypes:true}).filter(e=>e.isFile())
    .map(e=>std(path.relative(p,path.join(e.parentPath,e.name)))).sort();
const rows = [], embedded = [], calls = [], issues = [];
const issue = (type,file,detail) => issues.push({type,file,detail});
function table(name,items) {
    const keys = Object.keys(items[0]||{status:''});
    const cell = x => {
        const v = String(x??'');
        if(/[\t\r\n]/.test(v)) throw Error('Unsafe field in '+name);
        return /^[=+\-@]/.test(v) ? "'"+v : v;
    };
    fs.writeFileSync(path.join(out,name+'.tsv'),[keys.join('\t'),...items.map(r=>keys.map(k=>cell(r[k])).join('\t'))].join('\n')+'\n');
}
function indexBy(items,key) {
    const m=new Map();
    for(const item of items) {
        const id=key(item);
        if(!m.has(id))m.set(id,[]);
        m.get(id).push(item);
    }
    return m;
}
function kind(p) {
    if(/(?:^|\/)(?:ASSET_NOTICE|SPINE_RUNTIMES_LICENSE|License-Notices)\.txt$/i.test(p)) return 'Notices';
    if(/^(?:spine-runtime|discord-sdk)\//.test(p)) return 'Runtime';
    if(/(?:_report|asset_manifest)\.json$/.test(p)) return 'Review metadata';
    if(/^res(?:-catalogue)?\/(values|xml)/.test(p))return 'Android XML';
    if(/^res(?:-catalogue)?\/drawable/.test(p)&&p.endsWith('.xml'))return 'Android vectors';
    if(/^res(?:-catalogue)?\/drawable|^art\//.test(p))return 'Artwork';
    if(/^res\/raw\/|^audio\//.test(p))return /\/music_/.test(p)?'Music':'Sound effects';
    const group=p.replace(/^assets\//,'').split('/')[0];
    return ({avatar:'Avatar',creatures:'Creatures',ui:'UI',combat_vfx:'Effects',fantasy:'World manifests',
        'creature-spine-frames':'Baked frames',dungeon_tilesets:'Dungeon tiles',test_dungeon:'Authored dungeon'})[group]||'Other';
}
function examineJson(row,data) {
    const visit=(v,key)=>{
        if(v && typeof v==='object') {
            for (const [k,x] of Object.entries(v)) visit(x,key+'/'+k);
        } else if(typeof v==='string' && v.length>=64) {
            const encoded=v.replace(/^data:image\/[^;]+;base64,/, '');
            if(!/^(iVBORw0KGgo|UklGR|\/9j\/|R0lGOD|Qk[0-9a-zA-Z])/.test(encoded)){
                if(key.startsWith('/images/'))issue('Unknown embedded format',row.path,key);
                return;
            }
            const bytes=Buffer.from(encoded,'base64');
            const type=bytes.subarray(1,4).toString()==='PNG'?'png':bytes.subarray(8,12).toString()==='WEBP'?'webp':
                bytes[0]===255&&bytes[1]===216?'jpg':bytes.subarray(0,3).toString()==='GIF'?'gif':'';
            if(type)embedded.push({platform:row.platform,container:row.path,key,type,bytes:bytes.length,sha256:hash(bytes)});
        }
    };
    visit(JSON.parse(data.toString('utf8').replace(/^\uFEFF/,'')),'');
}
function scan(platform,base,prefix='') {
    for(const file of files(base)) {
        const data=fs.readFileSync(base+'/'+file), p=prefix+file;
        const row={platform,path:p,group:kind(p),bytes:data.length,sha256:hash(data)};
        rows.push(row);
        if(file.endsWith('.json') && platform!=='Windows output')examineJson(row,data);
        if(/\.(bak|zip|psd|kra|unitypackage|spine|orig|tmp|pfx|pem|key|jks)$/i.test(p))issue('Unexpected extension',p,platform);
        if(file.endsWith('.atlas') && platform!=='Windows output'){
            const lines=data.toString().split(/\r?\n/);
            for(let i=0;i<lines.length;i++) {
                const page=lines[i].trim();
                if(!/\.(png|jpg|webp)$/i.test(page)||i>0&&lines[i-1].trim())continue;
                const full=path.join(base,path.dirname(file),page);
                if(!fs.existsSync(full))issue('Missing atlas page',p,page);
                if(platform==='Windows' && page.endsWith('.webp') && !fs.existsSync(full+'.png'))issue('Missing adapter PNG',p,page);
            }
        }
    }
}
for (const folder of ['assets','res','res-catalogue'])scan('Android main',src+'/main/'+folder,folder+'/');
if(fs.existsSync(src+'/debug/assets')) scan('Android debug only',src+'/debug/assets','assets/');
if(fs.existsSync('IRLMMO.Android/app/discord-sdk/assets'))scan('Android Discord option','IRLMMO.Android/app/discord-sdk/assets','assets/');
scan('Windows',root);
const bin=desktop+'/Client/bin/Release/net9.0-windows/Content';
if(fs.existsSync(bin)) scan('Windows output',bin);
else issue('Missing desktop output',bin,'Build Release for comparison');
const android=rows.filter(r=>r.platform==='Android main'), win=rows.filter(r=>r.platform==='Windows');
const windowsOutput=rows.filter(r=>r.platform==='Windows output');
const winPaths=new Map(win.map(x=>[x.path,x])), builtPaths=new Map(windowsOutput.map(x=>[x.path,x]));
const effectPin=load('IRLMMO.Android/config/combat-vfx.sha256').trim();
const packFile='packs/combat-vfx.irlpak';
if(winPaths.get(packFile)?.sha256!==effectPin)issue('Missing or wrong pack',packFile,'Run Sync-Content.ps1 -EffectsOnly');
const effectHashes=new Set(android.filter(x=>x.path.startsWith('assets/combat_vfx/')).map(x=>x.sha256));
for(const x of windowsOutput)if(effectHashes.has(x.sha256))issue('Loose Windows effect',x.path,'Check build or publish exclusions');
for(const p of new Set([...winPaths.keys(),...builtPaths.keys()])){
    if(p.startsWith('combat_vfx/') || p.startsWith('packs/')){
        if(builtPaths.has(p))issue('Unexpected loose pack input',p,'Windows embeds the pack in the assembly');
        continue;
    }
    if(winPaths.get(p)?.sha256!==builtPaths.get(p)?.sha256)issue('Windows output drift',p,!winPaths.has(p)?'output only':!builtPaths.has(p)?'source only':'different bytes');
}
const groupHash=items=>indexBy(items,x=>x.sha256);
const androidHashes=groupHash(android),winHashes=groupHash(win);
const desktopNames=new Set(win.filter(r=>r.path.startsWith('art/')).map(r=>path.parse(r.path).name));
const aliasFile=src+'/main/res/values-nodpi/drawable_image_aliases.xml';
const aliases=[...load(aliasFile).matchAll(/<item type="drawable" name="([^"]+)">@drawable\/([^<]+)<\/item>/g)];
const drawableNames=new Set(android.filter(r=>/\/drawable/.test(r.path)).map(r=>path.parse(r.path).name));
for(const [,a] of aliases)drawableNames.add(a);
for(const [,a,b] of aliases)if(!drawableNames.has(b))issue('Android alias target absent',a,b);
const artIndex=JSON.parse(load(root+'/art-index.json'));
for(const [a,b] of Object.entries(artIndex)) if(!desktopNames.has(b))issue('Review Windows art mapping',a,b);
const androidPaths=new Map(rows.filter(r=>r.platform.startsWith('Android')).map(x=>[x.path,x]));
const ui=win.filter(x=>x.group==='UI').map(x=>{
    const counterpart=androidPaths.get('assets/'+x.path);
    const editor='IRLMMO.GameEditor/Source/'+path.basename(x.path);
    const same=counterpart?.sha256===x.sha256;
    if(counterpart&&!same)issue('UI content mismatch',x.path,counterpart.platform);
    return {document:path.basename(x.path),android:counterpart?.platform||'Not in Android assets',
        androidIdentical:counterpart?same:'n/a',editorIdentical:fs.existsSync(editor)?hash(fs.readFileSync(editor))===x.sha256:'n/a',
        embedded:embedded.filter(e=>e.platform==='Windows'&&e.container===x.path).length};
});
for(const [key,list] of indexBy(rows,r=>r.platform+':'+r.path.toLowerCase()))
    if(list.length>1)issue('Case collision',key,list.length);
for(const r of [...win,...android])r.otherPlatformMatches=(r.platform==='Windows'?androidHashes:winHashes).get(r.sha256)?.length||0;
for(const r of embedded)r.looseFile=(r.platform==='Windows'?winHashes:androidHashes).get(r.sha256)?.[0]?.path||'';
const sum=items=>items.reduce((n,x)=>n+x.bytes,0);
function totals(items){
    const unique=[...groupHash(items).values()].map(g=>g[0]);
    return {files:items.length,bytes:sum(items),distinct:unique.length,duplicateBytes:sum(items)-sum(unique),
        commonBytes:sum(unique.filter(x=>x.otherPlatformMatches))};
}
const groups=[];
for(const [platform,items] of indexBy(rows,r=>r.platform)) {
    for(const [group,entries] of indexBy(items,r=>r.group))groups.push({platform,group,...totals(entries)});
}

const catalogue=JSON.parse(load(root+'/creatures/creature_visual_catalog.json')).entries;
const frames=JSON.parse(load(root+'/creature-spine-frames/index.json')).entries;
const rigKeys=new Set(catalogue.filter(r=>r.renderer==='spine').map(r=>r.visualAssetKey));
const verifyArt=(row,asset,isFrame=false)=>{
    const p=row.assetRoot+'/'+asset;
    if(!winPaths.has(p))issue('Windows creature reference missing',row.visualAssetKey,p);
    if(!isFrame && !androidPaths.has('assets/'+p))issue('Android creature reference missing',row.visualAssetKey,p);
};
for (const row of catalogue) {
    if(row.renderer==='spine'){
        verifyArt(row,row.spine.atlas);
        verifyArt(row,row.spine.skeleton);
        const cached=frames.find(r=>r.visualAssetKey===row.visualAssetKey);
        for(const key of Object.keys(row.animations)){
            if(!cached?.animations?.[key]?.asset)issue('Missing desktop baked animation',row.visualAssetKey,key);
        }
    }else for(const anim of Object.values(row.animations))verifyArt(row,anim.asset);
}
for(const row of frames)for(const anim of Object.values(row.animations))verifyArt(row,anim.asset,true);
const soundPairs=[];
for (const entry of android.filter(x=>x.path.startsWith('res/raw/'))){
    const name=path.parse(entry.path);
    const target='audio/'+name.name+((name.ext==='.ogg'||!name.name.startsWith('music_'))?'.wav':name.ext);
    const other=winPaths.get(target);
    if(!other)issue('No Windows audio counterpart',entry.path,target);
    soundPairs.push({android:entry.path,desktop:target,androidBytes:entry.bytes,desktopBytes:other?.bytes,identical:other?.sha256===entry.sha256});
}
const imports = [];
for(const r of win) {
    const same=androidHashes.get(r.sha256);
    const alternative=androidPaths.get('assets/'+r.path);
    const origin=same?.[0] || (alternative?.sha256===r.sha256 ? alternative : null);
    imports.push({desktop:r.path,bytes:r.bytes,source:origin?.path||'',scope:origin?.platform||'check conversion or desktop input'});
}
table('audio',soundPairs);
table('origins',imports);

const bundled=[];
for(const report of process.argv.slice(3).concat('bundles.tsv')) {
    for(const line of load(path.join(out,report)).trim().split(/\r?\n/).slice(1)) {
        const [bundle,code,version,entry,bytes,compressed,sha256]=line.split('\t');
        bundled.push({bundle,code,version,entry,bytes:+bytes,compressed:+compressed,sha256});
    }
}
const bundles=[];
for(const [bundle,items] of indexBy(bundled,x=>x.bundle)){
    const entries=new Map(items.map(x=>[x.entry,x]));
    const effectPack=entries.get('base/assets/'+packFile);
    const verifiedEffects=effectPack?.sha256===effectPin;
    if(effectPack&&!verifiedEffects)issue('Unrecognized Android pack',bundle,effectPack.sha256);
    const looseEffects=items.filter(x=>effectHashes.has(x.sha256)||x.entry.startsWith('base/assets/combat_vfx/')).length;
    if(effectPack&&looseEffects)issue('Loose Android effect',bundle,looseEffects);
    const known=items.filter(x=>androidHashes.has(x.sha256));
    const list=items.filter(x=>x.entry.startsWith('base/assets/ui/'));
    for(const u of ui)u['build'+items[0].code]=entries.has('base/assets/ui/'+u.document)?'present':'absent';
    bundles.push({bundle,version:items[0].version,code:items[0].code,entries:items.length,
        ui:list.length,matchingAndroidFiles:known.length,matchingBytes:sum(known),
        verifiedEffects,looseEffects,
        assetsMissing:android.filter(x=>x.path.startsWith('assets/')&&!entries.has('base/'+x.path)&&
            !(verifiedEffects&&x.path.startsWith('assets/combat_vfx/'))).length,
        resourceXmlTransformed:android.filter(x=>x.path.startsWith('res/')&&x.path.endsWith('.xml')&&entries.has('base/'+x.path)&&x.sha256!==entries.get('base/'+x.path).sha256).length,
        assetsDifferent:android.filter(x=>x.path.startsWith('assets/')&&entries.has('base/'+x.path)&&x.sha256!==entries.get('base/'+x.path).sha256).length,
        audio:items.filter(x=>x.entry.startsWith('base/res/raw/')).length,
        images:items.filter(x=>/\.(png|webp|jpg)$/i.test(x.entry)).length});
}
const searches={
    android:{
        'asset read':/\bassets\.(?:open|openFd|list)\(|\bassetManager\.open\(/,
        'drawable ID':/\bR\.drawable\.\w+/,'raw ID':/\bR\.raw\.\w+/,
        'dynamic resource':/getIdentifier\(/,'embedded image':/Base64\.decode\(/,
        'Spine':/loadFromAssets|Atlas\.(?:load|from)|SkeletonData(?:Utils)?\.(?:load|from)|AndroidTextureAtlas|TextureAtlas\.load/,
        'audio':/openRawResource|SoundPool\.Builder|MediaPlayer\(|\.setDataSource\(|(?:pool|soundPool)\.load\(/,
        'debug condition':/BuildConfig\.DEBUG/
    },
    desktop:{
        'content root':/ClientSettings\.Installation|AndroidPresentation\.Root/,
        'file API':/File\.(?:ReadAll\w+|OpenRead|ReadLines|Exists)\(|new FileStream\(|ImageIO\.read|new FileHandle\(/,
        'embedded bytes':/Convert\.FromBase64String\(/,'music URI':/music\.Open\(/,
        'Spine':/TextureAtlasData\(|readSkeletonData\(|AvatarRenderer"|creature-spine-frames/,
        'release input':/CopyToPublishDirectory|Copy-Item|::Copy\(|WriteAll(?:Bytes|Text)\(/
    }
};
function code(platform,base,filter) {
    for(const name of files(base).filter(filter)){
        const file=base+'/'+name;
        if(platform==='android'&&name.endsWith('/SecureSessionStore.kt'))continue;
        load(file).split(/\r?\n/).forEach((line,i)=>{
            if(line.trimStart().startsWith('//'))return;
            for(const [kind,pattern] of Object.entries(searches[platform])){
                const match=line.match(pattern);
                if(match)calls.push({platform,file,line:i+1,kind,match:match[0]});
            }
        });
    }
}
for(const set of ['main','release','debug','discord','noDiscord'])code('android',src+'/'+set+'/java',n=>n.endsWith('.kt'));
code('desktop',desktop+'/Client',n=>!n.includes('/') && !/Tests?\.cs$/.test(n)&&/\.(cs|csproj)$/.test(n));
code('desktop',desktop+'/Renderer',n=>n.endsWith('.java'));
for(const name of ['Sync-Content.ps1','Sync-SkillContent.ps1','Sync-Presentation.ps1']){
    load(desktop+'/'+name).split(/\r?\n/).forEach((line,i)=>{
        const match=line.match(searches.desktop['release input']);
        if(match)calls.push({platform:'desktop',file:desktop+'/'+name,line:i+1,kind:'release input',match:match[0]});
    });
}
const summary={};
for (const [platform,items] of indexBy(rows,x=>x.platform)){
    const images=embedded.filter(x=>x.platform===platform);
    const loose=images.filter(x=>x.looseFile);
    summary[platform]={...totals(items),embedded:platform==='Windows output'?null:totals(images),embeddedIn:new Set(images.map(x=>x.container)).size,
        embeddedAlsoLoose:totals(loose)};
}
const debugUi=ui.filter(u=>u.android==='Android debug only').map(u=>u.document);
const stats={debugUi,summary,bundles,creatures:catalogue.length,spine:rigKeys.size,baked:frames.length,matchingUniqueFiles:[...androidHashes.keys()].filter(h=>winHashes.has(h)).length,drawableAliases:aliases.length,artMappings:Object.keys(artIndex).length,
    issues: Object.fromEntries([...indexBy(issues,i=>i.type)].map(([type,g])=>[type,g.length]))};
table('files',rows);table('embedded',embedded);table('groups',groups);table('ui',ui);
table('review',issues);table('references',calls);table('bundle-summary',bundles);
fs.writeFileSync(path.join(out,'summary.json'),JSON.stringify(stats,null,2)+'\n');
console.log(JSON.stringify(stats,null,2));
