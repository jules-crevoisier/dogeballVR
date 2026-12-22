# Audio des Tribunes

Les bruitages, le public et la musique sont synthétisés hors ligne. Les fichiers de jeu sont dans `assets/audio`. La reconstruction utilise Python avec `numpy`, `scipy` et FFmpeg incluant les filtres et codecs `rubberband`, `libvorbis` et `libmp3lame`. Pour les voix, ajouter `piper-tts` avec le modèle français et son fichier de configuration `.onnx.json` dans le même dossier.

## Génération

Exécuter depuis la racine du dépôt. Les générateurs des Tribunes doivent passer après les scripts historiques car ils remplacent des fichiers portant les mêmes noms.

```bash
# Banque historique, uniquement si les fichiers d'origine sont absents
python3 tools/audio/gen_sfx.py
python3 tools/audio/gen_music.py
python3 tools/audio/gen_voices.py /chemin/fr_FR-siwis-medium.onnx
python3 tools/audio/gen_halle.py
python3 tools/audio/gen_courbe.py

# Sons et musiques des Tribunes
python3 tools/audio/gen_tribunes.py
python3 tools/audio/speaker.py /chemin/fr_FR-siwis-medium.onnx
python3 tools/audio/gradins.py

# Montage stéréo pour l'écoute, indépendant d'une partie
python3 tools/audio/preview_tribunes.py /chemin/Mix-Arene.mp3
```

Les fichiers WAV sont en 44,1 kHz, 16 bits, mono pour les voix et les gestes, stéréo pour la foule. Les quatre compositions sont des boucles Ogg Vorbis stéréo à 32 kHz. Le mixage du jeu se règle dans `scripts/Audio/AudioDirector.cs` et `AudioDirector.Musique.cs`. Après génération, réimporter les ressources dans Godot et lancer la suite de tests `fx`.

## Crédits

Voix Piper / SIWIS, [modèle français fr_FR-siwis-medium](https://huggingface.co/rhasspy/piper-voices/blob/main/fr/fr_FR/siwis/medium/MODEL_CARD), [corpus SIWIS](https://datashare.is.ed.ac.uk/handle/10283/2353), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Les annonces ont été synthétisées en français puis retravaillées pour le stade par transposition, compression et réverbération. Les inflexions peuvent varier légèrement d'une synthèse à l'autre.

Police des affiches Anton (SIL OFL 1.1), `assets/fonts/`.
