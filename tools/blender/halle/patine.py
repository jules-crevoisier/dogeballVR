"""Grain en trois bandes et carte de relief du vinyle. Génération hors ligne sous Blender."""
import numpy as np
from pathlib import Path
import bpy
root=Path(__file__).resolve().parents[3]
rng=np.random.default_rng(6259)
n=1024
y,x=np.mgrid[0:n,0:n]/n
def noise(n):
    v=rng.normal(size=(n,n))
    i=(n*x).astype(int);j=(n*y).astype(int)
    a=n*x-i;b=n*y-j
    a*=a*(3-2*a);b*=b*(3-2*b)
    k=(i+1)%n;l=(j+1)%n
    return (v[j,i]*(1-a)+v[j,k]*a)*(1-b)+(v[l,i]*(1-a)+v[l,k]*a)*b
grain=noise(459)*.22+noise(254)*.13+noise(127)*.08
stain=noise(8)*.21+noise(18)*.17+noise(62)*.075+grain*.36
height=grain*.13+stain*.13+noise(26)*.065
rough=np.zeros_like(x)
for j in range(430):
    t=rng.random()*np.pi*2
    z=np.arange(int(rng.uniform(6,84)))
    rough[(rng.integers(n)+(z*np.sin(t)).astype(int))%n,(rng.integers(n)+(z*np.cos(t)).astype(int))%n]+=rng.uniform(.1,.55)
def save(arr,name):
    tex=bpy.data.images.new(name,n,n,alpha=False)
    tex.colorspace_settings.name='Non-Color'
    rgba=np.ones((n,n,4),dtype=np.float32)
    rgba[:,:,:3]=np.clip(arr,0,1)
    tex.pixels.foreach_set(rgba.ravel())
    tex.filepath_raw=str(root/'assets/models/halle'/(name+'.png'))
    tex.file_format='PNG';tex.save()
save(np.stack([.5+(height-np.roll(height,1,1))*3,.5+(height-np.roll(height,1,0))*3,.5+.51*stain+rough],axis=-1),'patine')
