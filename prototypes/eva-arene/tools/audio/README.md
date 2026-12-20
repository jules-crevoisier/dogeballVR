# Audio du lot Fx : génération reproductible

Tout est synthétisé, rien n'est échantillonné. Dépendances : `numpy`, `scipy` ; voix : `piper-tts` + modèle français
`fr_FR-siwis-medium` (Hugging Face `rhasspy/piper-voices`, jeu de données SIWIS, licence CC BY 4.0 : crédit « voix Piper / SIWIS »).
Sans Piper ni modèle, `gen_voices.py` replie sur `espeak-ng`.

```bash
cd prototypes/eva-arene
python3 tools/audio/gen_sfx.py      # bruitages + ambiance de foule -> assets/audio/*.wav
python3 tools/audio/gen_music.py    # boucle musicale 124 bpm, 16 mesures -> assets/audio/musique_arene.wav
python3 tools/audio/gen_voices.py /chemin/fr_FR-siwis-medium.onnx   # annonceur -> assets/audio/voix/*.wav
```

Sorties 44,1 kHz, 16 bits, mono, crête normalisée entre -3 et -9 dBFS (rien ne sature). Le mixage final (bus, ducking) est fait par `scripts/Audio/AudioDirector.cs`.
Police des affiches : Anton (SIL OFL 1.1), `assets/fonts/`.
