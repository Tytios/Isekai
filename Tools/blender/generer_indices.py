"""Ce qu'on trouve au bout d'une enquête : une oie bien vivante, un poids de laiton.
    blender -b -P Tools/blender/generer_indices.py -- <dossier de sortie>
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, cylinder  # noqa: E402
from generer_village_vivant import rod  # noqa: E402

OUT = sys.argv[sys.argv.index("--") + 1]
decor.PALETTE.update({"plume": ((.78, .77, .72), 1.0), "plume_o": ((.56, .56, .54), 1.0), "bec": ((.80, .36, .06), .8), "oeil": ((.02, .02, .025), .3), "laiton_p": ((.52, .33, .09), .35), "laiton_c": ((.72, .50, .18), .3)})


def goose():
    b = Builder()
    # Le corps est une goutte couchée, le cou monte devant : on la reconnaît à la silhouette, de loin.
    for p, q, r, r1 in (((-.42, 0, .42), (-.10, 0, .34), .03, .20), ((-.10, 0, .34), (.20, 0, .36), .20, .19), ((.20, 0, .36), (.34, 0, .46), .19, .09),
                        ((.34, 0, .46), (.36, 0, .66), .09, .055), ((.36, 0, .66), (.38, 0, .82), .055, .055), ((.36, 0, .82), (.50, 0, .84), .075, .055)):
        rod(b, p, q, r, "plume", r1=r1, sides=8)
    rod(b, (.49, 0, .835), (.63, 0, .815), .042, "bec", r1=.018, sides=6)
    for side in (-1, 1):
        rod(b, (.14, .15 * side, .42), (-.30, .13 * side, .46), .12, "plume_o", r1=.02, sides=6)
        rod(b, (.46, .055 * side, .865), (.47, .066 * side, .865), .013, "oeil", sides=5)
        rod(b, (.02, .08 * side, .20), (.03, .08 * side, .02), .022, "bec", sides=5)
        rod(b, (.0, .08 * side, .015), (.13, .09 * side, .015), .02, "bec", r1=.05, sides=5)
    return b.finish("goose")


def brass_weight():
    b = Builder()
    cylinder(b, 0, 0, 0, .27, .18, "laiton_p", segments=10)
    cylinder(b, 0, 0, .27, .32, .18, "laiton_c", segments=10, top_radius=.12)
    rod(b, (0, 0, .31), (0, 0, .38), .05, "laiton_p", sides=8)
    rod(b, (0, 0, .38), (0, 0, .45), .085, "laiton_c", sides=8)
    return b.finish("brass_weight")


for make in (goose, brass_weight):
    made = make()
    decor.export(made, os.path.join(OUT, "traces", made.name + ".glb"))
