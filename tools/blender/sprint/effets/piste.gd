extends Node
## Cinq événements indépendants pour ne jamais attendre la fin d'un son
## avant de confirmer l'entrée suivante.
var cues := {}
var voice := {}
var sequence := 0
var family := 0
const SONS := ["charge","verrou","depart","vol","prise"]

func _ready() -> void:
    for key in SONS:
        var channel := AudioStreamPlayer.new()
        channel.volume_db = -3.
        voice[key] = channel
        add_child(channel)
        for i in 9:
            var id := str(["","k","p"][i/3])+str(key)+str(i%3)
            var path := "res://sons/"+id+".wav"
            if ResourceLoader.exists(path):
                cues[id] = load(path)
            else:
                # Lecture des WAV PCM mono 16 bits produits par sons.py
                # dans un projet qui n'a pas encore été importé.
                var data := FileAccess.get_file_as_bytes(path)
                if data.size()<44: continue
                var stream := AudioStreamWAV.new()
                stream.format = AudioStreamWAV.FORMAT_16_BITS
                stream.mix_rate = 48000
                stream.data = data.slice(44)
                cues[id] = stream

func play(key:String,rate:float=1.) -> void:
    if key=="charge": sequence = (sequence+1)%3
    if key=="depart": voice.charge.stop()
    if key=="prise": voice.vol.stop()
    var cue = cues.get(str(["","k","p"][family])+key+str(sequence))
    if cue:
        voice[key].stream = cue
        voice[key].pitch_scale = rate
        voice[key].play()

func stop() -> void:
    for player in voice.values(): player.stop()
