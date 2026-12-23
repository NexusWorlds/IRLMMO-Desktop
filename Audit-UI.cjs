// No packages or network. Run from Build-Desktop.ps1 -Test or -Publish.
'use strict';
const fs=require('fs'), path=require('path');
const at=(...parts)=>path.resolve(__dirname,...parts);
const client=at('Client'), dir=at('Client/Content/ui'), editor=at('../IRLMMO.GameEditor/Source'),
    android=at('../IRLMMO.Android/app/src/main/assets/ui'), out=at('Client/bin/Release/net9.0-windows');
const read=p=>fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'');
const load=p=>JSON.parse(read(p));
const failures=[];
function ensure(condition,message){ if(!condition)failures.push(message); }
const files=p=>fs.readdirSync(p).filter(f=>f.endsWith('.json'));
// Android's JSON recipe browser and six other editor scenes ship in the debug source set.
const androidDebug=at('../IRLMMO.Android/app/src/debug/assets/ui');
const expected=new Set([...files(editor).filter(f=>/\.(editor|layout|component|actor-defaults)\.json$/.test(f)),...files(android),...files(androidDebug)]);
const inputs=[...new Set([...expected,...files(dir)])].sort();
const code=fs.readdirSync(client,{recursive:true}).filter(f=>/\.cs$/.test(f)&&!/(^|[\\/])(obj|bin|Content)[\\/]|Test(s)?\.cs$/.test(f))
    .map(f=>[f.replaceAll('\\','/'),read(at(client,f))]);
