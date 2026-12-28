import {spawn, execFileSync} from 'node:child_process';
import {mkdtempSync, mkdirSync, copyFileSync, writeFileSync, openSync, existsSync, cpSync,readFileSync} from 'node:fs';
import {join, resolve, basename} from 'node:path';
import {randomBytes} from 'node:crypto';
import {createServer} from 'node:net';
import {setTimeout as delay} from 'node:timers/promises';
import {strict as assert} from 'node:assert';
import {tmpdir} from 'node:os';

if (process.argv.length !== 5) throw Error('node integration/jellyfin.mjs JELLYFIN FFMPEG PLUGIN_DLL');
const [server,ffmpeg,dll] = process.argv.slice(2).map(p=>resolve(p));
assert([server,ffmpeg,dll].every(existsSync));
// Optional, explicitly supplied local test material. No models or pictures are fetched here.
const fixtures = process.env.SXR_FACE_FIXTURES ? resolve(process.env.SXR_FACE_FIXTURES) : '';
if (fixtures) {
    for (const file of ['venv','models','david1.jpg','david2.jpg'])
        assert.ok(existsSync(join(fixtures,file)),'SXR_FACE_FIXTURES is missing '+file);
}
const home = mkdtempSync(join(process.env.SXR_TEST_TMP || tmpdir(),'sxr-'));
console.log('Temporary server',home);
const movies = join(home,'movies');
const cfg = join(home,'config');
const plugins = join(home,'data','plugins',process.env.SXR_PLUGIN_DIR ? basename(resolve(process.env.SXR_PLUGIN_DIR)) : 'SmartXRay');
for (const path of [movies,cfg,plugins]) mkdirSync(path,{recursive:true});
if(process.env.SXR_PLUGIN_DIR) cpSync(resolve(process.env.SXR_PLUGIN_DIR),plugins,{recursive:true});
else {
    copyFileSync(dll,join(plugins,'Jellyfin.Plugin.SmartXRay.dll'));
    if (fixtures) {
        mkdirSync(join(plugins,'face-worker'));
        copyFileSync(new URL('../face-worker/worker.py',import.meta.url),join(plugins,'face-worker','worker.py'));
    }
}
if (fixtures) assert.ok(existsSync(join(plugins,'face-worker','worker.py')),'Missing packaged face worker');
const net = createServer().listen(0,'127.0.0.1');
await new Promise(r=>net.once('listening',r));
const port = net.address().port;
await new Promise(r=>net.close(r));
writeFileSync(join(cfg,'network.xml'), '<NetworkConfiguration><InternalHttpPort>'+port+'</InternalHttpPort><LocalNetworkAddresses><string>127.0.0.1</string></LocalNetworkAddresses><AutoDiscovery>false</AutoDiscovery><EnableRemoteAccess>false</EnableRemoteAccess><EnableUPnP>false</EnableUPnP></NetworkConfiguration>');
const base = 'http://127.0.0.1:'+port;
writeFileSync(join(cfg,'system.xml'),'<ServerConfiguration><ServerName>Demo</ServerName><PluginRepositories/><EnableExternalContentInSuggestions>false</EnableExternalContentInSuggestions></ServerConfiguration>');
const web=join(home,'web');
if(process.env.SXR_WEB_DIR) {
    cpSync(resolve(process.env.SXR_WEB_DIR),web,{recursive:true});
    const index=join(web,'index.html');
    writeFileSync(index,readFileSync(index,'utf8').replace('</body>','<script defer src="smart-xray.js"></script></body>'));
    copyFileSync(new URL('../src/Web/player.js',import.meta.url),join(web,'smart-xray.js'));
}
const movie = join(movies,'SXR Fixture (2020)');
const pattern="nullsrc=s=180x160:r=1:d=40,geq=lum='128+90*sin(13*floor(X/20)+47*floor(Y/20)+79*floor(N/5)+2*floor(X/20)*floor(Y/20)*floor(N/5))':cb=128:cr=128";
execFileSync(ffmpeg,['-loglevel','error','-f','lavfi','-i',pattern,'-f','lavfi','-i','anullsrc=d=40','-metadata:s:a:0','language=deu','-c:v','libx264','-g','1','-threads','1','-c:a','aac',movie+'.mp4'],{windowsHide:true});
writeFileSync(movie+'.nfo','<movie><title>SXR Fixture</title><actor><name>Test Cast</name><role>Test Role</role></actor></movie>');
const doc = {format:'smart-xray/1',edition:'Kino',durationMs:40000,source:'Test',people:[
  {key:'role',name:'Mira',role:'Navigatorin',voices:[{name:'Lea Winter',language:'deu',original:false,source:'Credits'},
    {name:'Ena Hoshi',language:'ja',original:true,source:'Credits'}]}],
  scenes:[{key:'role',startMs:1000,endMs:4000,confidence:1}]};
