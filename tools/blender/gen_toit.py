"""Exporte la carte Toit : assets/models/toit.glb (décor proche) et toit_ville.glb (skyline), plus leurs versions _quest
(détails retirés, fusion par matériau).
Autres cartes : toit_fosse, toit_tour, toit_court, toit_long (même toit, dimensions et fosse de chaque carte, voir map_toit.VARIANTS).
Usage : blender --background --python tools/blender/gen_toit.py -- assets/models [noms...]"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402

import kc  # noqa: E402
import lib  # noqa: E402
import map_toit  # noqa: E402
import city_kit  # noqa: E402
import quest  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
out = argv[0] if argv else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "assets", "models")
os.makedirs(out, exist_ok=True)

only = argv[1:]
jobs = [("toit_ville", map_toit.build_ville, False), ("toit_ville_quest", map_toit.build_ville, True)]
for v in map_toit.VARIANTS:
    jobs += [(v, map_toit.build_toit, False), (v + "_quest", map_toit.build_toit, True)]

for name, fn, light in jobs:
    if only and name not in only:
        continue
    lib.reset()
    map_toit.configure(name.replace("_quest", "") if fn is map_toit.build_toit else "toit")
    city_kit.QUEST = light
    fn()
    kc.prepare_gltf_materials()
    if light:
        quest.merge_by_material(sectors=8 if name.startswith("toit_ville") else 1)
    out_glb = os.path.join(out, name + ".glb")
    t = lib.export(out_glb)
    sz_kb = os.path.getsize(out_glb) // 1024
    budget = 35000 if light else 50000
    print(f"[Toit] {name}.glb: {t} tris, {sz_kb} Ko (budget <= {budget})")
    assert t <= budget, f"{out_glb} exceeds budget: {t} > {budget}"