const docs={}, all=new Map(), native={}, extra=[], candidates=[];
const key=(file,id)=>file+'/'+id;
for(const file of inputs){
    const p=at(dir,file);
    ensure(expected.has(file),'Unexpected UI document '+file);
    if(!fs.existsSync(p)){failures.push('Missing import '+file);continue;}
    const d=docs[file]={sources:[],rows:[],refs:code.filter(([,src])=>src.includes('"'+file+'"')).map(([f])=>f)};
    for(const [name,root] of [['Editor',editor],['Android',android],['Android debug',androidDebug]]){
        const src=at(root,file);
        if(!fs.existsSync(src))continue;
        const match=fs.readFileSync(src).equals(fs.readFileSync(p));
        ensure(match,file+' differs from '+name);
        d.sources.push(name+(match?'':' MISMATCH'));
    }
    const doc=load(p);
    function walk(n,scene,parent,root=n.id){
        const k=key(file,n.id);
        ensure(n.id&&!all.has(k),'Duplicate or missing ID '+k);
        const row={file,id:n.id,scene,parent,root,kind:n.kind,binding:n.binding||'',hits:new Set(),screens:new Set()};
        d.rows.push(row);all.set(k,row);
        for(const child of n.children||[])walk(child,scene,n.id,root);
    }
    if(doc.nodes)for(const n of doc.nodes)walk(n,n.name||n.id,'');
    else if(file==='Tutorials.json')for(const t of doc.tutorials){
        extra.push([file,t.id,t.name,'Tutorial • no Windows player']);
        t.frames.forEach((frame,i)=>extra.push([file,t.id+' / '+(i+1),frame.name||t.name,'Frame • no Windows player']));
    }else if(file==='RadialMenu.editor.json'){
        for(const [k,v] of Object.entries(doc))if(k==='actions'||k==='colors'||k==='images'){
            for(const id of Object.keys(v))extra.push([file,k,id,'Custom radial renderer • per-key use unverified']);
        }else extra.push([file,k,'','Custom radial renderer • per-key use unverified']);
    }else if(file==='Combat.actor-defaults.json')for(const n of doc)extra.push([file,n.id,'','Editor defaults • no direct Windows reference']);
    else failures.push('Unclassified UI format '+file);
}
const controls=/\b(?:new\s+(?:TextBlock|Button|TextBox|CheckBox|PasswordBox|Slider|ComboBox|ListBox|ContextMenu|MenuItem|UniformGrid|ProgressBar|Window|Image|Canvas|Border|StackPanel|Grid|ScrollViewer)\b|(?:Button|Label|HomeRow|HomeText|MessageBox\.Show)\s*\(|\.Factories\s*\[[^\]\n]+\]|\.Draw(?:Text|Image|Rectangle|Ellipse|RoundedRectangle)\s*\()/g;
for(const [f,src] of code){
    for(const [index,line] of src.split(/\r?\n/).entries()){
        const matches=line.replace(/\/\/.*$/,'').match(controls)||[];
        for(const raw of matches){
            const k=f+' / '+raw.replace(/\s+/g,' ');
            native[k]=(native[k]||0)+1;
            candidates.push([f,index+1,raw]);
        }
    }
}
const contract=load(at('UiContract.json'));
for(const [id,signature] of Object.entries(contract.bindings)){
    const row=all.get(id);
    ensure(row&&[row.root,row.kind,row.binding].join(' ')===signature,'Editor scene, type or binding changed for '+id);
}
for(const [scene,hits] of Object.entries(contract.scenes)){
    ensure(hits.length>0,'No required elements for '+scene);
    for(const hit of hits)ensure(Object.hasOwn(contract.bindings,hit.split(' ')[0]),'Unreviewed binding in '+scene+' / '+hit);
}
for(const f of fs.readdirSync(client,{recursive:true}).filter(f=>/\.xaml$/i.test(f)&&!/(^|[\\/])(obj|bin|Content)[\\/]/.test(f))){
    const src=read(at(client,f));
    ensure(f==='App.xaml'&&!/<(?:\w+:)?(?:Button|TextBox|TextBlock|Image|Grid|UserControl|Window|ListView|ComboBox)\b/.test(src),'Review native XAML screen '+f);
}
for(const [k,n] of Object.entries(native))ensure(n<=(contract.native[k]||0),'Review new native UI or factory '+k+' ('+n+')');
for(const file of Object.keys(contract.review))ensure(inputs.includes(file),'Previously reviewed document missing '+file);
for(const file of inputs)ensure(Object.hasOwn(contract.review,file),'Review new document '+file);
function done(){
    console.log(inputs.length+' documents, '+Object.values(docs).filter(d=>d.sources.some(s=>s.startsWith('Android'))).length+' Android assets, '+all.size+' editor nodes.');
    if(failures.length){console.error(failures.slice(0,25).join('\n'));process.exitCode=1;}
}
if(process.argv.includes('--source')){done();return;}
const trace=load(at(out,'ui-audit.json'));
const observed=new Map(), custom=[], unmapped=[];
const outputUi=process.argv.includes('--published')?at('artifacts/win-x64/Content/ui'):at(out,'Content/ui');
// Audit the actual shipped pack and restore only the original image bytes for comparison.
const crypto=require('node:crypto'),zlib=require('node:zlib');
const iconPack=fs.readFileSync(at(outputUi,'../packs/inventory.irlpak'));
const sha256=b=>crypto.createHash('sha256').update(b).digest('hex');
const catalog=fs.readFileSync(at(outputUi,'../packs/client.irlpak'));
ensure(catalog.subarray(0,8).toString()==='IRDATA01' && sha256(catalog)===read(at('Client/Content/packs/client.sha256')).trim(),'Incorrect client pack');
const rawCatalog=zlib.inflateSync(catalog.subarray(12),{maxOutputLength:16*1024*1024});
ensure(rawCatalog.length===catalog.readUInt32LE(8),'Truncated client catalog');
const docsByPath=JSON.parse(rawCatalog);
const packaged=f=>Buffer.from(docsByPath[f],'base64');
ensure(packaged('test_dungeon/layout.sha256').toString()===sha256(fs.readFileSync(at('Client/Content/test_dungeon/dungeon.json'))),'Staff dungeon hash changed');
ensure(packaged('client-settings.json').equals(fs.readFileSync(at('Client/client-settings.json'))),'Wrong packaged settings');
ensure(files(outputUi).length===1 && read(at(outputUi,'Account.editor.json'))==='{}','Unexpected loose editor content');
ensure(sha256(iconPack)===read(at('../IRLMMO.Android/config/inventory.sha256')).trim(),'Incorrect inventory pack');
const icons=new Map();
let offset=12;
for(let i=0;i<iconPack.readUInt32BE(8);i++){
    const key=iconPack.subarray(offset,offset+32).toString('hex');
    const size=iconPack.readUInt32BE(offset+36);
    icons.set(key,iconPack.subarray(offset+40,offset+40+size));
    offset+=40+size;
}
for(const name of ['bell_wreath','garland','stockings','lights'])
    ensure(icons.has(sha256('inventory/icon_tree_'+name)),'Missing project icon '+name);
for(const id of ['snow','frame','scarf','hat','heart'])
    ensure(icons.has(sha256('inventory/icon_material_frostlight_'+id)),'Missing Snowman item '+id);
ensure(icons.size===489&&icons.has(sha256('inventory/icon_frostlight_bell'))&&offset===iconPack.length,'Invalid inventory pack index');
// Comparing the restored UI alone would also accept an unmodified source copy.
const rawIcons=new Set(Array.from(icons.values(),bytes=>sha256(zlib.inflateSync(bytes,{maxOutputLength:8388608}))));
// Every authored item key must reach the same packed image as the Android resolver,
// including aliases that formerly pointed at a loose resource.
const resolver=read(at(android,'../../java/com/nexusworlds/irlmmo/InventoryIconResolver.kt'));
const aliases=read(at(android,'../../res/values-nodpi/drawable_image_aliases.xml'));
const aliasMap=new Map(Array.from(aliases.matchAll(/<item[^>]*name="(\w+)"[^>]*>\s*@drawable\/(\w+)/g),m=>[m[1],m[2]]));
const artMap=JSON.parse(packaged('art-index.json').toString().replace(/^\uFEFF/,''));
let mapped=0;
for(const [,item,drawable] of resolver.matchAll(/"([^"\r\n]+)"\s+to\s+R\.drawable\.(\w+)/g)){
    let key=drawable;
    const seen=new Set();
    while(aliasMap.has(key)){
        if(seen.has(key))throw new Error('Cyclic drawable alias '+key);
        seen.add(key);
        key=aliasMap.get(key);
    }
    ensure(artMap[item]===key && icons.has(sha256('inventory/'+key)), 'Inventory mapping mismatch for '+item);
    mapped++;
}
ensure(mapped>=662,'Missing inventory mappings');
console.log(mapped+' Android inventory mappings verified.');
const mediaRoot=at(outputUi,'../packs');
const mediaEntries=new Map();
const authoredMedia=new Map();
const mainRoot=at(android,'../..');
for(const dir of ['drawable','drawable-nodpi']){
    const root=at(mainRoot,'res',dir);
    for(const file of fs.readdirSync(root)){
        const {name,ext}=path.parse(file);
        if(icons.has(sha256('inventory/'+name)))continue;
        authoredMedia.set((ext==='.xml'?'vector/':'art/')+name,at(root,file));
    }
}
for(const file of ['catalog.json',...Array.from({length:16},(_,i)=>'page'+i+'.json')]){
    authoredMedia.set('furniture/'+file,at(mainRoot,'assets','furniture',file));
}
for(const folder of ['dungeon_tilesets','test_dungeon/assets']){
    const root=at(mainRoot,'assets',folder);
    for(const file of fs.readdirSync(root,{recursive:true}).filter(f=>f.endsWith('.png')))
        authoredMedia.set(folder+'/'+file.replaceAll('\\','/'),at(root,file));
}
const verifiedMedia=new Set();
const nextOffsets={};
const archives={};
for(const row of read(at(mediaRoot,'media.index')).trimEnd().split('\n').slice(1)){
    const [group,key,start,size,length,digest]=row.split('|');
    const archive=archives[group]??=fs.readFileSync(at(mediaRoot,group+'.irlpak'));
    ensure(archive.subarray(0,5).toString()==='IRMM1' && +start===(nextOffsets[group]??5),'Invalid media offset '+key);
    nextOffsets[group]=+start + +size;
    const stored=archive.subarray(+start,nextOffsets[group]);
    ensure(sha256(stored)===digest && !mediaEntries.has(key),'Damaged or duplicate media '+key);
    mediaEntries.set(key,stored);
    if(!key.startsWith('audio/')){
        const raw=zlib.inflateSync(stored,{maxOutputLength:33554432});
        ensure(raw.length===+length,'Invalid media size '+key);
        if(key.startsWith('media/'))ensure(key==='media/'+sha256(raw),'Invalid editor image '+key);
        else {
            ensure(authoredMedia.has(key) && raw.equals(fs.readFileSync(authoredMedia.get(key))),'Stale or unknown packed art '+key);
            verifiedMedia.add(key);
        }
    }
}
for(const [group,data] of Object.entries(archives))ensure(data.length===nextOffsets[group],'Trailing data in '+group);
for(const key of authoredMedia.keys())ensure(verifiedMedia.has(key),'Missing packed art '+key);
for(const file of fs.readdirSync(at(mainRoot,'res/raw'))){
    const name=path.parse(file).name;
    const key='audio/'+name+(name.startsWith('music_')?'/0':'');
    ensure(mediaEntries.has(key),'Missing sound '+name);
}
console.log(verifiedMedia.size+' Android raster, vector and dungeon sources verified.');
let packedImages=0;
function restored(file){
    const text=packaged('ui/'+file).toString('utf8');
    for(const [,image] of text.matchAll(/"([A-Za-z0-9+/]{100,}={0,2})"/g))
        ensure(!rawIcons.has(sha256(Buffer.from(image,'base64'))),'Loose inventory image in '+file);
    ensure(!/"(?:iVBORw0KGgo|UklGR|\/9j\/)[a-zA-Z0-9+/]+={0,2}"/.test(text),'Unpacked UI image in '+file);
    return Buffer.from(text.replace(/"@(media\/[a-f0-9]{64})"/g,(_,key)=>{
        packedImages++;
        return '"'+zlib.inflateSync(mediaEntries.get(key),{maxOutputLength:33554432}).toString('base64')+'"';
    }).replace(/"@(inventory\/[a-z0-9_]+)"/g,(_,key)=>{
        packedImages++;
        return '"'+zlib.inflateSync(icons.get(sha256(key)),{maxOutputLength:8388608}).toString('base64')+'"';
    }));
}
const builtUi=Object.keys(docsByPath).filter(k=>k.startsWith('ui/')).map(k=>k.slice(3));
for(const f of new Set([...inputs,...builtUi])){
    ensure(inputs.includes(f)&&builtUi.includes(f)&&fs.existsSync(at(dir,f))&&restored(f).equals(fs.readFileSync(at(dir,f))),'Stale or missing built UI '+f);
}
console.log(packedImages+' packed UI images restored for exact source comparison.');
for(const capture of trace.captures){
    const name=capture.name.replace(/^smoke-|\.(png)$/g,'');
    for(const [parent,count] of Object.entries(capture.native))custom.push([name,parent,count]);
    for(const {Doc,Id,Kind} of capture.nodes){
        const k=key(Doc,Id.split('.runtime.')[0]);
        const row=all.get(k);
        if(!row){unmapped.push([name,Doc,Id,Kind]);continue;}
        row.screens.add(name);row.hits.add(Kind);
        if(!observed.has(name))observed.set(name,new Set());
        observed.get(name).add(k+' '+Kind);
    }
}
for(const {Doc,Id,Kind} of trace.lookups){
    ensure(Kind!=='missing','Missing runtime node '+key(Doc,Id));
    const row=all.get(key(Doc,Id));
    if(row&&!row.hits.size)row.hits.add('lookup only');
}
for(const [scene,requirements] of Object.entries(contract.scenes)){
    for(const entry of requirements)ensure(observed.get(scene)?.has(entry),'Missing required binding in '+scene+' / '+entry);
}
for(const [scene,hits] of observed){
    ensure(Object.hasOwn(contract.scenes,scene),'New fixture needs binding review '+scene);
    for(const hit of hits)ensure(Object.hasOwn(contract.bindings,hit.split(' ')[0]),'Review newly rendered element in '+scene+' / '+hit);
}
const rows=[...all.values()], seen=rows.filter(r=>r.screens.size);
const count=(list,type)=>list.filter(r=>r.hits.has(type)).length;
console.log(trace.captures.length+' captures, '+observed.size+' distinct fixture names, '+seen.length+' distinct editor nodes observed in '+new Set(seen.map(r=>r.file)).size+' documents, '+count(rows,'lookup only')+' lookup only, '+rows.filter(r=>!r.hits.size).length+' unobserved, '+unmapped.length+' generated occurrences.');
console.log('By renderer (can overlap)',Object.fromEntries(['shared','collection','factory','role','control'].map(k=>[k,count(seen,k)])));
ensure(trace.checkedButtons?.includes('Windows.editor.json/ui16Body')&&!trace.wrongInk?.length,'Expected button caption ink check failed');
const usedDocs=new Set(seen.map(r=>r.file));
function scope(row){
    if(row.screens.size)return 'observed';
    if(!usedDocs.has(row.file))return 'no document capture';
    let p=row,hasParent=false;
    while(p.parent){
        p=all.get(key(row.file,p.parent));
        if(p.hits.has('factory'))return 'inside factory';
        if(p.hits.has('collection'))return 'inside collection';
        if(p.screens.size)hasParent=true;
    }
    return hasParent?'inside observed tree':'no ancestor captured';
}
console.log('Scope',rows.reduce((out,row)=>{const k=scope(row);out[k]=(out[k]||0)+1;return out},{}));
const sections=[
 ['Documents',['File','Exact sources','Seen / nodes','Code references','Review'],Object.entries(docs).map(([f,d])=>[f,d.sources.join(' + '),d.rows.filter(r=>r.screens.size).length+' / '+d.rows.length,d.refs.join(', ')||'No literal reference',contract.review[f]])],
 ['Elements',['File','Root','Parent','ID','Kind','Binding','Evidence','Scope','Screens'],rows.map(r=>[r.file,r.scene,r.parent,r.id,r.kind,r.binding,[...r.hits].join(', ')||'unobserved',scope(r),[...r.screens].sort().join(', ')])],
 ['Other data',['File','Key','Entry','Review'],extra],
 ['Native children',['Screen','Nearest binding / control','Count'],custom],
 ['Generated IDs',['Screen','File','Runtime ID','Renderer'],unmapped],
 ['Source review',['File','Line','Native call or factory'],candidates],
 ['Failures',['Reason'],failures.map(x=>[x])]
];
const header=seen.length+' of '+all.size+' named nodes observed across '+trace.captures.length+' captures • '+count(rows,'lookup only')+' lookup only • '+rows.filter(r=>!r.hits.size).length+' unobserved • '+failures.length+' gate failures';
const html=`<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>IRLMMO • Windows UI audit</title>
<style>body{margin:26px;font:15px/1.5 system-ui;background:#101c28;color:#e6edf1}h1{color:#f2cf8b;margin:0}p{max-width:1050px}b{color:#80e3cc}button,input,select{padding:8px;background:#21384e;color:white;border:1px solid #587288;border-radius:6px;margin:3px}button:disabled{opacity:.4}table{border-collapse:collapse;width:100%;font-size:14px}th{background:#25445f;position:sticky;top:0}td,th{text-align:left;padding:8px;vertical-align:top;border-bottom:1px solid #344554;max-width:450px;overflow-wrap:anywhere}tr:nth-child(even){background:#17293a}td:first-child{color:#f3d59d}#nav{margin:12px 0}input{width:min(33vw,400px)}</style>
<h1>Windows UI audit</h1><p><b>${header}</b></p>
<p>Source comparison checks every imported JSON byte against the editor, Android where available, and Release output after resolving packed image references. A screen counts when the offline WPF tree contains an element for its ID. Scrolled children can be off screen. A match does not certify visual or behavioral parity.</p>
<p><b>Shared</b> uses the common renderer. <b>Collection</b> repeats a template. <b>Control</b> hosts a platform control. <b>Role</b> uses a scoped editor style on a dynamic row. <b>Factory</b> can replace entire contents. <b>Lookup only</b> means code requested the node without rendered evidence. <b>Unobserved</b> includes conditional and unported elements. Repeated runtime suffixes are grouped with their source ID.</p>
<p>Native children and source calls are review candidates, including legitimate Android-style drawing. Generated IDs have no exact imported match. Counts exclude standalone data definitions shown in Other data.</p>
<div id="nav"><select id="tab"></select> <input placeholder="Filter by file, ID, screen or status" id="query"> <button id="back">Previous</button><button id="next">Next</button> <span id="total"></span></div><table id="results"></table>
<script>
const sections=${JSON.stringify(sections).replaceAll('<','\\u003c')};
const get=id=>document.getElementById(id),tab=get('tab'),query=get('query'),table=get('results');
sections.forEach(([name,cols,rows],i)=>tab.add(new Option(name+' ('+rows.length+')',i)));
let page=0;
function draw(){
const [,cols,data]=sections[+tab.value],terms=query.value.toLowerCase().trim().split(/\\s+/);
const rows=data.filter(r=>terms.every(t=>r.join(' ').toLowerCase().includes(t)));
const start=page*100;
get('total').textContent=(rows.length?start+1:0)+'–'+Math.min(start+100,rows.length)+' of '+rows.length;
get('back').disabled=!page;get('next').disabled=start+100>=rows.length;table.replaceChildren();
[cols,...rows.slice(start,start+100)].forEach((record,i)=>{const tr=table.insertRow();for(const value of record){const cell=document.createElement(i?'td':'th');cell.textContent=value;tr.append(cell)}});
}
tab.onchange=()=>{page=0;query.value='';draw()};query.oninput=()=>{page=0;draw()};
get('back').onclick=()=>{page--;draw()};get('next').onclick=()=>{page++;draw()};draw();
</script>`;
fs.writeFileSync(at('UI-AUDIT.html'),html);
done();