writeFileSync(movie+'.smartxray.json',JSON.stringify(doc));
if (fixtures) {
    const second=join(movies,'SXR Portrait (2021)');
    execFileSync(ffmpeg,['-nostdin','-v','error','-loop','1','-framerate','2','-i',join(fixtures,'david2.jpg'),
        '-t','40','-vf','scale=320:240','-c:v','libx264','-g','4','-pix_fmt','yuv420p','-threads','1',second+'.mp4'],
        {windowsHide:true});
    writeFileSync(second+'.nfo','<movie><title>SXR Portrait</title><actor><name>Second Cast</name><role>Second Role</role></actor></movie>');
}
const log = openSync(join(home,'server.log'),'w');
const child = spawn(server,[...(process.env.SXR_WEB_DIR?['--webdir',web]:['--nowebclient']),'--nonetchange','--datadir',join(home,'data'),'--configdir',cfg,'--cachedir',join(home,'cache'),'--logdir',join(home,'logs'),'--ffmpeg',ffmpeg],
    {windowsHide:true, cwd:home, stdio:['ignore',log,log],env:{...process.env,SMARTXRAY_URL:'',SMARTXRAY_TOKEN:'',SMARTXRAY_FACE_HOME:fixtures,
        HTTP_PROXY:'http://127.0.0.1:1',HTTPS_PROXY:'http://127.0.0.1:1',NO_PROXY:'localhost,127.0.0.1'}});
