// Only renderer inputs belong in a distribution. Build from the original sync tree.
const fs=require('node:fs'), path=require('node:path'), crypto=require('node:crypto'), zlib=require('node:zlib');
const client=path.join(__dirname,'Client');
const source=path.join(client,'Content');
const bytes=file=>fs.readFileSync(path.join(source,file));
const sha=data=>crypto.createHash('sha256').update(data).digest('hex');
const data=Object.create(null);
function add(key,value){
    if(data[key]!=null)throw Error('Duplicate client entry '+key);
    data[key]=value.toString('base64');
}
const pick=(row,fields)=>Object.fromEntries(fields.split(' ').filter(k=>Object.hasOwn(row,k)).map(k=>[k,row[k]]));
const json=file=>JSON.parse(bytes(file).toString('utf8').replace(/^\uFEFF/,''));
function renderInputs(){
    const layout='test_dungeon/dungeon.json', linked='test_dungeon/linked-content.json';
    const raw=json(layout), map=raw.dungeon;
    // The staff protocol identifies the exact original bytes, including line endings.
    // Never transmit a new hash for the projection or carry server rule tables.
    const projected=pick(map,'name width height metersPerTile');
    projected.tiles=map.tiles.map(t=>pick(t,'cell layer assetId index collisionOverride impassableTerrain walkableSurface shadowOverWalls animation'));
    projected.objects=map.objects.map(o=>pick(o,'id name kind cell contentId assetId spriteIndex blocksMovement interactable level startsAs scale animation verticalOffsetTiles spriteTiles'));
    const assets=raw.assets.map(a=>pick(a,'id file tileWidth tileHeight columns'));
    const definitions=json(linked).definitions.map(d=>({
        id:d.id,record:pick(d.record,'id visualAssetKey role description greeting appearance')
    }));
    const geometry={dungeon:projected,assets};
    for(const [file,value] of [[layout,geometry],[linked,{definitions}]]){
        const text=JSON.stringify(value);
        if(/"(?:reward\w*|loot|gold|experience|stats|server\w*|encounters?|mechanics|abilities|phases|difficulty|[a-z]+Multiplier|admission|quests|shop)"\s*:/i.test(text))
            throw Error('Unexpected rule field in '+file);
        add(file,Buffer.from(text));
    }
    add('test_dungeon/layout.sha256',Buffer.from(sha(bytes(layout))));
}
renderInputs();
for(const file of ['HomeArt.json','MerrickLines.json','art-index.json','baseline.json','combat-presentation.json',
    'creature-spine-frames/index.json','creatures/creature_visual_catalog.json','dungeon_tilesets/stone_dungeon_01/tileset.json',
    'SnowgroundsGuide.json','guild-hall-v1.json','skill-presentation.json','DiscordPresenceLines.txt'])add(file,bytes(file));
add('client-settings.json',fs.readFileSync(path.join(client,'client-settings.json')));
for(const file of fs.readdirSync(path.join(source,'packs/media/ui')).sort()){
    if(file.endsWith('.json'))add('ui/'+file,bytes('packs/media/ui/'+file));
}
for(const part of ['layers.dat','pine.png','garland.png','lights.png','bell_wreath.png','stockings.png','gifts.png','star.png'])add('project/'+part,bytes('packs/project/'+part));
const output=path.join(source,'packs');
function emit(file,value){
    const p=path.join(output,file);
    if(!fs.existsSync(p)||!fs.readFileSync(p).equals(value))fs.writeFileSync(p,value);
}
function encode(entries){
const raw=Buffer.from(JSON.stringify(entries));
if(raw.length>16*1024*1024)throw Error('Client data exceeds the decompression limit');
const header=Buffer.alloc(12);
header.write('IRDATA01');
header.writeUInt32LE(raw.length,8);
return Buffer.concat([header,zlib.deflateSync(raw,{level:9})]);
}
// Independent updates never include endpoints, game tables or dungeon data.
emit('layouts.irlpak',encode(Object.fromEntries(Object.entries(data).filter(([k])=>k.startsWith('ui/')))));
const pack=encode(data);
emit('client.irlpak',pack);
emit('client.sha256',Buffer.from(sha(pack)));
// The 0.0.86 updater checks for these two paths before it starts the new client.
for(const name of ['empty-settings','empty-account'])emit(name,Buffer.from('{}'));
console.log('Packed '+Object.keys(data).length+' client entries, '+pack.length+' bytes.');