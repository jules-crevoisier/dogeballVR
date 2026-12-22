const {chromium}=require('playwright'),path=require('node:path'),fs=require('node:fs'),url=require('node:url');
const out=process.env.ARENA_OUT,work=process.env.ARENA_BUILD;
(async()=>{
 let b=await chromium.launch({executablePath:process.env.CHROME||'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',headless:true,args:['--enable-webgl','--ignore-gpu-blocklist']});
 try{
 let page=await b.newPage({viewport:{width:1600,height:900}});
 const errs=[];
 page.on('pageerror',e=>{console.error(e.message.slice(0,320),e.stack?.slice(0,430));errs.push(e.message)});
 page.on('console',c=>{if(c.type()==='error'||c.type()==='warning')console.log(c.type(),c.text().slice(0,190))});
 const shot=async(file,q=90)=>page.screenshot({path:file,quality:q,timeout:12000});
 const name=process.argv[2]||'views';
 await page.goto(url.pathToFileURL(path.join(out,'Arenes.html')).href+(name==='views'?'?clean=1&film=1':''));
 await page.waitForFunction(()=>window.visit?.status.ready,null,{timeout:31000});
 if(!await page.evaluate(()=>!!window.visit.scene))throw Error('WebGL absent');
 for(const k of ['corniche','minuit','barrage']){
   const cfg=JSON.parse(fs.readFileSync(path.join(out,'modeles',k+'.json'),'utf8'));
   await page.evaluate(async k=>await visit.choose(k),k);
   console.log(k,'chargé');
   if(name==='views'){
    for(let i=0;i<=cfg.views.length;i++){
     const screens=await page.evaluate(i=>{
       visit.setView(i);const s=visit.scene;
       const picture=()=>{
        s.render(s.world.startAt+1200,0,false,false);
        return document.querySelector('canvas').toDataURL('image/jpeg',.955).split(',')[1];
       };
       if(!s.patine)return [picture()];
       s.patine.toggle(false);const previous=picture();
       s.patine.toggle(true);const current=picture();
       if(previous===current)throw Error('Matières inactives');
       return [current,previous];
     },i);
     fs.writeFileSync(path.join(out,'vues',k+'-'+i+'.jpg'),Buffer.from(screens[0],'base64'));
     if(screens[1])fs.writeFileSync(path.join(work,k+'-avant-'+i+'.jpg'),Buffer.from(screens[1],'base64'));
    }
   }else if(name==='ui'){
     await page.waitForTimeout(180);await shot(path.join(work,k+'-ui.jpg'));
     await page.click('#pins');await page.waitForTimeout(230);
     await shot(path.join(work,k+'-pins.jpg'));
     await page.click('.jump');await page.waitForTimeout(435);
     await shot(path.join(work,k+'-tp.jpg'));
     await page.click('#return');await page.waitForTimeout(443);
     await shot(path.join(work,k+'-tp2.jpg'));
     await page.click('nav button:first-child');
     await page.click('#shot');await page.waitForTimeout(815);
     await shot(path.join(work,k+'-tir.jpg'));
   }else if(name==='test'){
     if(await page.locator('#comparer').count()){
       await page.click('#comparer');if(await page.evaluate(()=>visit.scene.patine.enabled))throw Error('Avant');
       await page.keyboard.press('b');if(!await page.evaluate(()=>visit.scene.patine.enabled))throw Error('Après');
     }
     for(let i=0;i<4;i++){
      await page.evaluate(i=>visit.teleport(i),i);
      await page.waitForTimeout(395);
      const h=await page.evaluate(()=>visit.scene.camera.position.y);
      let expected=cfg.portals[i>>1][(i%2)?'a':'b'][2]+1.65;
      if(Math.abs(h-expected)>.01)throw Error('Hauteur incorrecte '+h);
     }
     await page.click('#play');await page.keyboard.press('Space');await page.waitForTimeout(105);await page.keyboard.press('Space');
     await page.waitForFunction(()=>visit.status.state==='miss',null,{timeout:2800});await page.keyboard.press('Space');
     for(let i=0;i<3;i++){
       await page.waitForFunction(n=>visit.status.state==='in'&&visit.status.hits===n&&visit.status.u>.72,i,{timeout:3500});
       await page.keyboard.down('Space');
       if(i===1){
         await page.waitForFunction(()=>visit.status.state==='held',null,{timeout:1600});
         const choix=await page.textContent('#challenge h2');await page.keyboard.press('ArrowRight');
         if(choix===await page.textContent('#challenge h2'))throw Error("Retour inchangé");
         await shot(path.join(work,k+'-prise.jpg'));
       }
       await page.waitForTimeout(80);await page.keyboard.up('Space');
     }
     await page.waitForFunction(()=>visit.status.state==='win',null,{timeout:2100});
     console.log(k,'3/3 atteint');await page.click('#exit');
   }
 }
 if(name==='ui'){
   await page.setViewportSize({width:390,height:844});await page.waitForTimeout(240);
   await shot(path.join(work,'mobile.jpg'));
   await page.click('#play');await page.waitForTimeout(250);await shot(path.join(work,'mobile-play.jpg'));
 }
 if(errs.length>0)throw Error(errs.length+' erreurs JS');
 }finally{await b.close()}
})().catch(e=>{console.error(String(e).slice(0,450));process.exitCode=1});
