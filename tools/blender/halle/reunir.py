"""Archive hors ligne de la revue accompagnée d'un instantané PC du projet."""
from pathlib import Path
import json
import re
import sys
import zipfile

PROJECT = Path(__file__).resolve().parents[3]
TEMPLATE = Path(__file__).with_name("revue.html")
GUIDE = """DOGEBALL VR   /   HALLE 10

Décompresse tout le dossier avant de l’ouvrir.

REVUE
Ouvre Comparatif.html. Sur l’accueil, clique sur le ballon pour voir le départ du match.
Glisse sur les vues Blender pour faire tourner les pièces et sur les comparaisons pour
retrouver l’ancienne version. Les flèches du clavier changent la vue. F agrandit l’image.

JEU SUR PC
Dans Projet, lance Jouer-PC.cmd. Le jeu s’ouvre sur le terrain. Clique sur le ballon
ou sur Jouer. La cible mène aux sept exercices, la caméra lance la tribune.
Déplacement avec ZQSD ou WASD et visée à la souris. Clic droit pour prendre,
clic gauche maintenu puis relâché pour tirer, Espace pour parer, F pour passer.
P ouvre la pause. L en pause rouvre l’accueil.

Le projet source nécessite le SDK .NET et Godot 4.3 .NET. Le premier lancement importe
les ressources. Les commandes de compilation et de test se trouvent dans
Projet/tools/blender/halle/README.md. Les deux lanceurs de salle sont séparés du jeu local.

MODÈLES
Modeles contient les fichiers de travail Blender et les modèles GLB de présentation.
Dans Halle10.blend, activer la collection Service pour voir le présentoir de l’accueil.
Sources contient les éléments de décor et les pistes d’exercice. Les versions optimisées
pour PC et Quest sont sous Projet/assets/models/halle.

PRISES DE VUES
Parcours.mp4 montre le menu, la partie, la pause et la tribune. Exercices.mp4 suit les
sept gestes. Les deux films utilisent les entrées programmées dans Godot sur PC, avec
le son du jeu. Halle10.mp4 montre les passes de l’échauffement avec des sons synchronisés
au montage. Les vues des manettes sont simulées sur PC. Les rendus à 360° viennent de Blender.
Les trois planches de dessin sont des références. Cette archive ne contient pas d’APK.
"""

def sources():
    for name in ("EvaArene.csproj", "EvaArene.sln", "project.godot", "openxr_action_map.tres",
                 "Jouer-PC.cmd", "Salle-LAN.cmd", "Salle-USB.cmd", "tools/.gdignore",
                 "tools/Jouer-PC.ps1", "tools/Salle-PC.ps1", "tools/audio/gen_halle.py", ".gitignore"):
        yield PROJECT/name
    allowed = {
        "assets": "glb gltf wav png svg ttf md txt res import gdshader gdshaderinc",
        "maps": "json", "config": "json", "scenes": "tscn", "scripts": "cs",
        "shaders": "gdshader gdshaderinc", "tools/blender/halle": "py gd md html",
    }
    for folder,suffixes in allowed.items():
        for path in sorted((PROJECT/folder).rglob("*")):
            if not path.is_file() or "__pycache__" in path.parts:
                continue
            if path.suffix[1:] in suffixes.split():
                yield path
            elif folder!="tools/blender/halle" and not path.name.startswith("."):
                raise ValueError(f"Vérifier cette dépendance avant de réunir le projet : {path}")

def build(root):
    root=root.resolve(strict=True)
    page=TEMPLATE.read_text(encoding="utf-8")
    page=re.sub('<a id="archive".*?</a>',"",page,flags=re.S)
    groups=json.loads(page.split("const series=",1)[1].split(";\n",1)[0])
    media={"Images/Anton-Regular.ttf","Images/OFL.txt","Images/ecusson.svg","Images/dogeball.svg","Avant-Apres.jpg"}
    media.update(re.findall('<a download href="([^"]+)"',page))
    for _,_,shots in groups:
        for shot in shots:
            key,_,path,_=shot[:4]
            media.add("Images/v-"+key+".jpg")
            if path.startswith("@"):
                media.update(f"Rotation/{path[1:]}/{i:02}.jpg" for i in range(72))
            else:
                media.add(path)
            media.update(x for x in shot[4:] if x)
    media.update(f"Sources/{name}.blend" for name in ("service","atelier","piste","verriere"))
    media.update(f"Modeles/{name}.blend" for name in ("Ballon","Studio","Prise","Paume","Halle10","Chaussures","Fleche-10","Relais","Sillage"))
    media.update(f"Modeles/{name}.png" for name in ("Studio","Empeigne","Crampons","Prise","Ballon","Paume","Trio"))
    for d in ("Final","Avant","ManettesC","Leger"):
        media.update(f"{d}/{p.name}" for p in (root/d).glob("*.png"))
    assert not any(name.startswith(("Original/","../")) or "\\" in name for name in media)
    for name in media:
        p=(root/name).resolve(strict=True)
        assert root in p.parents and p.is_file() and p.stat().st_size>64,name
    (root/"LIRE-MOI.txt").write_text(GUIDE,encoding="utf-8-sig")
    media.add("LIRE-MOI.txt")
    output=root/"Halle10-Atelier.zip"
    draft=output.with_suffix(".zip.tmp")
    packed={"png","jpg","mp4","blend","zip"}
    def put(z,p,name):
        mode=zipfile.ZIP_STORED if p.suffix[1:] in packed else zipfile.ZIP_DEFLATED
        z.write(p,name,compress_type=mode,compresslevel=5)
    with zipfile.ZipFile(draft,mode="w",compression=zipfile.ZIP_DEFLATED,compresslevel=5) as z:
        z.writestr("Comparatif.html",page.encode("utf-8"))
        for name in sorted(media):
            put(z,root/name,name)
        for p in sources():
            assert PROJECT in p.resolve(strict=True).parents
            put(z,p,"Projet/"+p.relative_to(PROJECT).as_posix())
        for p in (root/"References").glob("*.png"):
            if "References/"+p.name in media:
                put(z,p,"Projet/design/personnages/halle-10/"+p.name)
    with zipfile.ZipFile(draft) as z:
        check=z.testzip()
        if check:raise ValueError(check)
        keys=set(z.namelist())
        assert len(keys)==len(z.infolist()) and media<=keys
        for key in keys:
            if key.endswith(".glb"):
                with z.open(key) as stream:
                    assert stream.read(8)==b"glTF\x02\x00\x00\x00",key
        print(len(keys),"fichiers,",len(media),"medias,",sum(len(g[2]) for g in groups),"vues")
        print("CRC OK",draft.stat().st_size)
    draft.replace(output)
    print(output)

if __name__=="__main__":
    build(Path(sys.argv[1]))