let token;
async function call(path, body=null, status=200, auth=token, method=null) {
    const headers = {'Content-Type':'application/json'};
    if(auth !== false) headers.Authorization = 'MediaBrowser Client="SmartXRay test", Device="test", DeviceId="sxr'+ (auth && auth!==token ? '2':'1') +'", Version="1"'+(auth?', Token="'+auth+'"':'');
    const res = await fetch(base+path,{method:method ?? (body===null?'GET':'POST'),headers,body:body===null?undefined:JSON.stringify(body),signal:AbortSignal.timeout(15000)});
    const text = await res.text();
    assert.equal(res.status,status,path+' '+res.status+' '+text.slice(0,200));
    return text && res.headers.get('content-type')?.includes('json') ? JSON.parse(text) : text;
}
async function wait(test) {
    for(let i=0;i<80;i++) {
        if(child.exitCode!=null) throw Error('Jellyfin exited, see server.log');
        const result = await test();
        if(result) return result;
        await delay(500);
    }
    throw Error('Timeout waiting for '+test);
}
async function verifyFaces(item) {
    const path='/SmartXRay/Items/'+item.Id;
    const initial=await call(path);
    assert.equal(initial.inScene,false);
    const person=initial.entries.find(entry=>entry.name==='Second Cast');
    const id=person?.imageId?.replaceAll('-','').toLowerCase();
    assert.match(id ?? '',/^[a-f0-9]{32}$/,'Missing local Jellyfin person ID');
    const portraits=join(home,'data','data','smart-xray','portraits');
    mkdirSync(portraits,{recursive:true});
    copyFileSync(join(fixtures,'david1.jpg'),join(portraits,id+'.jpg'));
    const before=await call('/SmartXRay/Admin');
    assert.equal(before.stats.faceReady,true,'Check models, Python environment and packaged worker');
    assert.equal(before.settings.faceRecognition,false);
    await call(path+'/Faces?positionMs=1000',{},409);
    const enabled={...before.settings,faceRecognition:true,faceFfmpeg:true};
    await call('/SmartXRay/Admin',enabled,204);
    const play={ItemId:item.Id,MediaSourceId:item.Id.replaceAll('-',''),PlayMethod:'DirectPlay',
        PositionTicks:10000000,PlaySessionId:randomBytes(16).toString('hex')};
    await wait(async()=> (await call('/SmartXRay/Admin')).stats.activeStreams===0);
    await call('/Sessions/Playing',play,204);
    try {
        // Poll stats alone. Neither a manual scan nor a player GET may be needed to trigger the job.
        const stats=await wait(async()=>{
            const {stats}=await call('/SmartXRay/Admin');
            return stats.faceWindows>before.stats.faceWindows && stats;
        });
        assert.ok(stats.faceMatches>before.stats.faceMatches,'Worker finished without an accepted match');
        const hit=await call(path+'?positionMs=1000');
        assert.equal(hit.inScene,true);
        const actor=hit.entries.find(entry=>entry.name==='Second Cast');
        assert.equal(actor?.source,'Lokaler Gesichtsabgleich · FFmpeg');
        assert.ok(actor.confidence>=enabled.faceThreshold && actor.confidence<=1);
        console.log('Playback-triggered FFmpeg face match OK, cosine',actor.confidence.toFixed(3));
    } finally { await call('/Sessions/Playing/Stopped',play,204); }
    await call(path+'/Faces?positionMs=2000',{},204);
    await call(path+'/Import',doc,204);
    const explicit=await call(path+'?positionMs=2000');
    assert.equal(explicit.inScene,true);
    assert.equal(explicit.entries.length,1);
    assert.equal(explicit.entries[0].name,'Mira');
    assert.equal(explicit.entries[0].source,doc.source);
    await call(path+'/Faces?positionMs=1000',{},409);
    await call('/SmartXRay/Admin',before.settings,204);
    console.log('Face window deduplication and import precedence OK');
}
async function localPortrait(itemId, name) {
    for(let i=0;i<80;i++) {
        const view=await call('/SmartXRay/Items/'+itemId);
        const entry=view.entries.find(entry=>entry.name===name);
        if(entry?.imageId) return entry.imageId.replaceAll('-','').toLowerCase();
        await delay(500);
    }
    throw Error('Missing local Jellyfin person ID for '+name);
}
function trickplayFor(item) {
    const map=item?.Trickplay;
    if(!map) return null;
    const byId=map[item.Id.replaceAll('-','')] ?? map[item.Id] ?? Object.values(map)[0];
    const resolutions=Object.values(byId ?? {});
    return resolutions.find(x=>x.Width===320) ?? resolutions.find(x=>x.Width>=128&&x.Height>=72) ?? null;
}
async function verifyTrickplayFace() {
    const root=join(home,'trick');
    const title=join(root,'SXR Trick (2023)');
    const before=await call('/SmartXRay/Admin');
    assert.equal(before.stats.faceReady,true,'Check models, Python environment and packaged worker');
    try {
        await call('/SmartXRay/Admin',{...before.settings,faceRecognition:true,faceFfmpeg:false},204);
        mkdirSync(root,{recursive:true});
        execFileSync(ffmpeg,['-nostdin','-v','error','-loop','1','-framerate','2','-i',join(fixtures,'david2.jpg'),
            '-t','40','-vf','scale=320:240','-c:v','libx264','-g','4','-pix_fmt','yuv420p','-threads','1',title+'.mp4'],
            {windowsHide:true});
        writeFileSync(title+'.nfo','<movie><title>SXR Trick</title><actor><name>Trick Cast</name><role>Trick Role</role></actor></movie>');
        await call('/Library/VirtualFolders?name=SXR Trick&collectionType=movies&refreshLibrary=true&paths='+encodeURIComponent(root),
            {LibraryOptions:{EnableTrickplayImageExtraction:true,ExtractTrickplayImagesDuringLibraryScan:true,SaveTrickplayWithMedia:false,
                TypeOptions:[{Type:'Movie',MetadataFetchers:[],ImageFetchers:[]}]}},204);
        let item;
        for(let i=0;i<120;i++) {
            const items=(await call('/Items?recursive=true&includeItemTypes=Movie&fields=People,Trickplay')).Items;
            item=items.find(x=>x.People?.some(p=>p.Name==='Trick Cast'));
            if(item) break;
            if(i%20===19) await call('/Library/Refresh',{},204);
            await delay(500);
        }
        assert.ok(item?.Id,'Trickplay test movie not found');
        let info=null;
        for(let i=0;i<120;i++) {
            const current=(await call('/Items?ids='+item.Id+'&fields=Trickplay')).Items?.[0];
            info=trickplayFor(current);
            if(info?.ThumbnailCount>1) break;
            await delay(500);
        }
        assert.ok(info?.ThumbnailCount>1,'Jellyfin did not generate usable trickplay metadata');
        assert.ok(info.Interval>=500&&info.Interval<=12000,'Unexpected trickplay interval: '+info.Interval);
        const position=Math.floor(info.Interval/2);
        const person=await localPortrait(item.Id,'Trick Cast');
        const portraits=join(home,'data','data','smart-xray','portraits');
        mkdirSync(portraits,{recursive:true});
        copyFileSync(join(fixtures,'david1.jpg'),join(portraits,person+'.jpg'));
        // A scan, selection and X-Ray read must not start expensive analysis by themselves.
        const general=await call('/SmartXRay/Items/'+item.Id+'?positionMs='+position);
        assert.equal(general.inScene,false,'Face recognition must wait for a playback or explicit request');
        const idle=(await call('/SmartXRay/Admin')).stats;
        assert.equal(idle.faceWindows,before.stats.faceWindows,'Library scan or X-Ray read enqueued a face window');
        assert.equal(idle.faceMatches,before.stats.faceMatches,'Library scan or X-Ray read analyzed faces');
        await call('/SmartXRay/Items/'+item.Id+'/Faces?positionMs='+position,{},202);
        const stats=await wait(async()=>{
            const {stats}=await call('/SmartXRay/Admin');
            return stats.faceWindows>before.stats.faceWindows&&stats.faceMatches>before.stats.faceMatches&&stats;
        },'trickplay-driven face match');
        const hit=await call('/SmartXRay/Items/'+item.Id+'?positionMs='+position);
        assert.equal(hit.inScene,true);
        const actor=hit.entries.find(entry=>entry.name==='Trick Cast');
        assert.equal(actor?.source,'Lokaler Gesichtsabgleich · Trickplay');
        assert.ok(actor.confidence>=before.settings.faceThreshold&&actor.confidence<=1);
        console.log('Trickplay-first face match OK without FFmpeg, cosine',actor.confidence.toFixed(3));
    } finally { await call('/SmartXRay/Admin',before.settings,204); }
}
async function verifyEpisodeFace() {
    const root=join(home,'shows');
    const show=join(root,'SXR Series (2022)');
    const season=join(show,'Season 1');
    mkdirSync(season,{recursive:true});
    const filename=join(season,'SXR Series (2022) S01E01');
    execFileSync(ffmpeg,['-nostdin','-v','error','-loop','1','-framerate','2','-i',join(fixtures,'david2.jpg'),
        '-t','40','-vf','scale=320:240','-c:v','libx264','-g','4','-pix_fmt','yuv420p','-threads','1',filename+'.mp4'],
        {windowsHide:true});
    writeFileSync(join(show,'tvshow.nfo'),
        '<tvshow><title>SXR Series</title><actor><name>Episode Cast</name><role>Episode Role</role></actor></tvshow>');
    writeFileSync(filename+'.nfo','<episodedetails><title>Pilot</title><season>1</season><episode>1</episode></episodedetails>');
    await call('/Library/VirtualFolders?name=SXR Shows&collectionType=tvshows&refreshLibrary=true&paths='+encodeURIComponent(root),
        {LibraryOptions:{TypeOptions:[{Type:'Series',MetadataFetchers:[],ImageFetchers:[]},
            {Type:'Season',MetadataFetchers:[],ImageFetchers:[]},{Type:'Episode',MetadataFetchers:[],ImageFetchers:[]}]}},204);
    let episode;
    for(let i=0;i<120;i++) {
        const items=(await call('/Items?recursive=true&includeItemTypes=Episode&fields=People')).Items;
        episode=items.find(x=>x.SeriesName==='SXR Series'&&x.RunTimeTicks>0);
        if(episode) break;
        if(i%20===19) await call('/Library/Refresh',{},204);
        await delay(500);
    }
    assert.ok(episode?.Id,'Series episode not found');
    const person=await localPortrait(episode.Id,'Episode Cast');
    const portraits=join(home,'data','data','smart-xray','portraits');
    mkdirSync(portraits,{recursive:true});
    copyFileSync(join(fixtures,'david1.jpg'),join(portraits,person+'.jpg'));
    const before=await call('/SmartXRay/Admin');
    assert.equal(before.stats.faceReady,true,'Check models, Python environment and packaged worker');
    try {
        await call('/SmartXRay/Admin',{...before.settings,faceRecognition:true,faceFfmpeg:true},204);
        await call('/SmartXRay/Items/'+episode.Id+'/Faces?positionMs=1000',{},202);
        const stats=await wait(async()=>{
            const {stats}=await call('/SmartXRay/Admin');
            return stats.faceWindows>before.stats.faceWindows&&stats.faceMatches>before.stats.faceMatches&&stats;
        },'episode face match');
        const hit=await call('/SmartXRay/Items/'+episode.Id+'?positionMs=1000');
        assert.equal(hit.inScene,true);
        const actor=hit.entries.find(entry=>entry.name==='Episode Cast');
        assert.equal(actor?.source,'Lokaler Gesichtsabgleich · FFmpeg');
        assert.ok(actor.confidence>=before.settings.faceThreshold&&actor.confidence<=1);
        console.log('Episode face match with series cast OK, cosine',actor.confidence.toFixed(3));
    } finally { await call('/SmartXRay/Admin',before.settings,204); }
}
async function verifyReferenceApi(item) {
    const admin=await call('/SmartXRay/Admin');
    assert.equal(admin.faceReferences.maxPerActor,8,'reference status is exposed without secrets');
    assert.equal(typeof admin.faceReferences.tmdbPermitted,'boolean');
    assert.equal(admin.faceReferences.tmdbConfigured,false);
    const list=await call('/SmartXRay/Items/'+item.Id+'/References');
    assert.equal(list.itemId,item.Id.replaceAll('-',''));
    assert.equal(list.maxReferencesPerActor,8);
    assert.equal(JSON.stringify(list).includes('file_name'),false,'no managed file name leaves the server');
    assert.equal(JSON.stringify(list).includes('smart-xray/references'),false,'no reference path leaves the server');
    const actor=list.actors.find(a=>a.name==='Test Cast');
    assert.ok(actor?.identity,'reference actor is missing');
    assert.ok(Array.isArray(actor.references)&&Array.isArray(actor.gaps));
    const path='/SmartXRay/References/'+encodeURIComponent(actor.identity);
    const image=readFileSync(join(fixtures,'david1.jpg')).toString('base64');
    // The rights confirmation is mandatory on the server, not only in the UI.
    await call(path,{name:actor.name,note:'Integration',image,rightsConfirmed:false},400);
    await call(path,{name:actor.name,note:'Integration',image,rightsConfirmed:true},204);
    let current=(await call('/SmartXRay/Items/'+item.Id+'/References')).actors.find(a=>a.identity===actor.identity);
    const uploaded=current.references.find(r=>r.source==='operator');
    assert.ok(uploaded?.id,'operator reference missing after upload');
    assert.equal(uploaded.rights,'operator-confirmed');
    assert.equal(uploaded.note,'Integration');
    assert.equal(current.gaps.length,0,'a usable operator reference closes the gap');
    // Only managed references can be deleted; the upload is removed with its file.
    await call(path+'/'+uploaded.id,null,204,token,'DELETE');
    current=(await call('/SmartXRay/Items/'+item.Id+'/References')).actors.find(a=>a.identity===actor.identity);
    assert.equal(current.references.some(r=>r.source==='operator'),false,'deleted operator reference is gone');
    // TMDB reference download is gated off without settings, environment attestation and a key.
    await call('/SmartXRay/Items/'+item.Id+'/References/Tmdb',{},409);
    assert.equal(JSON.stringify(current).includes('tmdb-written-permission-attested'),false);
    await call('/SmartXRay/References/Reset',{},204);
    console.log('Reference admin API, rights enforcement, upload, delete, gating and reset OK');
    return actor.identity;
}
try {
    const info = await wait(async()=>{try {const i=await call('/System/Info/Public');return i?.Version && i;}catch{return null;}});
    assert.equal(info.StartupWizardCompleted,false);
    console.log('Jellyfin',info.Version);
    const pw=randomBytes(24).toString('hex');
    await call('/Startup/User');
    await call('/Startup/User',{Name:'TestAdmin', Password:pw},204);
    await call('/Startup/Complete',{},204);
    token=(await call('/Users/AuthenticateByName',{Username:'TestAdmin',Pw:pw})).AccessToken;
    const plugin=(await call('/Plugins')).find(p=>p.Name==='Smart X-Ray');
    assert.equal(plugin?.Status,'Active');
    console.log('Plugin',plugin.Version,plugin.Status);
    await call('/SmartXRay/Admin',null,401,false);
    const admin=await call('/SmartXRay/Admin');
    assert.equal(admin.stats.titles,0);
    assert.ok((await call('/web/ConfigurationPage?name=SmartXRay')).includes('SmartXRay'));
    await call('/Library/VirtualFolders?name=Test&collectionType=movies&refreshLibrary=true&paths='+encodeURIComponent(movies),
        {LibraryOptions:{TypeOptions:[{Type:'Movie',MetadataFetchers:[],ImageFetchers:[]}]}},204);
    let attempts=0;
    const {item,portrait}=await wait(async()=> {
        if (++attempts%12===0) await call('/Library/Refresh',{},204);
        const items=(await call('/Items?recursive=true&includeItemTypes=Movie&fields=People')).Items;
        const byCast=name=>items.find(x=>x.RunTimeTicks>0 && x.People?.some(p=>p.Name===name));
        const item=byCast('Test Cast'),portrait=byCast('Second Cast');
        return item && (!fixtures || portrait) && {item,portrait};
    });
    const path='/SmartXRay/Items/'+item.Id;
    await call(path,null,401,false);
    const general = await call(path);
    assert.equal(general.inScene,false);
    assert.ok(general.entries.some(p=>p.name==='Test Cast'));
    const scene=await wait(async()=>{const r=await call(path+'?positionMs=2000&language=de');return r.inScene && r;});
    assert.equal(scene.entries[0].dubVoice,'Lea Winter');
    const play={ItemId:item.Id,MediaSourceId:item.Id.replaceAll('-',''),AudioStreamIndex:1,
        PlayMethod:'DirectPlay',PositionTicks:20000000,PlaySessionId:randomBytes(16).toString('hex')};
    await call('/Sessions/Playing',play,204);
    const active=await call(path+'?positionMs=2000');
    assert.equal(active.language,'de');
    assert.equal(active.entries[0].dubVoice,'Lea Winter');
    await call('/Sessions/Playing/Stopped',play,204);
    assert.equal((await call(path+'?positionMs=4000')).inScene,false);
    console.log('Jellyfin metadata, sidecar, playback audio, fallback, language and seek OK');
    await call(path+'/Import',{...doc,mediaId:'movie:tmdb:123'},400);
    const anchors=['f00ff00ff807f803','1fad93ff4949ff93','809b24ff5a661eaa','ffc0ff03e03cce66',
        '019269f01cb566ff','fc24cc0ea5009639','0700836332d656ad'].map((hash,i)=>({atMs:i*5000,hash}));
    const reference={...doc,edition:'Referenz',anchors,requireSync:true,scenes:[{key:'role',startMs:10000,endMs:15000,confidence:1}]};
    await call(path+'/Import',reference,409);
    await call('/SmartXRay/Admin',{...admin.settings,localAnalysis:true},204);
    await call(path+'/Import',reference,202);
    await wait(async()=> (await call(path+'?positionMs=11000')).entries.some(e=>e.source?.includes('Bildabgleich')));
    console.log('Background sync with actual Jellyfin FFmpeg OK');
    await call(path+'/Import',doc,204);
    let referenceActor='';
    if (fixtures) {
        await verifyFaces(portrait);
        await verifyTrickplayFace();
        await verifyEpisodeFace();
    }
    if(process.env.SXR_WEB_DIR) {
        const {verifyWeb}=await import('../webtests/browser.mjs');
        await verifyWeb({base,home,item,info,pw});
    }
    if (fixtures) referenceActor=await verifyReferenceApi(item);
    await call(path+'/Voice',{key:'role',language:'de',name:'Korrektur',original:false},204);
    assert.equal((await call(path+'?positionMs=2000&language=ger')).entries[0].dubVoice,'Korrektur');
    const characters=join(home,'data','data','smart-xray','characters',item.Id.replaceAll('-',''));
    mkdirSync(characters,{recursive:true});
    execFileSync(ffmpeg,['-loglevel','error','-i',movie+'.mp4','-frames:v','1',join(characters,'role.jpg')],{windowsHide:true});
    const picture=path+'/Characters/role/Image';
    await call(picture,null,404);
    await call(path+'/Import',{...doc,people:[{...doc.people[0],characterImage:true}]},204);
    await call(picture);
    const viewer=await call('/Users/New',{Name:'TestViewer',Password:pw});
    const limited=(await call('/Users/AuthenticateByName',{Username:'TestViewer',Pw:pw})).AccessToken;
    await call('/SmartXRay/Admin',null,403,limited);
    await call(path+'/Import',doc,403,limited);
    await call('/SmartXRay/Items/'+(portrait ?? item).Id+'/Faces?positionMs=1000',{},403,limited);
    await call('/SmartXRay/Items/'+item.Id+'/References',null,403,limited);
    if (referenceActor) await call('/SmartXRay/References/'+encodeURIComponent(referenceActor),
        {name:'Test Cast',note:'Nicht erlaubt',image:'AA==',rightsConfirmed:true},403,limited);
    await call(path,null,200,limited);
    await call('/Users/'+viewer.Id+'/Policy',{...viewer.Policy,EnableAllFolders:false,EnabledFolders:[]},204);
    await call(path,null,404,limited);
    await call(picture,null,404,limited);
    await call('/SmartXRay/Admin',{...admin.settings,enabled:false},204);
    await call(path,null,404);
    console.log('Import, manual override, viewer restrictions, library revocation and settings OK');
} finally {
    if(token) await call('/System/Shutdown',{},204).catch(()=>{});
    for(let i=0;i<15 && child.exitCode==null;i++) await delay(200);
    if(child.exitCode==null) child.kill();
}
