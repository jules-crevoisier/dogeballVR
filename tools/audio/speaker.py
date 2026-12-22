"""Speaker des Tribunes. Synthèse locale, pas de clonage d'un interprète.
Exécuter avec python tools/audio/speaker.py fr_FR-siwis-medium.onnx [clés...]
Nécessite numpy, scipy, piper-tts et ffmpeg (filtre rubberband).
Piper fr_FR-siwis-medium, corpus français SIWIS (CC BY 4.0).
https://huggingface.co/rhasspy/piper-voices/blob/main/fr/fr_FR/siwis/medium/MODEL_CARD
https://datashare.is.ed.ac.uk/handle/10283/2353
"""
from io import BytesIO
import os
from pathlib import Path
import subprocess
import sys
import wave
import numpy as np
from scipy import signal
from scipy.io import wavfile
from piper_tts import PiperVoice, SynthesisConfig
from sfx_lib import SR, SORTIE, ecrire, passe_bande, passe_bas, passe_haut, reverbe, fondu

LINES = {
    'contre': 'Quel contre !',
    'double': 'Doublé !',
    'bombe': 'Bombe en jeu !',
    'balle_speciale': 'Balle spéciale !',
    'panier': 'Panier !',
    'filet': 'En plein centre !',
    'cinq_paniers': 'Cinq paniers !',
    'trois': 'Trois !',
    'deux': 'Deux !',
    'un': 'Un !',
    'depart': "Jouez !",
    'ko_orange': 'Point orange !',
    'ko_bleu': 'Point bleu !',
    'point_orange': 'Manche pour les oranges !',
    'point_bleu': 'Manche pour les bleus !',
    'pause_courte': 'Pause ! Revenez sur vos marques.',
    'pause_poste': 'Pause ! Gardez vos positions.',
    'pause_regie': 'Pause avant la prochaine manche.',
    'cinq': 'Reprise dans cinq secondes.',
    'marques': 'Sur vos marques !',
    'derniere': 'Dernière manche !',
    'egalite': 'Égalité ! Point décisif !',
    'fin_orange': 'Victoire des oranges !',
    'fin_bleu': 'Victoire des bleus !',
    'balle_orange': 'Balle de manche pour les oranges !',
    'balle_bleu': 'Balle de manche pour les bleus !',
    'retour': 'Retour en jeu !',
    'effet': 'Prends la balle avec l’index.',
    'majeur': 'Serre la poignée du côté de la courbe.',
    'pivote': 'Pour un lob, serre les deux poignées.',
    'lache': 'Lâche l’index !',
    'prendre': 'Presse la gâchette sous l’index.',
    'lancer': 'Vise le bleu. Lance et lâche l’index.',
    'attraper': 'Au contact, presse l’index.',
    'renvoyer': 'Attrape, puis lance en relâchant l’index.',
    'devier': 'Dévie la balle, main ouverte.',
    'changer': 'Rapproche les mains. Presse l’autre gâchette, puis lâche la première.',
    'passer': 'Pour la passe, appuie sur A.',
    'bravo': 'Bien joué ! Tu es prêt pour le match.',
    'tribune': 'Reste sur le cercle doré pour changer d’étage.',
    'descente': 'Retour au sol. Reprenez le téléporteur.',
}

def lower_register(x):
    # Première baisse du registre avec les formants, seconde à conduit vocal constant.
    # Garder le centre de la voix net ; la doublure grave reste sous les consonnes.
    raw = subprocess.run([
        os.environ.get('DOGEBALL_FFMPEG', 'ffmpeg'), '-v', 'error', '-nostdin',
        '-f','f32le','-ar',str(SR),'-ac','1','-i','pipe:0',
        '-af','rubberband=pitch=0.782:formant=preserved:pitchq=quality:transients=mixed',
        '-f','f32le','pipe:1'
    ], input=np.pad(x,(2205,6615)).astype('<f4').tobytes(), stdout=subprocess.PIPE, check=True).stdout
    y = np.frombuffer(raw, dtype='<f4').astype(float)
    active = np.flatnonzero(abs(y) > .005 * np.max(abs(y)))
    return y[max(0,active[0]-380):active[-1]+1300]

def speak(v, key, words):
    raw = BytesIO()
    nums = key in ('trois','deux','un')
    cfg = SynthesisConfig(length_scale=.97 if nums else .882, noise_scale=.566, noise_w_scale=.49)
    with wave.open(raw, 'wb') as w:
        v.synthesize_wav(words, w, cfg)
    raw.seek(0)
    sr, samples = wavfile.read(raw)
    x = samples.astype('float64') / 32768
    active = np.nonzero(np.abs(x) > .008*np.max(np.abs(x)))[0]
    x = x[max(0, active[0]-int(sr*.016)):active[-1]+int(sr*.032)]
    x = signal.resample_poly(x, SR, sr)
    x = lower_register(signal.resample(x, int(len(x)/.888)))
    x = passe_haut(x, 80)
    x += .34*passe_bande(x, 2100, 4250) - .16*passe_bande(x, 5700,7900)
    env = signal.sosfilt(signal.butter(1, 21, "low", fs=SR, output="sos"), abs(x))
    x = np.tanh(x*np.clip((.168/(env+.003))**.61,.55,3.8)*1.6)
    x = passe_bas(x,8650)
    # Deux haut-parleurs de tribune. Retards fixes courts et detune léger.
    tail = .36 if nums else .59
    y = reverbe(np.pad(x,(0, int(.020*SR))),tail,melange=.093,hf=3800)
    for delay, gain, rate, lo, hi in [(.028,.155,.984,140,1100),(.099,.088,1.008,440,3500)]:
        z=signal.resample(passe_bande(x,lo,hi),int(len(x)/rate))
        i=int(delay*SR)
        y[i:i+len(z)] += gain*z[:len(y)-i]
    if nums: y=y[:int(.87*SR)]
    return fondu(y, .004, .033)

if __name__ == '__main__':
    voice=PiperVoice.load(sys.argv[1])
    folder = Path(SORTIE)/'voix'
    for k, text in LINES.items():
        if len(sys.argv)>2 and k not in sys.argv[2:]:
            continue
        take = speak(voice,k,text)
        ecrire('voix_'+k,take,.815,folder)
        print(k,round(len(take)/SR,3),flush=True)
