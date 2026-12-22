"""Mosaïque du parvis sous la verrière. Une travée d'un quart, calculée en mètres pour Blender."""
from pathlib import Path
import numpy as np
import bpy

ROOT = Path(__file__).resolve().parents[3]
N = 1024
rng = np.random.default_rng(6925)
# Coordonnées dans le modèle glTF, positive Y vers le bas de l'image.
z, x = np.mgrid[0:N, 0:N].astype('f')
x = (x+.5) * 12/N
z = (N-.5-z) * 13.5/N
def ss(a,b,v):
    t = np.clip((v-a)/(b-a),0,1)
    return t*t*(3-2*t)
def band(d,half):
    return ss(half+.009,half-.009,np.abs(d))
def dye(b,pigment,opacity=1):
    w = np.minimum(1,opacity*b)[:,:,None]
    tile[:] += (np.float32(pigment)-tile)*w
def joint(u,pitch):
    return np.abs(u-pitch*np.floor(u/pitch+.5))

ink=(33,42,49)
tin=(67,80,85)
sand=(133,115,91)
brass=(192,144,74)
ivory=(201,181,137)
terracotta=(144,78,56)
# Grès bicolore posé en diagonale, carreaux et cabochons découpés.
u=(z+x)/.732
v=(z-x)/.732
i=np.floor(u)
j=np.floor(v)
shade=rng.uniform(-6,6,(96,96))[i.astype(int),j.astype(int)]
tile=np.ones((N,N,3),dtype='f')*(np.float32([97,93,85]))
dye((i+j)%2,(68,79,79),.65)
dye((np.abs(i-j)%6==2)*(np.abs(i+j)%3==0),sand,.39)
tile+=shade[:,:,None]
a,b=joint(u,1),joint(v,1)
inlay=a+b
dye(band(inlay,.158),ink)
dye(band(inlay,.092),brass,.8)
dye(band(np.minimum(a,b),.016),ink,.46)
# Filets, rainures et grille d'écoulement en bordure de piste, hors du jeu.
d=np.maximum(x-7.5,z-4.)
dye(band(d-.466,.46),ink,.95)
dye(band(d-.68,.105),terracotta)
dye(band(d-.695,.052),ivory,.82)
for where,size in ((.167,.022),(.342,.019),(.575,.023),(.852,.022),(.93,.018)):
    dye(band(d-where,size),brass)
dye(band(d-.443,.073)*(joint(x+z,.178)<.031),tin)
dye(band(d-.446,.092)*band(joint(x+z,.712),.019),brass)
# Travées de la halle. L'alignement suit les treillis espacés de 4,38 m.
j0=np.minimum(np.abs(x-8.51),joint(z-.03,4.38))
dye(band(j0,.084),ink,.83)
dye(band(j0,.042),sand,.78)
dye(band(j0,.016),ivory,.7)
dye(band(z-12.14,.21),ink)
dye(band(z-12.08,.085),brass,.67)
dye(band(z-12.08,.04),ink)
for cx,cz,r in [(0,8.52,2.4),(6.20,8.52,1.04),(8.51,4.40,.53),(8.51,.03,.38)]:
    dx=(x-cx)/r
    dz=(z-cz)/r
    angle=np.arctan2(dx,dz)
    radius=np.sqrt(dx*dx+dz*dz)
    dye(band(radius,1.02),ink)
    dye(band(radius-.97,.018),ivory)
    dye(band(radius-.858,.059),terracotta)
    dye(band(radius-.856,.043)*ss(.65,.94,np.sin(48*angle)),brass)
    dye(band(radius-.759,.009),brass)
    face=joint(angle,np.pi/4)
    point=radius*(np.cos(face)+np.sin(face)*3.76)
    dye(ss(.756,.737,point),sand)
    dye(ss(.743,.724,point)*((angle*8/np.pi)%2>1.),ivory)
    dye(band(radius,.26),ink)
    dye(band(radius-.234,.026),brass)
    dye(band(radius,.144),terracotta)
    dye(band(radius,.084),sand,.71)
# Ombres des gradins, charpente projetée par les vitrages, pieds du pourtour.
ao=.44+.56*ss(.02,.74,d)
ao*=1-.76*ss(7.98,9.21,x)
ao*=1-.46*ss(11.98,13.38,z)
ao*=1-.47*np.exp(-joint(z,4.38)*1.69)*ss(7.85,10.72,x)
beam=joint(z+.293*x,2.19)
truss=joint(x-.23*z,.684)
shade=ao*(.86+.14*ss(.046,.211,beam))*(.84+.16*ss(.011,.09,truss))
shade*=1-.19*band(joint(x-.21*z,2.052),.073)
shade*=.97+.022*np.cos(4.23*z+.671*x)+.035*np.cos(1.374*z+2.013*x)
rgba=np.ones((N,N,4),dtype='f')
rgba[:,:,:3]=np.clip(tile*shade[:,:,None]/255,0,1)
image=bpy.data.images.new("Parvis • mosaïque",N,N,alpha=False)
image.colorspace_settings.name='Non-Color'
image.pixels.foreach_set(rgba.ravel())
image.filepath_raw=str(ROOT/"assets/models/halle/parvis.png")
image.file_format='PNG'
image.save()
print("Parvis",image.size[:],image.filepath_raw)
