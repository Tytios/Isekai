"""Pages du carnet de collection (Data/Collection), inscrites au catalogue, et leur anglais. Usage : python Tools/generer_collection.py"""
import os
import re

from generer_betes_region import ROOT, quote, write

BEASTS, FISH, FINDS = 0, 1, 2
PAGES = {
    "rank_e": dict(title=("RANG E", None), kind=BEASTS, rank=0, copper=60, gifts={"road_feast": 2}, words=("Toutes les petites, déjà. Dans le temps, tu me ramenais des scarabées. C’était mieux rangé.", "All the little ones already. You used to bring me beetles. They were better behaved.")),
    "rank_d": dict(title=("RANG D", None), kind=BEASTS, rank=1, copper=120, gifts={"strong_potion": 2}, words=("Je les dessine, et je ne dis rien à ton père. Tiens. C’est pour la prochaine page, et pour les bandages.", "I’m drawing them, and I’m not telling your father. Here. That’s for the next page, and for bandages.")),
    "rank_c": dict(title=("RANG C", None), kind=BEASTS, rank=2, copper=240, gifts={"mana_crystal": 1}, words=("Celui-là avait combien de dents ? … Non. Ne me dis pas. Je vais en mettre beaucoup.", "How many teeth did that one have? … No. Don’t tell me. I’ll put in plenty.")),
    "rank_b": dict(title=("RANG B", None), kind=BEASTS, rank=3, copper=450, gifts={"vigor_elixir": 2}, words=("Il a fallu que je rallonge la feuille. Assieds-toi cinq minutes. Mange quelque chose. Après, tu repartiras.", "I had to add a strip to the sheet. Sit down for five minutes. Eat something. Then you can go.")),
    "rank_a": dict(title=("RANG A", None), kind=BEASTS, rank=4, copper=900, gifts={"mana_crystal": 3}, words=("Il existe trois dessins de cette page dans tout le pays. Les deux autres sont faux. Je le sais, maintenant.", "There are three drawings of this page in the whole country. The other two are wrong. I know that now.")),
    "rank_s": dict(title=("RANG S", None), kind=BEASTS, rank=5, copper=2000, gifts={"mana_crystal": 5}, words=("Je n’ai rien à t’apprendre là-dessus. Personne n’a rien à t’apprendre là-dessus. Viens là que je te regarde.", "I’ve nothing to teach you about these. Nobody has anything to teach you about these. Come here and let me look at you.")),
    "region_essarts": dict(title=("BÊTES DES ESSARTS", "BEASTS OF LES ESSARTS"), kind=BEASTS, region="essarts", copper=180, gifts={"heartwood": 3}, words=("Une avec un arbre sur le dos ? Et tu as compté les branches ? … Tu tiens ça de moi.", "One with a tree on its back? And you counted the branches? … You get that from me.")),
    "region_valronce": dict(title=("BÊTES DE VALRONCE", "BEASTS OF VALRONCE"), kind=BEASTS, region="valronce", copper=280, gifts={"honey_jar": 2, "tonic": 2}, words=("La page colle. Ce n’est pas grave. On dira que c’est un détail d’époque.", "The page is sticky. Never mind. We’ll call it a period detail.")),
    "region_hauteclame": dict(title=("BÊTES DE HAUTECLAME", "BEASTS OF HAUTECLAME"), kind=BEASTS, region="hauteclame", copper=380, gifts={"moonstone": 3}, words=("J’ai dessiné l’éclair en dernier. C’est ce qu’il y a de plus dur, l’éclair. Après toi, qui ne tenais jamais en place.", "I drew the lightning last. Lightning’s the hardest thing to draw. After you, who never sat still.")),
    "waters_near": dict(title=("EAUX DE TOUS LES JOURS", "EVERYDAY WATERS"), kind=FISH, entries=["roach", "perch", "trout", "carp", "eel", "pike"], copper=80, gifts={"travel_ration": 2, "camp_kit": 1}, words=("Six poissons, six portraits. Le gardon a bougé. Prends ça, tu manges mal dehors, je le sais.", "Six fish, six portraits. The roach moved. Take this; you eat badly out there, I know you do.")),
    "waters_far": dict(title=("EAUX LOINTAINES", "FAR WATERS"), kind=FISH, entries=["char", "chitte", "black_toothfish", "stone_grouper"], copper=220, gifts={"vigor_elixir": 1}, words=("Je n’étais jamais allée assez loin pour en voir un. Maintenant si, un peu.", "I’d never been far enough to see one of those. Now I have, in a way.")),
    "waters_rare": dict(title=("CEUX DONT ON PARLE", "THE ONES THEY TALK ABOUT"), kind=FISH, entries=["golden_goby", "moon_trout", "old_whiskers"], copper=320, gifts={"mana_crystal": 1}, words=("Firmin jure que le Vieux Moustachu n’existe pas. Je vais accrocher la page en face de chez lui.", "Firmin swears Old Whiskers doesn’t exist. I’m going to pin this page up opposite his house.")),
    "herbs": dict(title=("SIMPLES", "HERBS"), kind=FINDS, entries=["vital_herb", "bitter_root", "geranium", "mist_flower"], copper=70, gifts={"poultice": 3}, words=("Elles vont sécher entre deux cartes. Dans dix ans, la page sentira encore.", "They’ll dry between two maps. In ten years the page will still smell of them.")),
    "woods": dict(title=("SOUS LES ARBRES", "UNDER THE TREES"), kind=FINDS, entries=["goyavier", "combava", "wood_log", "heartwood", "earthworm"], copper=60, gifts={"camp_kit": 1, "travel_ration": 2}, words=("Un ver de terre. Tu as mis un ver de terre dans mon herbier. … Il est très ressemblant.", "An earthworm. You put an earthworm in my herbal. … It’s a very good likeness.")),
    "stones": dict(title=("PIERRES", "STONES"), kind=FINDS, entries=["flat_stone", "iron_ore", "moonstone"], copper=90, gifts={"whetstone": 2}, words=("On ne colle pas des pierres sur une page. On les pose à côté. C’est ça, le secret de la cartographie.", "You don’t glue stones to a page. You put them next to it. That’s the secret of mapmaking.")),
}
START, STOP = "# ── collection (Tools/generer_collection.py) ──", "# ── fin de la collection ──"

