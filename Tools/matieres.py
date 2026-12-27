"""Donne à chaque matière des modèles sa façon de prendre la lumière : mat, satiné, poli, métallique.

Une seule table, par nom de matière, pour tout le jeu. Seule la description des matières change dans les .glb :
ni les formes ni les couleurs. Peut être relancé sans risque, et doit l'être après avoir régénéré des modèles.

    python Tools/matieres.py            applique la table
    python Tools/matieres.py --check    dit seulement ce qui n'est pas à jour
"""
import glob
import json
import struct
import sys

# Nom : (rugosité, part de métal). Un nom absent garde ce que Blender lui a donné.
TABLE = {
    # Métaux : ils reflètent le ciel, chaque facette le sien.
    "acier": (0.26, 0.40), "acier_sombre": (0.32, 0.45), "acier_noir": (0.30, 0.45), "metal": (0.38, 0.45), "fer_brut": (0.55, 0.45),
    "etain": (0.34, 0.45), "or": (0.28, 0.30), "cuivre": (0.30, 0.45), "bronze": (0.36, 0.45), "rouille": (0.82, 0.25), "minerai": (0.42, 0.40),
    # Cuirs : satinés, sans éclat.
    "cuir": (0.58, 0.0), "cuir_sombre": (0.55, 0.0), "cuir_clair": (0.60, 0.0), "semelle": (0.70, 0.0),
    # Bois travaillés et cirés ; les bois gris et les troncs restent mats.
    "bois": (0.74, 0.0), "bois_clair": (0.66, 0.0), "bois_neuf": (0.76, 0.0), "plancher_b": (0.62, 0.0), "plancher_c": (0.62, 0.0),
    # Ardoises, tuiles et dalles : un reflet rasant, comme un toit après la rosée.
    **{n: (0.62, 0.0) for n in ("ardoise", "ardoise_b", "ardoise_c", "ardoise_v", "ardoise_v_b", "ardoise_v_c")},
    **{n: (0.70, 0.0) for n in ("tuile_toit", "tuile_toit_b", "tuile_toit_c", "toit_nuit", "toit_nuit_vif", "toit_brun", "toit_brun_vif", "sol_dalle", "sol_dalle_b")},
    # Verre, eau, yeux, choses mouillées ou polies.
    "vitre": (0.12, 0.0), "verre_vert": (0.10, 0.0), "eau": (0.08, 0.0), "oeil": (0.12, 0.0), "encre": (0.25, 0.0), "mana": (0.28, 0.0), "miel": (0.10, 0.0),
    **{n: (0.15, 0.0) for n in ("iris_brun", "iris_bleu", "iris_vert", "iris_noisette")},
    # Cheveux, peaux, os et carapaces.
    **{n: (0.42, 0.0) for n in ("cheveux_noirs", "cheveux_gris", "cheveux_roux", "cheveux_bruns", "cheveux_blancs")},
    "os": (0.62, 0.0), "croc": (0.38, 0.0), "corne": (0.45, 0.0),
    **{n: (0.32, 0.0) for n in ("chitine", "chitine_claire", "chitine_noire", "chitine_dorees", "frelon", "frelon_or")},
    "scarabee": (0.24, 0.35), "scarabee_clair": (0.28, 0.35),
    # Feuillages : une feuille est un peu cireuse, une aiguille non.
    "feuillu": (0.70, 0.0), "feuillu_clair": (0.70, 0.0), "geranium": (0.66, 0.0), "vacoa_clair": (0.60, 0.0),
}


def apply(path, write):
    """Rend le nombre de matières changées dans ce modèle."""
    data = open(path, "rb").read()
    size = struct.unpack("<I", data[12:16])[0]
    scene = json.loads(data[20:20 + size])
    changed = 0
    for material in scene.get("materials", []):
        if material.get("name") not in TABLE:
            continue
        rough, metal = TABLE[material["name"]]
        surface = material.setdefault("pbrMetallicRoughness", {})
        if abs(surface.get("roughnessFactor", 1) - rough) > 0.001 or abs(surface.get("metallicFactor", 1) - metal) > 0.001:
            surface["roughnessFactor"], surface["metallicFactor"] = rough, metal
            changed += 1
    if changed and write:
        text = json.dumps(scene, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
        text += b" " * (-len(text) % 4)
        rest = data[20 + size:]
        with open(path, "wb") as out:
            out.write(struct.pack("<4sII", b"glTF", 2, 20 + len(text) + len(rest)) + struct.pack("<I4s", len(text), b"JSON") + text + rest)
    return changed


if __name__ == "__main__":
    check = "--check" in sys.argv
    counts = [apply(path, not check) for path in glob.glob("Assets/Models/**/*.glb", recursive=True)]
    print(f"{sum(1 for c in counts if c)} modèles sur {len(counts)}, {sum(counts)} matières {'à mettre à jour' if check else 'mises à jour'}.")
    sys.exit(1 if check and any(counts) else 0)
