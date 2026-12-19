"""Voix de l'annonceur : synthèse Piper (voix française libre « siwis », CC BY 4.0) retravaillée façon speaker de stade
(compression, présence, légère montée de ton, réverbération). Repli sur espeak-ng si Piper ou le modèle manquent.
Usage : python3 tools/audio/gen_voices.py [chemin/fr_FR-siwis-medium.onnx]
Modèle : https://huggingface.co/rhasspy/piper-voices/resolve/main/fr/fr_FR/siwis/medium/ (onnx + onnx.json)."""
import os
import subprocess
import sys
import tempfile
import wave
import numpy as np
from scipy import signal
from scipy.io import wavfile
from sfx_lib import *

REPLIQUES = {
    "contre": "Contre !",
    "parfait": "Parfait !",
    "double": "Doublé !",
    "bombe": "Bombe !",
    "go": "Go !",
    "go_phrase": "Trois, deux, un, go !",
    "manche_1": "Manche un !",
    "manche_2": "Manche deux !",
    "manche_3": "Manche trois !",
    "manche_4": "Manche quatre !",
    "manche_5": "Manche cinq !",
    "objets_debloques": "Les objets arrivent !",
    "balle_speciale": "Balle spéciale !",
    "victoire_orange": "Victoire orange !",
    "victoire_bleu": "Victoire bleue !",
    "prolongation": "Égalité, prolongation !",
}


def synthese_piper(texte, modele):
    from piper import PiperVoice
    v = PiperVoice.load(modele)
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as f:
        chemin = f.name
    with wave.open(chemin, "wb") as w:
        v.synthesize_wav(texte, w)
    sr, x = wavfile.read(chemin)
    os.unlink(chemin)
    return sr, x.astype(np.float64) / 32768.0


def synthese_espeak(texte):
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as f:
        chemin = f.name
    subprocess.run(["espeak-ng", "-v", "fr", "-s", "150", "-p", "55", "-w", chemin, texte], check=True)
    sr, x = wavfile.read(chemin)
    os.unlink(chemin)
    return sr, x.astype(np.float64) / 32768.0


def retravailler(sr, x, prolonge=False):
    # recadrage du silence, rééchantillonnage 44,1 kHz
    seuil = 0.01 * np.max(np.abs(x))
    idx = np.where(np.abs(x) > seuil)[0]
    x = x[max(idx[0] - int(.01 * sr), 0): idx[-1] + int(.05 * sr)]
    x = signal.resample_poly(x, SR, sr)
    # voix un peu plus haute et vive : accélération de 6 % (hauteur + débit)
    x = signal.resample(x, int(len(x) / 1.06))
    x = passe_haut(x, 120)
    # présence : bosse à 2,5-4 kHz
    pres = passe_bande(x, 2200, 4500) * 0.45
    x = x + pres
    # compression douce + saturation légère
    env = np.abs(signal.sosfilt(signal.butter(1, 30, "low", fs=SR, output="sos"), np.abs(x))) + 1e-4
    gain = np.clip(0.25 / env, 0.5, 4.0)
    x = np.tanh(x * gain * 1.2)
    # réverbération de stade courte puis écho discret
    x = np.concatenate([x, np.zeros(int(0.1 * SR))])
    x = reverbe(x, 0.7, melange=0.2, hf=3500)
    eco = int(0.19 * SR)
    y = x.copy()
    y[eco:] += x[:-eco] * 0.18
    return fondu(y, 0.002, 0.04)


if __name__ == "__main__":
    modele = sys.argv[1] if len(sys.argv) > 1 else "/tmp/fxdl/voice/fr_FR-siwis-medium.onnx"
    dossier = os.path.join(SORTIE, "voix")
    os.makedirs(dossier, exist_ok=True)
    piper_ok = os.path.exists(modele)
    for cle, texte in REPLIQUES.items():
        try:
            if not piper_ok:
                raise RuntimeError("modèle absent")
            sr, x = synthese_piper(texte, modele)
        except Exception as e:  # repli espeak-ng
            print("repli espeak-ng pour", cle, "(", e, ")")
            sr, x = synthese_espeak(texte)
        y = retravailler(sr, x)
        ecrire("voix_" + cle, y, 0.8, dossier)
        print("voix", cle, round(len(y) / SR, 2), "s")
