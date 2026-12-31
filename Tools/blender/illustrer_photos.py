"""Portraits et cartes des monstres, d'après les photos prises dans le jeu (« --studio=dossier ») : trait d'encre, liseré, fond.

Usage : blender -b -P illustrer_photos.py -- <dossier des photos> <Assets/Textures/Portraits> <Assets/CardArt> [noms…]
"""
import os
import random
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import studio_miniatures as studio  # noqa: E402
from studio_miniatures import BLUE, CYAN, GRAY, MX, MY, ORANGE, STEEL, VIOLET, WHITE  # noqa: E402

PHOTOS, PORTRAITS, CARDS, *only = sys.argv[sys.argv.index("--") + 1:]
RED = np.array([.95, .13, .20])
GREEN, GOLD, ICE, DUST, BROWN = (np.array(c) for c in ((.36, .85, .20), (1.0, .66, .16), (.55, .88, 1.0), (.42, .33, .26), (.50, .30, .15)))
s = studio
# Ce que le coup soulève ou lance : effets derrière, effets devant. Le reste se passe d'effet, le geste suffit.


def dust(x=MX, y=950, wide=420):
    return (s.smoke, x, y, wide, 34, DUST, 26)


EFFECTS = {
    **{k: ([dust()], []) for k in ("alpha_charge", "boar_charge", "ram_charge", "root_charge", "stump_charge", "claw_pounce", "were_leap", "sand_howl", "dune_burst")},
    **{k: ([dust(), (s.burst, MX, 900, 380, ORANGE, 19)], [(s.shards, MX, 900, 300, GRAY, 18, -90, 90)]) for k in ("golem_slam", "ogre_slam", "orc_crush", "giant_stomp", "yeti_fists", "ice_maul", "chief_smash")},
    **{k: ([(s.ring, MX, MY, 430, RED, 4)], []) for k in ("alpha_warcry", "chief_warcry", "orc_warcry", "bear_roar", "dragon_roar", "wolf_howl", "were_howl", "queen_shriek")},
    "skill_howl": ([(s.ring, MX, MY, 430, BLUE, 4), (s.glow, MX, MY, 420, BLUE, .5)], []),
    **{k: ([(s.slash, MX, 640, 440, -110, 70, 46, RED)], []) for k in ("bone_slash", "cursed_slash", "orc_cleave", "blade_sweep", "bear_swipe", "ice_swipe", "honey_claw", "were_rend", "dragon_tail", "ogre_club")},
    "death_cleave": ([(s.slash, MX, 640, 460, -120, 80, 60, VIOLET)], []),
    **{k: ([(s.shell, MX, 600, 400, 420, VIOLET)], []) for k in ("death_guard", "iron_wall")},
    **{k: ([(s.shell, MX, 600, 400, 420, STEEL)], []) for k in ("bone_guard", "golem_harden")},
    **{k: ([(s.glow, MX, 420, 420, VIOLET, .75), (s.ring, MX, 560, 420, VIOLET, 3)], []) for k in ("death_mark", "lich_curse", "shaman_curse", "shade_wail", "shade_touch", "soul_bolt")},
    **{k: ([(s.glow, MX, 480, 420, ICE, .7), (s.shards, MX, 600, 470, ICE, 26)], []) for k in ("frost_veil", "ice_lance", "grave_cold", "snow_boulder")},
    **{k: ([(s.glow, MX, 520, 420, GREEN, .5), (s.ring, MX, 600, 420, GREEN, 3)], []) for k in ("shaman_salve", "lich_stitch")},
    "shaman_ember": ([(s.glow, MX, 480, 420, ORANGE, .85), (s.shards, MX, 520, 440, GOLD, 22)], []),
    **{k: ([(s.glow, MX, 560, 420, BLUE, .5), (s.bolts, MX, 560, 860, CYAN, 6)], [(s.bolts, MX + 60, 540, 640, CYAN, 2)]) for k in ("beetle_spark", "storm_arc", "storm_charge")},
    "trident_thrust": ([(s.rush, 298, BLUE, 7, 240, 480)], []), "tidal_coil": ([(s.ring, MX, MY, 430, BLUE, 4)], []), "serpent_coil": ([(s.ring, MX, MY, 430, BLUE, 4)], []),
    **{k: ([(s.rush, 290, RED, 6, 260, 480)], []) for k in ("bone_arrow", "black_arrow", "goblin_arrow", "pinning_arrow", "goblin_stab", "amber_lance", "hornet_dart", "hornet_sting")},
}
# Un crachat sort de la gueule : l'endroit se lit sur la photo, avec le point le plus avancé du côté où la bête regarde.
SPITS = {"acid_jet": GREEN, "queen_acid": GREEN, "venom_jet": GREEN, "venom_spit": GREEN, "slime_spit": GREEN, "skill_acid_spit": GREEN, "ember_spit": ORANGE, "dragon_breath": ORANGE, "hell_breath": ORANGE,
         "amber_flow": GOLD, "honey_slap": GOLD, "spider_web": WHITE, "weaver_net": WHITE, "web_strands": WHITE}


def lay(name):
    path = lambda end: os.path.join(PHOTOS, name + end)
    if name.startswith("carte_"):
        card = name[6:]
        wide, high = s.W, s.H
        photo, position = s.read(path(".png"), wide, high), s.read(path("_position.exr"), wide, high)
        color, alpha = s.draw(photo, position, 2, 1.25)
        dice = random.Random(card)
        behind, ahead = EFFECTS.get(card, ([], []))
        rgb = s.neon(s.background(wide, high), dice, s.HEXAGON, 6, RED)
        for make, *args in behind:
            rgb = make(rgb, dice, *args)
        rgb = s.cut_out(np.clip(rgb, 0, 1), color, alpha, 8)
        for make, *args in ahead:
            rgb = make(rgb, dice, *args)
        if card in SPITS:
            rgb = spit(rgb, dice, alpha, SPITS[card])
        s.OUT = CARDS
        s.write(s.halve(s.sparks(rgb, dice, s.EMBER)), card)
        return
    side = 1024
    color, alpha = s.draw(s.read(path(".png"), side, side), s.read(path("_position.exr"), side, side), 2, 1.25)
    s.OUT = PORTRAITS
    s.write(s.halve(s.cut_out(s.background(side, side), color, alpha, 7)), name)


def spit(rgb, dice, alpha, tint):
    """Un jet, de la gueule vers le bord de l'image."""
    solid = np.argwhere(alpha > .5)
    row, column = solid[np.argmin(solid[:, 1] + np.abs(solid[:, 0] - s.H * .45) * .8)]
    x, y = column + MX - s.W / 2, row + MY - s.H / 2
    for k in range(7):
        rgb = s.streak(rgb, dice, (x + 20, y), (x - dice.uniform(170, 420), y + dice.uniform(-90, 130)), dice.uniform(12, 30), tint)
    return s.drops(s.glow(rgb, dice, x - 40, y, 110, tint, .9), dice, [(x - dice.uniform(90, 380), y + dice.uniform(-90, 170), dice.uniform(7, 16)) for _ in range(9)], tint)


for file in sorted(os.listdir(PHOTOS)):
    if file.endswith("_position.exr"):
        subject = file[:-len("_position.exr")]
        if not only or subject in only:
            lay(subject)
