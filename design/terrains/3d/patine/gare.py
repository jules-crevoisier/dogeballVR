"""Recompose la gare sans modifier le modèle de référence."""
from pathlib import Path
import os,json
here=Path(__file__).resolve().parent
src=here.parent/'minuit.py'
side=Path(os.environ['ARENA_OUT'])/'modeles'
code=src.read_text(encoding="utf-8-sig")
code=code.replace("OUT=Path.home()/'Documents/Dogeball-Studio/Court/Arenes3D/modeles'",'OUT=Path('+repr(str(side))+')')
assert 'convoys={}' in code and 'OUT=Path.home()' not in code
code=code.replace("convoys={}",(here/'quai.py').read_text(encoding="utf-8-sig")+"\nconvoys={}")
exec(compile(code,str(src),'exec'),{'__file__':str(src),'__name__':'__main__'})
def view(file,cam):
    path=side/(file+'.json')
    meta=json.loads(path.read_text(encoding='utf-8-sig'))
    if len(meta['views'])<7 and all(v['label']!=cam[0] for v in meta['views']):
        meta['views'].append(dict(zip(['label','eye','target','fov'],cam)))
        path.write_text(json.dumps(meta,ensure_ascii=False,indent=2),encoding='utf-8')
view('minuit',['Le banc',[-4.34,1.26,1.59],[-2.56,4.59,.48],45])
view('corniche',['Au pied des arches',[-.78,1.38,1.65],[-4.3,2.77,.57],56])
view('barrage',['Au bord du pont',[-3.38,-2.16,1.65],[-.60,.91,.85],62])

