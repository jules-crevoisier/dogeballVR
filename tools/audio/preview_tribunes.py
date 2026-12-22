"""Montage d'écoute stéréo, sans capture du jeu. Tous les sons viennent de la banque livrée."""
import argparse
from pathlib import Path
import subprocess

import numpy as np
from scipy.io import wavfile
from scipy import signal
from sfx_lib import SR, SORTIE


def gain(db):
    return 10**(db/20)


def main(ffmpeg, path):
    folder = Path(SORTIE)
    n = round(SR*20.8)
    mix = np.zeros((n, 2))
    t = np.arange(n)/SR

    def play(key, when, db, pan=0, pitch=1, end=None, dest=None):
        sample_rate, x = wavfile.read(folder/(key+'.wav'))
        assert sample_rate == SR
        x = x.astype(float)/32768
        if pitch != 1:
            x = signal.resample(x, round(len(x)/pitch))
        if x.ndim==1:
            x = x[:,None]
        start = round(when*SR)
        size = min(len(x),n-start)
        if end is not None:
            size = min(size, round(end*SR)-start)
            x[size-650:size] *= np.linspace(1,0,650)[:,None]
        output = mix if dest is None else dest
        output[start:start+size] += gain(db)*x[:size]*np.sqrt([1-pan,1+pan])

    def fly(a,b,from_side,to_side,db=-13):
        _, x = wavfile.read(folder/'sifflement_vol.wav')
        s=round(a*SR)
        duration=round((b-a)*SR)
        u=np.linspace(0,1,duration)
        y=np.interp((1.57-.29*u)*u*duration,np.arange(len(x)),x.astype(float)/32768)
        side=from_side+u*(to_side-from_side)
        stereo=np.column_stack([1-side,1+side])
        mix[s:s+duration] += gain(db)*np.sqrt(stereo)*(y*np.sin(np.pi*u))[:,None]

    base = subprocess.run([ffmpeg,'-loglevel','error','-i',str(folder/'musique/rebond.ogg'),
        '-ss','12','-t','21','-f','f32le','-ac','2','-ar',str(SR),'pipe:1'],
        stdout=subprocess.PIPE,check=True)
    music = np.frombuffer(base.stdout,dtype='<f4').reshape(-1,2)[:n]
    crowd = np.zeros_like(mix)
    _, loop = wavfile.read(folder/'foule_loop.wav')
    bed = np.tile(loop.astype(float)/32768,(2,1))[:n]
    duck = np.interp(t,[0,3.98,4.87,16.9,17.1,18.16,19],[1,1,0,0,1,1,0])
    mix += music*gain(-16-11*duck[:,None])
    level = np.interp(t,[0,3.3,3.6,5.5,10,10.45,12,16.9,17.45,20.8],
                      [-25,-25,-19,-25,-25,-19,-25,-25,-12,-25])
    crowd += bed*gain(level[:,None])
    for i, key in enumerate(('trois','deux','un','depart')):
        play('compte_tick' if i<3 else 'compte_go',i+.35,-12)
        play('voix/voix_'+key,i+.35,-4)

    # Passe depuis la droite, prise dans la main gauche et renvoi.
    play('h10_passe',4.68,-10,.58)
    fly(4.68,5.32,.58,-.38)
    play('h10_retour',5.32,-5,-.35)
    play('h10_passe',6.24,-5,-.30)
    fly(6.24,6.86,-.30,.44)
    play('h10_retour',6.86,-11,.44)
    # Courbe de l'adversaire qui revient dans l'axe, parade et deux rebonds.
    play('h10_tir2',7.72,-9,.45)
    play('h10_effet',7.72,-10,.48)
    fly(7.72,8.36,.74,-.08,-10)
    play('h10_parade',8.36,-5,.09)
    play('h10_mousse',8.72,-9,-.64)
    play('h10_sol',9.03,-12,-.57)
    # Prise parfaite et riposte immédiate avec confirmation de touche.
    play('h10_tir1',9.58,-10,-.28)
    fly(9.58,10.16,-.28,.28)
    play('h10_contre',10.16,-5,.24)
    play('h10_tir2',10.82,-5,.24)
    fly(10.82,11.38,.24,-.31)
    play('h10_contact',11.38,-9,-.31)
    play('h10_touche',11.38,-5)
    play('contre',11.38,-11,-.31)
    play('foule_cri',11.38,-11,dest=crowd)
    # Lancer lobé vers le panier, filet à droite du centre.
    play('ramasse',13.26,-7,.16)
    for i in range(3):
        play('h10_charge'+str(i+1),14.18+.45*i,-5,.16)
    play('h10_tir0',15.74,-4,.16)
    play('h10_lob',15.74,-7,.16)
    fly(15.74,17.05,.16,.37,-14)
    play('h10_filet',17.05,-6,.37)
    play('h10_panier',17.05,-6)
    play('voix/voix_panier',17.08,-4)
    play('foule_cri',17.05,-8,pitch=1.025,dest=crowd)
    play('h10_sol',17.66,-10,.28)
    play('h10_sol',18.22,-14,.18,.93)
    mix += crowd*gain(-6*duck[:,None])
    mix *= np.interp(t,[0,.15,19.5,20.8],[0,1,1,0])[:,None]
    # Marge conservée pour l'encodage avec pertes.
    mix = .825*np.tanh(1.48*mix)
    path.parent.mkdir(parents=True,exist_ok=True)
    subprocess.run([ffmpeg,'-y','-loglevel','error','-f','f32le','-ar',str(SR),'-ac','2',
        '-i','pipe:0','-c:a','libmp3lame','-b:a','224k','-metadata','artist=Dogeball',
        '-metadata','title=Les Tribunes · Démo sonore',str(path)],input=mix.astype('<f4').tobytes(),check=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('path',type=Path)
    parser.add_argument('--ffmpeg',default='ffmpeg')
    args = parser.parse_args()
    main(args.ffmpeg,args.path)
