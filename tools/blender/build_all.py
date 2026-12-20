"""Construit TOUS les modèles et les exporte en .glb (Blender 4.2 sans écran).

    /tmp/blender/blender -b -P tools/blender/build_all.py            # tout
    /tmp/blender/blender -b -P tools/blender/build_all.py -- pan_de_bois_long etal   # une sélection

Repère de jeu : x est, y haut, z sud. Voir common.py.
"""
import sys, os, importlib
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common
from common import *

# nom du modèle -> (module, fonction, dossier de sortie)
REGISTRE = [
    ('pan_de_bois_long', 'm_murs', 'pan_long', 'arena'),
    ('pan_de_bois_court', 'm_murs', 'pan_court', 'arena'),
    ('etal', 'm_murs', 'etal', 'arena'),
    ('etal_long', 'm_murs', 'etal_long', 'arena'),
    ('terrasse', 'm_terrasse', 'terrasse', 'arena'),
    ('tuyau_joueur', 'm_terrasse', 'tuyau_joueur', 'arena'),
    ('bouche_balle', 'm_terrasse', 'bouche_balle', 'arena'),
    ('tuyaux_deco', 'm_terrasse', 'tuyaux_deco', 'arena'),
    ('tour', 'm_tour', 'tour', 'arena'),
    ('monte_charge', 'm_tour', 'monte_charge', 'arena'),
    ('passerelle', 'm_tour', 'passerelle', 'arena'),
    ('lanceur', 'm_tour', 'lanceur', 'arena'),
    ('plot', 'm_tour', 'plot', 'arena'),
    ('sol', 'm_decor', 'sol', 'arena'),
    ('foule', 'm_decor', 'foule', 'arena'),
    ('place_troyes', 'm_decor', 'place_troyes', 'arena'),
    ('balle', 'm_props', 'balle', 'props'),
    ('bombe', 'm_props', 'bombe', 'props'),
    ('bouclier', 'm_props', 'bouclier', 'props'),
    ('caisse', 'm_props', 'caisse', 'props'),
]


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    rapport = []
    for nom, mod, fn, dossier in REGISTRE:
        if argv and nom not in argv:
            continue
        reset_scene()
        m = importlib.import_module(mod)
        objs = getattr(m, fn)()
        out = os.path.join(OUT_ARENA if dossier == 'arena' else OUT_PROPS, nom + '.glb')
        export(objs, out)
        mn, mx = spread_check(objs)
        rapport.append((nom, tri_count(objs), mat_names(objs), mn, mx, os.path.getsize(out)))
        print('OK %-18s %6d tris  mats=%s  emprise x[%.3f,%.3f] y[%.3f,%.3f] z[%.3f,%.3f]  %d Ko' % (
            nom, tri_count(objs), mat_names(objs), mn[0], mx[0], mn[1], mx[1], mn[2], mx[2], os.path.getsize(out) // 1024))
    return rapport


if __name__ == '__main__':
    main()
