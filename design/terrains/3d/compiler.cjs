// Exécuter avec Node.js, three@0.170.0, esbuild@0.24.2.
// node compiler.cjs [dossier contenant modeles/]
const fs=require('node:fs'),path=require('node:path'),esbuild=require('esbuild');
const src=__dirname, root=path.resolve(src,'../../..');
const out=path.resolve(process.argv[2]||process.env.ARENA_OUT||path.join(src,'sortie'));
const get=(f)=>fs.readFileSync(f), b64=(f)=>get(f).toString('base64');
const data={courts:{},sounds:{}};
if(fs.existsSync(path.join(out,'matiere'))){
 data.matiere={};
 for (const k of ['beton','enrobe','pierre','laque','minuit','corniche','barrage']){
  const isMask=['minuit','corniche','barrage'].includes(k);
  data.matiere[k]='data:image/'+(isMask?'png':'jpeg')+';base64,'+b64(path.join(out,'matiere',k+(isMask?'.png':'.jpg')));
 }
}
for(const name of ['corniche','minuit','barrage']){
 const base=path.join(out,'modeles',name);
 if(!fs.existsSync(base+'.glb')||!fs.existsSync(base+'.json'))continue;
 let settings=JSON.parse(get(base+'.json').toString('utf8').replace(/^\uFEFF/,''));
 if(!settings.views?.length||!settings.shot?.length||!settings.portals?.length) throw Error(name+' incomplet');
 settings.options=require('./lignes.cjs')(name,settings);
 const p=settings.shot.at(-1),start=settings.shot[0],dist=Math.hypot(p[0]-start[0],p[1]-start[1]);
 const eye=[p[0]+(p[0]-start[0])*.75/dist,p[1]+(p[1]-start[1])*.75/dist,name==='corniche'?4.62:1.65];
 const look={corniche:[-1,-1.7,3.98],minuit:[0,.02,1.98],barrage:[1,.7,2.48]};
 settings.views.push({label:'Réception',eye,target:look[name],fov:82});
 data.courts[name]={...settings,model:b64(base+'.glb')};
 console.log(name,settings.views.length,'vues',settings.portals.length,'portails',settings.levels);
}
for (const k of ['h10_tir1','h10_gants','h10_effet','h10_panier','h10_charge1','h10_mousse','h10_montee','h10_passe'])data.sounds[k]=b64(path.join(root,'assets','audio',k+'.wav'));
data.robot=b64(path.join(root,'assets/studio/Intercepteur.glb'));
data.ball=b64(path.join(root,'assets/studio/Balles/Core.glb'));
const result=esbuild.buildSync({bundle:true,entryPoints:[path.join(src,'visite.js')],platform:'browser',format:'iife',target:'es2020',minify:true,legalComments:'inline',write:false,nodePaths:(process.env.NODE_PATH||'').split(path.delimiter).filter(Boolean)});
const app=result.outputFiles[0].text.replace(/<\/script/gi,'<\\/script');
let html=get(path.join(src,'visite.html')).toString('utf8').replace('ANTON_DATA',b64(path.join(root,'assets/fonts/Anton-Regular.ttf'))).replace('DATA_JSON',()=>JSON.stringify(data).replace(/</g,'\\u003c')).replace('APP_JS',()=>app);
fs.writeFileSync(path.join(out,'Arenes.html'),html);
fs.copyFileSync(path.join(root,'assets/fonts/OFL.txt'),path.join(out,'OFL.txt'));
fs.copyFileSync(path.join(path.dirname(require.resolve('three')),'..','LICENSE'),path.join(out,'Three-LICENSE.txt'));
console.log('HTML',Math.round(html.length/1024),'Kio');