if __name__ == "__main__":
    english = {}
    for id_, p in PAGES.items():
        gifts = "raw:Dictionary[String, int]({" + ", ".join(f'"{k}": {v}' for k, v in p["gifts"].items()) + "})"
        write(f"Data/Collection/{id_}.tres", "CollectionPageResource", "Scripts/Data/CollectionPageResource.cs", dict(
            Id=id_, Title=p["title"][0], Kind=p["kind"], Entries="raw:PackedStringArray(" + ", ".join(quote(e) for e in p.get("entries", [])) + ")",
            Region=p.get("region", ""), Rank=p.get("rank", 0), Copper=p["copper"], Gifts=gifts, Words=p["words"][0]))
        english.update({a: b for a, b in (p["title"], p["words"]) if b})
    path = os.path.join(ROOT, "Data", "catalog.tres")
    text = open(path, encoding="utf-8").read()
    for id_ in PAGES:
        if f'id="cp_{id_}"' not in text:
            end = text.index("\n", text.rindex("[ext_resource")) + 1
            text = text[:end] + f'[ext_resource type="Resource" path="res://Data/Collection/{id_}.tres" id="cp_{id_}"]\n' + text[end:]
    text = re.sub(r"^Collection = .*\n", "", text, flags=re.M).rstrip("\n") + "\nCollection = [" + ", ".join(f'ExtResource("cp_{i}")' for i in PAGES) + "]\n"
    open(path, "w", encoding="utf-8", newline="\n").write(text)
    path = os.path.join(ROOT, "Locale", "en.po")
    text = open(path, encoding="utf-8").read()
    if START in text:
        text = text[:text.index(START)].rstrip("\n") + "\n" + text[text.index(STOP) + len(STOP):].lstrip("\n")
    known = set(re.findall(r'^msgid (".*")$', text, flags=re.M))
    out = [START] + [f"\n#: collection\nmsgid {quote(a)}\nmsgstr {quote(b)}" for a, b in english.items() if quote(a) not in known]
    open(path, "w", encoding="utf-8", newline="\n").write(text.rstrip("\n") + "\n\n" + "\n".join(out) + "\n" + STOP + "\n")
    print(len(PAGES), "pages")
