"""Parcours à grimper sur les grands repères (demande de l'auteur, 01/01/2027) : des prises où poser le pied, du sol au sommet.

Utilisé par generer_reperes.py. Chaque repère dit de quoi il est fait (des tambours d'un mètre de haut) ; le parcours
serre la paroi et monte. Tout est mesuré ici : un saut trop long, ou une tête dans la pierre, arrête la génération.
Les mêmes prises sont écrites dans Data/Climbs/*.tres, que le jeu lit : ce qu'on voit est ce sur quoi on marche.
"""
import math
import os
import random

from mathutils import Vector
from mathutils.bvhtree import BVHTree

from generer_decor import add_limb, cylinder, prism

# Les mêmes nombres que Source/Isekai.Simulation/World/Climbing.cs.
GRAVITY, LEAP, STEP_UP, TALL = 19.0, 1.35, .35, 1.7
SLOWEST = 3.6
TAKE_OFF = math.sqrt(2 * GRAVITY * LEAP)
BODY = .4


class Course:
    def __init__(self, drums):
        self.drums = [(Vector(c), r, h) for c, r, h in drums]  # centre, rayon, demi-hauteur
        self.ledges = []  # (dessus, rayon, repos, matière)

    def clear(self, x, y, z, room):
        for c, r, h in self.drums:
            if c.z + h > z + STEP_UP and c.z - h < z + TALL + .2 and math.hypot(x - c.x, y - c.y) < r + room:
                return False
        return True

    def wall(self, x, y, z, along=None):
        """Le tambour le plus proche à cette hauteur : la distance à sa surface, et son axe."""
        found = [(math.hypot(x - c.x, y - c.y) - r, c) for c, r, h in along or self.drums if c.z + h > z - 1.5 and c.z - h < z + TALL]
        return min(found, key=lambda f: f[0]) if found else None

    def add(self, x, y, z, r=.85, rest=False, kind="slab"):
        self.ledges.append((Vector((x, y, z)), r, rest, kind))

    def hug(self, start, heading, top, rise=.95, step=2.35, r=.85, room=.95, turn=1, rests=5, kind="slab", stop=None, along=None):
        """Suit la paroi en montant : à chaque pas, la place dégagée la plus proche d'elle, en tournant toujours du même côté."""
        p = Vector(start)
        if not self.ledges:
            self.add(p.x, p.y, p.z, r, False, kind)
        while p.z < top - .01:
            z = min(top, p.z + rise)
            tries = []
            for k in range(72):
                a = k / 72 * math.tau
                q = p + Vector((math.cos(a), math.sin(a), 0)) * step
                half = (p + q) / 2
                if not self.clear(q.x, q.y, z, room) or not self.clear(half.x, half.y, z, BODY + .1):
                    continue
                near = self.wall(q.x, q.y, z, along)
                if near is None:
                    continue
                away, c = near
                spin = ((p.x - c.x) * (q.y - p.y) - (p.y - c.y) * (q.x - p.x)) * turn
                if spin < .35 * step * (p - c).xy.length:
                    continue
                bend = abs((a - heading + math.pi) % math.tau - math.pi)
                tries.append((away + .12 * bend, a, q))
            if not tries:
                raise SystemExit(f"PARCOURS : plus de paroi libre à {z:.1f} m")
            _, a, q = min(tries, key=lambda t: t[0])
            heading, p = a, Vector((q.x, q.y, z))
            rest = len(self.ledges) % rests == rests - 1
            self.add(p.x, p.y, p.z, r + (.3 if rest else 0), rest, kind)
            if stop and stop(p):
                break
        return p, heading

    def relax(self, body):
        """Écarte chaque prise de la vraie surface, là où le corps la toucherait encore (debout, et en vol vers elle)."""
        for _ in range(30):
            still = True
            for i, (p, r, rest, kind) in enumerate(self.ledges):
                if kind in ("cap", "post"):
                    continue
                spots = [p + Vector((0, 0, up)) for up in (.5, 1.0, 1.5)]
                for near in self.ledges[max(0, i - 1):i + 2]:
                    spots += [p.lerp(near[0], .35) + Vector((0, 0, up)) for up in (.9, 1.5)]
                for s in spots:
                    hit, _, _, far = body.find_nearest(s, .46)
                    if hit is None:
                        continue
                    way = Vector((s.x - hit.x, s.y - hit.y, 0))
                    if way.length > .02:
                        p += way.normalized() * min(.12, .47 - far)
                        still = False
            if still:
                break

    def draw(self, b, body, seed):
        """Les prises, et ce qui les tient à la paroi."""
        rng = random.Random(seed)
        for top, r, rest, kind in self.ledges:
            if kind == "none":
                continue
            wall, *_ = body.find_nearest(top - Vector((0, 0, .5))) if body else (None,)
            if kind == "deck":
                toward = math.atan2(wall.y - top.y, wall.x - top.x)
                along, across = Vector((math.cos(toward), math.sin(toward), 0)), Vector((-math.sin(toward), math.cos(toward), 0))
                count = 4 if r < 1 else 5 if r < 1.5 else 7
                wide = 2 * r * .94 / count
                for k in range(count):
                    side = -r * .94 + wide * (k + .5)
                    reach = math.sqrt(max(r * r - side * side * .55, .1))
                    drop = rng.uniform(0, .02)
                    at = top + across * side - Vector((0, 0, .12 + drop))
                    poly = [at + along * s * reach * rng.uniform(.95, 1.04) + across * t * wide * .47 for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
                    prism(b, poly, Vector((0, 0, .12)), "bois")
                for t in (-.55, .55):
                    a = top + across * r * t - Vector((0, 0, .20))
                    add_limb(b, a - along * r * .8, a + along * max(r, (wall - top).xy.length + .25), .085, .085, 4)
                    low, *_ = body.find_nearest(a - Vector((0, 0, 1.3)))
                    add_limb(b, a - along * r * .55, low + along * .15, .07, .07, 4)
            elif kind == "shelf":
                cylinder(b, top.x, top.y, top.z - .16, top.z, r * .98, "toile_creme", segments=9, top_radius=r)
                cylinder(b, top.x, top.y, top.z - .46, top.z - .16, r * .45, "tronc", segments=9, top_radius=r * .95)
                add_limb(b, top - Vector((0, 0, .36)), wall + (wall - top).normalized() * .2, r * .36, r * .30, 6)
            elif kind == "nest":
                for k in range(26):
                    a = k / 26 * math.tau + rng.uniform(-.1, .1)
                    c = top + Vector((math.cos(a), math.sin(a), 0)) * r * 1.02
                    t = Vector((-math.sin(a), math.cos(a), rng.uniform(-.25, .25))) * r * .42
                    add_limb(b, c - t + Vector((0, 0, rng.uniform(-.3, .12))), c + t + Vector((0, 0, rng.uniform(-.3, .12))), .07, .05, 4)
                cylinder(b, top.x, top.y, top.z - .5, top.z, r * .55, "tronc", segments=10, top_radius=r)
            elif kind == "cap":
                cylinder(b, top.x, top.y, top.z - .36, top.z - .08, r * .9, "roche_sombre", segments=8, top_radius=r)
                cylinder(b, top.x, top.y, top.z - .08, top.z, r, "toile_creme", segments=8, top_radius=r * .97)
            elif kind == "post":
                cylinder(b, top.x, top.y, -1.0, top.z, r * 1.06, "roche_sombre", segments=7, top_radius=r)
                cylinder(b, top.x, top.y, top.z - .10, top.z + .005, r, "toile_creme", segments=7, top_radius=r * .97)
            else:
                cylinder(b, top.x, top.y, top.z - .5, top.z - .08, r * .62, "roche_sombre", segments=7, top_radius=r)
                cylinder(b, top.x, top.y, top.z - .08, top.z, r, "toile_creme", segments=7, top_radius=r * .97)
                hold = min(.42, r * .48)
                add_limb(b, top - Vector((0, 0, hold + .1)), wall + (wall - top).normalized() * .35, hold, hold, 6)

    def check(self, obj, name):
        """Rejoue chaque saut contre le vrai modèle, au pas le plus lent."""
        mesh = obj.data
        tree = BVHTree.FromPolygons([v.co.copy() for v in mesh.vertices], [tuple(p.vertices) for p in mesh.polygons])
        bad = []
        for i, ((p, rp, _, _), (q, rq, _, _)) in enumerate(zip(self.ledges, self.ledges[1:])):
            flat = (q - p).xy.length
            rise = q.z - p.z
            if rise > LEAP - .2:
                bad.append(f"{i} : {rise:.2f} m à monter")
                continue
            air = (TAKE_OFF + math.sqrt(TAKE_OFF ** 2 - 2 * GRAVITY * max(rise, -3))) / GRAVITY
            gap = flat - rp - rq
            if gap > SLOWEST * air * .72:
                bad.append(f"{i} : {gap:.2f} m de vide")
            # Il part du bord et vise le milieu de la suivante.
            way = (q - p).normalized()
            a, c = p + Vector((way.x, way.y, 0)) * min(rp * .55, flat * .3), q
            span = (c - a).xy.length
            last = min(air, span / SLOWEST)
            for k in range(1, 12):
                t = last * k / 12
                feet = a.lerp(c, min(1, t * SLOWEST / span))
                feet.z = max(p.z + TAKE_OFF * t - GRAVITY * t * t / 2, q.z if (feet.xy - q.xy).length < rq else -99)
                for up in (.55, 1.0, 1.42):
                    hit = tree.find_nearest(feet + Vector((0, 0, up)), .26)
                    # Le rebord de la prise visée ne compte pas : on passe par-dessus en montant (ClimbingTests le rejoue).
                    if hit[0] is not None and not any(s.z - .55 < hit[0].z < s.z + .05 and (hit[0].xy - s.xy).length < rs * 1.1 for s, rs in ((p, rp), (q, rq))):
                        if not bad or not bad[-1].startswith(f"{i} :"):
                            bad.append(f"{i} : touche à {up} m, {k}/12, en {tuple(round(v, 1) for v in hit[0])}")
                        break
        for i, (p, r, _, _) in enumerate(self.ledges):
            for up in (.5, 1.0, 1.45):
                hit = tree.find_nearest(p + Vector((0, 0, up)), .3)
                if hit[0] is not None:
                    bad.append(f"prise {i} : pas la place de s'y tenir, {up} m, {tuple(round(v, 1) for v in hit[0])}")
        print(f"PARCOURS {name} : {len(self.ledges)} prises, sommet à {self.ledges[-1][0].z:.1f} m, {len(bad)} défaut(s)")
        for line in bad:
            print("  DEFAUT", line)
        return not bad

    def write(self, path, chest, reward):
        """La ressource que le jeu lit ; Blender (x, y, z) devient Godot (x, z, -y)."""
        v4 = lambda items: ", ".join(f"{c.x:.3f}, {c.z:.3f}, {-c.y:.3f}, {w:.3f}" for c, w in items)
        items, copper = reward
        drums = [(c, r) for c, r, _ in self.drums]
        ext = "".join(f'[ext_resource type="Resource" path="res://Data/Items/{i}.tres" id="{i}"]\n' for i, _ in items)
        text = f"""[gd_resource type="Resource" script_class="ClimbResource" format=3]

[ext_resource type="Script" path="res://Scripts/Data/ClimbResource.cs" id="script"]
{ext}
[resource]
script = ExtResource("script")
Ledges = PackedVector4Array({v4([(p, r) for p, r, _, _ in self.ledges])})
Rests = PackedInt32Array({", ".join(str(i) for i, l in enumerate(self.ledges) if l[2])})
Drums = PackedVector4Array({v4(drums)})
DrumHeights = PackedFloat32Array({", ".join(f"{h:.3f}" for _, _, h in self.drums)})
Chest = Vector3({chest.x:.3f}, {chest.z:.3f}, {-chest.y:.3f})
RewardItems = [{", ".join(f'ExtResource("{i}")' for i, _ in items)}]
RewardCounts = PackedInt32Array({", ".join(str(n) for _, n in items)})
RewardCopper = {copper}
"""
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)


def column(path, radii, low, high):
    """Des tambours empilés le long d'un axe brisé."""
    drums, z = [], low
    while z < high:
        mid = z + .5
        for (p, q), (r0, r1) in zip(zip(path, path[1:]), zip(radii, radii[1:])):
            if p.z <= mid <= q.z or (mid < path[0].z and p == path[0]):
                t = max(0, min(1, (mid - p.z) / (q.z - p.z)))
                c = p.lerp(q, t)
                drums.append((Vector((c.x, c.y, mid)), r0 + (r1 - r0) * t, .5))
                break
        z += 1
    return drums
