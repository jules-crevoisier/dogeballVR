// Rendu image par image du même modèle WebGL et des mêmes courbes que dans la visite.
const path=require('node:path'),fs=require('node:fs'),url=require('node:url'),{spawn}=require('node:child_process'),{chromium}=require('playwright');
const out=process.env.ARENA_OUT,work=process.env.ARENA_BUILD;
(async()=>{
 let b=await chromium.launch({executablePath:process.env.CHROME||'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',headless:true,args:['--enable-webgl','--ignore-gpu-blocklist']});
 let movie=spawn(process.env.FFMPEG||'ffmpeg',['-hide_banner','-v','error','-y','-f','image2pipe','-c:v','mjpeg','-framerate','24','-i','-','-vf','scale=out_color_matrix=bt709:out_range=tv,format=yuv420p','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709','-c:v','libx264','-threads','4','-preset','veryfast','-crf','16','-movflags','+faststart',path.join(out,'Arenes.mp4')],{windowsHide:true,stdio:['pipe','ignore','inherit']});
 const done=new Promise((yes,no)=>{movie.on('close',code=>code===0?yes():no(Error('ffmpeg '+code)));movie.on('error',no)});
 try{
 let page=await b.newPage({viewport:{width:1280,height:720}});
 page.on('pageerror',e=>console.error(e.message.slice(0,200)));
 await page.goto(url.pathToFileURL(path.join(out,'Arenes.html')).href+'?clean=1&film=1');
 await page.waitForFunction(()=>window.visit?.status.ready,null,{timeout:16000});
 await page.evaluate(async()=>{await document.fonts.load('54px Anton');window.frameCanvas=document.createElement('canvas');frameCanvas.width=1280;frameCanvas.height=720});
 for(const key of ['minuit','corniche','barrage']){
   const cfg=JSON.parse(fs.readFileSync(path.join(out,'modeles',key+'.json'),'utf8'));
   await page.evaluate(async k=>{await visit.choose(k);visit.scene.world.startAt=0},key);
   for(let i=0;i<192;i++){
    const frame=await page.evaluate(([k,i,def])=>{
      const s=visit.scene,t=i/24,base=k==='minuit'?2640:1800,now=base+t*1000;
      const title={minuit:'MINUIT EXPRESS',corniche:'LA CORNICHE',barrage:'LE BARRAGE'}[k];
      const accent={minuit:'#51fadc',corniche:'#ff9954',barrage:'#ffb54b'}[k];
      let route=0,u=0,run=false,rev=false;
      if(t<2.8){
        const info={...def.views[0]},[x,y,z]=info.eye,a=.34*(t/2.8-.5);
        info.eye=[(x*Math.cos(a)-y*Math.sin(a))*(1.025-.049*t),(x*Math.sin(a)+y*Math.cos(a))*(1.025-.049*t),z+.54-.76*t];
        s.view(info,false);
        u=Math.min(1,Math.max(0,(t-.43)/1.70));run=u>0&&u<1;
      }else if(t<4.2){
        visit.setView(2);route=k==='barrage'?1:k==='minuit'?0:2;
        u=Math.max(0,Math.min(1,(t-2.85)/1.34));run=u>0&&u<1;
      }else if(t<5.55){
        visit.setView(3);route=k==='minuit'?1:0;u=Math.max(0,Math.min(1,(t-4.28)/1.22));run=u>0&&u<1;
      }else{
        visit.setView(def.views.length);
        u=Math.max(0,Math.min(1,(t-5.67)/1.28));run=u>0&&u<1;
        if(t>=7.20){route=k==='minuit'?2:1;rev=true;u=Math.max(0,1-(t-7.20)/.766);run=u>0}
      }
      s.path(route);
      if(i===167)s.hit(1,now,0x24cdff);
      s.render(now,u,run,rev);
      const ctx=frameCanvas.getContext('2d');ctx.drawImage(document.querySelector('canvas'),0,0);
      if(t<2.8){
        ctx.save();ctx.globalAlpha=Math.min(1,(2.8-t)*4);
        const grad=ctx.createLinearGradient(0,720,105,467);
        grad.addColorStop(0,'rgba(6,18,32,.86)');grad.addColorStop(1,'rgba(6,18,32,0)');
        ctx.fillStyle=grad;ctx.fillRect(0,0,1280,720);
        ctx.fillStyle=accent;ctx.fillRect(52,589,34,4);
        ctx.fillStyle='white';ctx.font='bold 17px Segoe UI';ctx.fillText('DOGEBALL VR    /    +'+def.levels[1].toFixed(2).replace('.',',')+' M',98,597);
        ctx.font='54px Anton';ctx.fillText(title,51,668);ctx.restore();
      }
      return frameCanvas.toDataURL('image/jpeg',.942).split(',')[1];
    },[key,i,cfg]);
    const buf=Buffer.from(frame,'base64');
    if([14,76,108,157,165,171].includes(i))fs.writeFileSync(path.join(work,key+'-film'+i+'.jpg'),buf);
    if(!movie.stdin.write(buf))await new Promise(r=>movie.stdin.once('drain',r));
   }
   console.log(key,'8 s');
 }
 }finally{movie.stdin.end();await b.close();await done}
})().catch(e=>{console.error(String(e).slice(0,390));process.exitCode=1});
