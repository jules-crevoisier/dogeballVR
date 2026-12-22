// Exporte les mêmes vues, sans changer l'orientation de caméra, de robot ou de train.
const fs=require('node:fs'),path=require('node:path'),{execFileSync}=require('node:child_process');
const out=process.env.ARENA_OUT,work=process.env.ARENA_BUILD;
const ff=(args)=>execFileSync(process.env.FFMPEG||'ffmpeg',['-hide_banner','-loglevel','error','-y',...args],{windowsHide:true,stdio:'inherit'});
const grids=[['corniche',1,'La Corniche'],['minuit',1,'Minuit Express'],['barrage',1,'Le Barrage'],['corniche',6,'Sous les arcades'],['minuit',5,'Le banc'],['barrage',6,'Les piliers']];
const pair=([k,i])=>[path.join(work,k+'-avant-'+i+'.jpg'),path.join(out,'vues',k+'-'+i+'.jpg')];
const font='assets/fonts/Anton-Regular.ttf';
const caption=(str,x,y,size=25)=>'drawtext=fontfile='+font+':text='+str+':fontcolor=white:box=1:boxcolor=0x091727@0.84:boxborderw=9:fontsize='+size+':x='+x+':y='+y;
for(let k=0;k<2;k++){
 const files=grids.slice(k*3,k*3+3).flatMap(pair),name=k?'Details':'Avant-apres';
 const vf=files.map((f,i)=>'['+i+':v]scale=896:504'+(i<2?','+caption(i?'APRÈS':'AVANT',25,24,24):'')+'[v'+i+']').join(';')+';[v0][v1][v2][v3][v4][v5]xstack=inputs=6:layout=0_0|900_0|0_508|900_508|0_1016|900_1016:fill=0x121820';
 ff([...files.flatMap(f=>['-i',f]),'-filter_complex',vf,'-frames:v','1','-q:v','2',path.join(out,name+'.jpg')]);
}
for(const [i,t] of grids.entries()){
 const vf=pair(t).map((f,n)=>'['+n+':v]scale=1440:810,setsar=1,format=yuv444p,'+caption(t[2].toUpperCase()+'     /     '+(n?'APRÈS':'AVANT'),45,43,33)+'[f'+n+']').join(';')+';[f0][f1]xfade=transition=wipeleft:duration=1.1:offset=0.85,format=yuv420p';
 ff([...pair(t).flatMap(f=>['-loop','1','-framerate','25','-t','3.2','-i',f]),'-filter_complex',vf,'-t','3.2','-an','-c:v','libx264','-preset','veryfast','-threads','3','-crf','15',path.join(work,'patine-'+i+'.mp4')]);
}
fs.writeFileSync(path.join(work,'film.txt'),grids.map((g,i)=>'file patine-'+i+'.mp4').join('\n'));
ff(['-f','concat','-safe','1','-i',path.join(work,'film.txt'),'-c','copy','-movflags','+faststart',path.join(out,'Comparaison.mp4')]);
