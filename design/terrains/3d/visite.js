import {engine,xyz} from './scene.js';
const $=s=>document.querySelector(s),all=s=>Array.from(document.querySelectorAll(s));
const data=JSON.parse($('#data').textContent);$('#data').remove();
const query=new URLSearchParams(location.search),ids=Object.keys(data.courts);
const write=(s,t)=>$(s).textContent=t;
const press=(s,on)=>s.setAttribute('aria-pressed',String(on));
const labels={
 corniche:['La Corniche','Les toits du port','Passe sous les arcades, remonte sur le toit et surprends ton partenaire avec une passe lobée.','#ff9954'],
 minuit:['Minuit Express','Le quai de nuit','Joue la courbe sous la passerelle. Prends le portail du quai pour ressortir de l’autre côté, en hauteur.','#55efda'],
 barrage:['Le Barrage','Au-dessus des rapides','Cache ton départ sous la turbine ou prends la crête pour intercepter le grand lob.','#ffb54b']
};
const body=document.body,stage=$('#stage');
let scene,def,key,current=0,serial=0,ready=false,sound=false,pinned=false,marks=[],retour=0;
let retourTir=0,route=0,flightNames=[],playerView=true,armed=false,lastView=0;
let state='idle',u=0,hits=0,start=0,duration=1000,down=false,serveAt=0,shown=true;
const sounds=new Map();
function fx(s,rate=1){
 if(!sound)return;
 if(!sounds.has(s))sounds.set(s,new Audio('data:audio/wav;base64,'+data.sounds['h10_'+s]));
 const item=sounds.get(s);item.currentTime=0;item.playbackRate=rate;item.volume=.38;item.play().catch(()=>{});
}
function label(m){return m.toLocaleString('fr-FR',{minimumFractionDigits:2,maximumFractionDigits:2})+' m'}
function teleport(i){
 if(!ready||!scene)return;
 const pad=marks[i],token=serial;
 const dest=pad.to,high=dest[2]>1;
 $('#wipe').style.opacity=1;fx('montee');
 setTimeout(()=>{
   if(token===serial){
    const y=high?1.56:1.52;
    const eye=dest.slice();eye[2]+=1.65;
    setView(-1,{label:pad.title+' · '+(high?'haut':'bas'),eye,target:[-dest[0]*.5,-dest[1]*.45,y],fov:69});
    retour=(i^1)+1;updatePins(false);
   }
   $('#wipe').style.opacity=0;
 },155);
}
function updatePins(bool){
 pinned=bool;
 $('#hot').hidden=!pinned;press($('#pins'),pinned);
 $('#return').hidden=!retour;
 if(retour)write('#return',marks[retour-1].to[2]<1?'Redescendre':'Remonter');
}
function pads(){
 const slot=$('#hot');slot.replaceChildren();marks=[];
 for(const port of def.portals){
  for(const [from,to] of [[port.a,port.b],[port.b,port.a]]){
   const b=document.createElement('button'),n=marks.length;
   b.className='jump'+(from[0]<0?' warm':'');
   b.title=port.label+' · '+(to[2]>from[2]?'Monter':'Descendre');b.setAttribute('aria-label',b.title);
   b.innerHTML='<b>'+(to[2]>from[2]?'↑':'↓')+'</b>'+label(Math.abs(to[2]-from[2]));
   const point=xyz(from);point.y+=.16;
   b.onclick=()=>teleport(n);slot.appendChild(b);
   marks.push({b,point,to,title:port.label});
  }
 }
 updatePins(false);
}
function markers(){
 if(!pinned||!scene||!ready)return;
 const w=stage.clientWidth,h=stage.clientHeight,c=scene.camera;
 const spots=[];
 for(const m of marks){
  const pos=m.point.clone().project(c);
  const x=(pos.x*.5+.5)*w;let y=(.5-pos.y*.5)*h;
  m.b.hidden=pos.z>1||pos.z<0||x<38||x>w-38||y<62||y>h;
  if(m.b.hidden)continue;
  for(const s of spots)if(Math.abs(s[0]-x)<88&&Math.abs(s[1]-y)<38)y=s[1]-39;
  spots.push([x,y]);m.b.style.left=x+'px';m.b.style.top=y+'px';
 }
}
function setView(i,camera){
 if(!ready)return;
 const v=camera||def.views[i];if(!v)return;
 current=i;retour=0;body.classList.toggle('closeup',i!==0);
 const ground=def.levels.find(l=>Math.abs(v.eye[2]-1.65-l)<.2);
 const player=i<0||ground!==undefined;
 const item=player?(ground>0?' · +'+label(ground):' · Sol'):'';
 write('#position',v.label+item);
 all('nav button').forEach((b,j)=>press(b,j===i));
 if(scene)scene.view(v,player);
 else $('#fallback').src='vues/'+key+'-'+i+'.jpg';
 updatePins(pinned);
}
async function choose(id,view=0){
 if(!ids.includes(id))return;
 const token=++serial;
 stop();ready=false;
 $('#loading').hidden=false;key=id;def=data.courts[id];
 all('.tabs button').forEach(b=>press(b,b.dataset.id===key));
 flightNames=[{corniche:'Lob',minuit:'Courbe',barrage:'Grand lob'}[id],...Object.keys(def.options)];route=0;write('#shot span',flightNames[0]);$('#shot').title='Jouer les trois trajectoires à tour de rôle';
 const [title,zone,pitch,color]=labels[id];
 write('#title',title);write('#pitch',pitch);write('#eyebrow',zone+'    ·    +'+label(Math.max(...def.levels)));
 body.style.setProperty('--accent',color);
 $('#controls').replaceChildren();
 def.views.forEach((v,i)=>{
   const b=document.createElement('button');b.textContent=v.label;
   b.onclick=()=>{stop();setView(i);b.scrollIntoView({inline:'nearest',block:'nearest'})};$('#controls').append(b);
 });
 pads();
 if(scene){
  try{
   const w=await scene.load(key);if(token!==serial)return;scene.use(w);
  }catch(e){console.error(e);write('#loading','Impossible de charger le terrain.');return}
 }
 ready=true;
 setView(def.views[view]?view:0);
 if(scene){scene.render(performance.now(),0,false,false);scene.world.startAt=performance.now()}
 $('#loading').hidden=true;
}
function instructions(h,p,button){
 write('#challenge h2',h);write('#challenge p',p);write('#strike',button);
}
function meter(t){$('#meter i').style.left=Math.min(100,t*100)+'%'}
function stop(){
 const playing=body.classList.contains('playing');
 body.classList.remove('playing','watching');$('#challenge').hidden=true;
 state='idle';hits=0;u=0;down=false;armed=false;$('#persp').hidden=true;updatePins(false);
 if(ready&&scene){scene.path(0);write('#shot span',flightNames[route]);if(playing)setView(lastView>=0?lastView:0)}
}
function preview(){
 if(!ready||!scene)return;
 stop();scene.path(route);route=(route+1)%3;write('#shot span',flightNames[route]);state='demo';start=performance.now();duration=1750;
 body.classList.add('watching');fx('effet');
}
function challenge(){
 if(!ready||!scene)return;
 stop();lastView=current;playerView=true;setView(def.views.length-1);state='ready';
 $('#persp').hidden=false;write('#persp','Vue du dessus');
 body.classList.add('playing');$('#challenge').hidden=false;
 instructions('3 RENVOIS DE SUITE','Tu joues en bleu. Attrape dans le vert, puis relâche pour renvoyer.','Servir  ·  Espace');meter(0);
}
function serve(t){
 scene.path(hits);retourTir=(hits+1)%3;armed=false;
 state='in';start=t;duration=[1450,1140,890][hits];
 fx('tir1',1+hits*.09);u=0;meter(0);
 instructions(hits+' / 3   •   '+flightNames[hits].toUpperCase(),'Maintiens Espace ou le bouton quand le curseur entre dans le vert.','Attraper');
}
function miss(text){
 state='miss';u=1;fx('mousse');scene.hit(1,performance.now(),0xff5338);
 instructions(text+'   •   '+hits+' / 3','Enchaîne trois réceptions et renvois pour gagner.','Réessayer');
}
function grab(){
 if(!ready||down||!body.classList.contains('playing'))return;
 down=true;const t=performance.now();
 if(['ready','miss','win'].includes(state)){hits=0;serve(t);return}
 if(state!=='in'||armed)return;
 const phase=(t-start)/duration;
 if(phase<.69){miss('TROP TÔT');return}
 if(phase>1.04){miss('TROP TARD');return}
 armed=true;write('#strike','Prise prête');
}
function caught(t){
 state='held';u=1;meter(1);fx('gants');scene.hit(1,t,0x3cddfa);
 retourChoisi(0);
 if(!down)drop();
}
function retourChoisi(sens){
 if(state!=='held')return;
 retourTir=(retourTir+sens+3)%3;
 instructions('RENVOI   •   '+flightNames[retourTir].toUpperCase(),'←  →  Change de tir, puis relâche pour lancer.','Relâcher');
}
function drop(){
 down=false;if(state!=='held')return;
 scene.path(retourTir);
 state='out';start=performance.now();duration=[865,725,610][hits];hits++;fx('passe',1+hits*.09);
 instructions(hits+' / 3   •   RENVOI','Regarde la trajectoire du retour.','En vol…');
}
function animate(t){
 if(!ready||!scene)return;
 const k=Math.max(0,(t-start)/duration);
 if(state==='demo'){
  u=Math.min(1,k);
  if(k>=1){scene.hit(1,t,0x37eeec);fx('gants');state='caught';serveAt=t+990}
 }else if(state==='caught'&&t>=serveAt)stop();
 else if(state==='in'){
  u=Math.min(k,1);meter(u);if(armed&&k>=1)caught(t);else if(k>1.04)miss('TROP TARD');
 }else if(state==='out'){
  u=1-Math.min(k,1);meter(u);
  if(k>=1){
   scene.hit(0,t,0xff8822);
   if(hits>=3){state='win';instructions('3 / 3   •   SÉRIE RÉUSSIE','Essaie le même échange sur une autre arène.','Rejouer');fx('panier')}
   else{state='delay';serveAt=t+420;fx('gants')}
  }
 }else if(state==='delay'&&t>=serveAt)serve(t);
 scene.render(t,u,['demo','in','out'].includes(state),state==='out');markers();
}
function frame(t){requestAnimationFrame(frame);if(shown)animate(t)}
document.addEventListener('visibilitychange',()=>{
 if(document.hidden){shown=false;serveAt-=performance.now();start-=performance.now()}
 else{shown=true;serveAt+=performance.now();start+=performance.now()}
});
let originX=0;$('#strike').onpointermove=e=>{if(state==='held'&&down&&Math.abs(originX-e.clientX)>42){retourChoisi(e.clientX>originX?1:-1);originX=e.clientX}};
$('#strike').onpointerdown=e=>{e.preventDefault();originX=e.clientX;e.currentTarget.setPointerCapture(e.pointerId);grab()};
$('#strike').onpointerup=drop;$('#strike').onpointercancel=drop;
$('#strike').onclick=e=>{if(e.detail===0){grab();drop()}};
$('#persp').onclick=()=>{playerView=!playerView;setView(playerView?def.views.length-1:0);write('#persp',playerView?'Vue du dessus':'Vue joueur')};
$('#play').onclick=challenge;$('#exit').onclick=stop;
$('#shot').onclick=preview;$('#pins').onclick=()=>updatePins(!pinned);
$('#return').onclick=()=>{if(retour)teleport(retour-1)};
$('#audio').onclick=()=>{
 sound=!sound;press($('#audio'),sound);
 $('#audio').title=sound?'Couper les sons':'Activer les sons';$('#audio').setAttribute('aria-label',$('#audio').title);
 $('#vol').setAttribute('d',sound?'M16 8q4 4 0 8m3-11q6 7 0 14':'M17 10l5 5m0-5-5 5');
 if(sound)fx('gants');else sounds.forEach(a=>a.pause());
};
$('#expand').onclick=()=>{(document.fullscreenElement?document.exitFullscreen():document.documentElement.requestFullscreen()).catch(()=>{})};
document.addEventListener('keydown',e=>{
 if(e.altKey||e.ctrlKey||e.metaKey||!ready)return;
 if(e.code==='Space'){e.preventDefault();if(!e.repeat){if(body.classList.contains('playing'))grab();else preview()}return}
 if(e.repeat)return;
 if(state==='held'&&(e.code==='ArrowLeft'||e.code==='ArrowRight')){retourChoisi(e.code==='ArrowLeft'?-1:1);e.preventDefault();return}
 if(e.code==='KeyH')body.classList.toggle('clean');
 if(e.code==='KeyT'&&scene&&!body.classList.contains('playing'))updatePins(!pinned);
 if(e.code==='Escape'){body.classList.remove('clean');stop()}
 if(e.code.startsWith('Digit')&&ids[Number(e.code[5])-1])choose(ids[Number(e.code[5])-1]);
});
document.addEventListener('keyup',e=>{if(e.code==='Space'){e.preventDefault();drop()}});
all('.tabs button').forEach(b=>{b.disabled=!ids.includes(b.dataset.id);b.onclick=()=>choose(b.dataset.id)});
if(query.has('clean'))body.classList.add('clean');
try{scene=engine(stage,data)}
catch(e){
 console.warn('WebGL indisponible',e);$('#fallback').hidden=false;
 for(const id of ['audio','actions','pins'])$('#'+id).hidden=true;
 write('#hint','Aperçus fixes · WebGL 2 indisponible');
}
if(scene?.patine){
 const btn=document.createElement('button');btn.id='comparer';
 btn.title='Comparer les matières à cadrage identique (B)';
 const update=()=>{
   btn.textContent=scene.patine.enabled?'Voir avant':'Voir après';
   press(btn,!scene.patine.enabled);
 };
 btn.onclick=()=>{scene.patine.toggle(!scene.patine.enabled);update()};
 document.addEventListener('keydown',e=>{if(e.code==='KeyB'&&!e.repeat&&!e.altKey&&!e.ctrlKey&&!e.metaKey)btn.click()});
 $('.tools').prepend(btn);update();
}
window.visit={choose,setView,preview,challenge,stop,teleport,get scene(){return scene},get status(){return {key,current,state,hits,u,ready}}};
const initial=scene?.patine&&!query.has('map')&&!query.has('clean')&&ids.includes('minuit');
if(ids.length)choose(initial?'minuit':ids.includes(query.get('map'))?query.get('map'):ids[0],Number(query.get('view')??(initial?1:0)));
if(!query.has("film"))requestAnimationFrame(frame);
