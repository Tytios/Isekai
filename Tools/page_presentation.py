"""Rassemble Presentation/index.html, ses images, ses polices et sa vidéo en un seul fichier à partager.

Usage : python Tools/page_presentation.py
Écrit « Presentation/Ponderis - présentation.html » (non suivi par Git : il pèse une douzaine de mégaoctets).
"""
import base64
import pathlib
import re

HERE = pathlib.Path(__file__).resolve().parent.parent / "Presentation"
KINDS = {".jpg": "image/jpeg", ".mp4": "video/mp4", ".ttf": "font/ttf"}


def data(name: str) -> str:
    path = HERE / name
    return f"data:{KINDS[path.suffix]};base64," + base64.b64encode(path.read_bytes()).decode()


page = (HERE / "index.html").read_text(encoding="utf8")
page = re.sub(r"polices/[\w-]+\.ttf", lambda m: data(m[0]), page)
page = page.replace("bande-annonce.mp4", data("bande-annonce.mp4"))

# Chaque image n'est écrite qu'une fois : le script la retrouve par son nom.
pictures = {p.stem: data(f"img/{p.name}") for p in sorted((HERE / "img").glob("*.jpg"))}
page = page.replace("img/${n}.jpg", "${IMG[n]}").replace("img/p_${n}.jpg", "${IMG['p_'+n]}")
page = page.replace("\"img/critique.jpg\" alt=\"\"></button>'", "\"'+IMG.critique+'\" alt=\"\"></button>'")
page = re.sub(r'(src|poster)="img/(\w+)\.jpg"', r'data-\1="\2"', page)
table = "const IMG={" + ",".join(f"{k}:'{v}'" for k, v in pictures.items()) + "};\n"
table += "for(const e of document.querySelectorAll('[data-src]'))e.src=IMG[e.dataset.src];\n"
table += "for(const e of document.querySelectorAll('[data-poster]'))e.poster=IMG[e.dataset.poster];\n"
page = page.replace("<script>\n{\n", "<script>\n{\n" + table)
assert "img/" not in re.sub(r"base64,[^'\")]+", "", page), "une image n'est pas rangée dans le fichier"

out = HERE / "Ponderis - présentation.html"
out.write_text(page, encoding="utf8")
print(out.name, round(out.stat().st_size / 1e6, 1), "Mo")
