"""Fabrique les deux thèmes de l'interface (charte graphique) :

 - Assets/UI/isekai_theme.tres   : le cuir. Panneaux de jeu, menu principal : texte crème sur cuir sombre.
 - Assets/UI/notebook_theme.tres : le papier. Fenêtres du carnet : encre brune sur vieille feuille.

Même structure, deux palettes : changer une taille ici la change partout.
Usage : python Tools/generer_themes.py   (puis ouvrir ou importer le projet)
"""
import os

ROOT = os.path.join(os.path.dirname(__file__), "..", "Assets", "UI")

LEATHER = dict(
    text=(.93, .87, .75), muted=(.70, .60, .47), head=(.93, .76, .47), section=(.95, .78, .48), title=(.97, .90, .76), glow=(.10, .05, .02, .85),
    btn=(.16, .105, .070, .92), btn_edge=(.52, .38, .22, .8), hover=(.27, .18, .11, .97), hover_edge=(.93, .76, .47, 1), hover_text=(1, .95, .84),
    press=(.80, .61, .33, 1), press_edge=(.98, .87, .62, 1), press_text=(.13, .07, .03), off=(.12, .08, .055, .55), off_edge=(.4, .3, .2, .35),
    panel=(.12, .078, .052, .90), edge=(.45, .32, .19, .7), row=(.17, .112, .075, .88), row_edge=(.62, .46, .27, .8), active=(.28, .19, .10, .92), active_edge=(.95, .76, .42, 1),
    line=(.72, .54, .32, .6), tip=(.13, .085, .055, .97))
PAPER = dict(
    text=(.16, .095, .055), muted=(.38, .27, .17), head=(.45, .16, .08), section=(.45, .16, .08), title=(.17, .09, .05), glow=(.93, .84, .66, .75),
    btn=(.97, .90, .74, .28), btn_edge=(.28, .17, .10, .75), hover=(.98, .84, .52, .62), hover_edge=(.28, .15, .07, 1), hover_text=(.12, .06, .03),
    press=(.27, .155, .09, .96), press_edge=(.13, .07, .04, 1), press_text=(.98, .92, .78), off=(.60, .49, .34, .10), off_edge=(.35, .25, .16, .30),
    panel=(.95, .87, .70, .35), edge=(.30, .19, .11, .45), row=(.36, .22, .10, .10), row_edge=(.30, .18, .10, .50), active=(.98, .80, .42, .45), active_edge=(.55, .26, .08, 1),
    line=(.30, .18, .10, .55), tip=(.95, .88, .72, .98))


def color(c):
    c = tuple(c) + ((1,) if len(c) == 3 else ())
    return "Color(%s)" % ", ".join(f"{v:.3f}".rstrip("0").rstrip(".") for v in c)


def flat(name, bg, edge, margin, border=(1, 1, 1, 1), radius=(3, 3, 3, 3), shadow=None, center=True):
    out = [f'[sub_resource type="StyleBoxFlat" id="{name}"]']
    out += [f"content_margin_{s} = {v:.1f}" for s, v in zip(("left", "top", "right", "bottom"), margin)]
    out += [f"bg_color = {color(bg)}"] if center else ["draw_center = false"]
    out += [f"border_width_{s} = {v}" for s, v in zip(("left", "top", "right", "bottom"), border) if v]
    out += [f"border_color = {color(edge)}"]
    out += [f"corner_radius_{s} = {v}" for s, v in zip(("top_left", "top_right", "bottom_right", "bottom_left"), radius) if v]
    if shadow:
        out += [f"shadow_color = {color(shadow[0])}", f"shadow_size = {shadow[1]}"]
    return "\n".join(out) + "\n"


def font(name, base, spacing=0, embolden=0.0):
    extra = (f"spacing_glyph = {spacing}\n" if spacing else "") + (f"variation_embolden = {embolden}\n" if embolden else "")
    # Exo 2 prend le relais pour les signes que l'écriture à la main n'a pas (losanges, flèches).
    return f'[sub_resource type="FontVariation" id="{name}"]\nfallbacks = Array[Font]([ExtResource("exo")])\nbase_font = ExtResource("{base}")\n{extra}'


def theme(p):
    s = ['[gd_resource type="Theme" format=3]\n',
         '[ext_resource type="FontFile" path="res://Assets/Fonts/PatrickHand-Regular/PatrickHand-Regular.ttf" id="hand"]\n'
         '[ext_resource type="FontFile" path="res://Assets/Fonts/CaveatBrush-Regular/CaveatBrush-Regular.ttf" id="brush"]\n'
         '[ext_resource type="FontFile" path="res://Assets/Fonts/Exo2/Exo2-Variable.ttf" id="exo"]\n',
         font("font_main", "hand"), font("font_wide", "hand", 1, .25), font("font_window", "brush", 2), font("font_title", "brush", 8)]
    b, r = (26, 9, 26, 10), (4, 7, 3, 6)
    dark = (.05, .025, .01, .45)
    s += [flat("button_normal", p["btn"], p["btn_edge"], b, (1, 1, 2, 2), r), flat("button_hover", p["hover"], p["hover_edge"], b, (2, 2, 2, 3), r, (dark, 5)),
          flat("button_pressed", p["press"], p["press_edge"], b, (2, 2, 2, 2), r), flat("button_focus", p["btn"], p["hover_edge"], b, (2, 2, 2, 2), r, center=False),
          flat("button_disabled", p["off"], p["off_edge"], b, (1, 1, 1, 1), r), flat("panel_default", p["panel"], p["edge"], (16, 16, 16, 16)),
          # Le fond des fenêtres (feuille, cuir) est dessiné par WindowDressing : ici, seulement les marges.
          '[sub_resource type="StyleBoxEmpty" id="system_window"]\ncontent_margin_left = 40.0\ncontent_margin_top = 28.0\ncontent_margin_right = 40.0\ncontent_margin_bottom = 32.0\n',
          flat("row", p["row"], p["row_edge"], (18, 11, 16, 11), (0, 0, 0, 1), (2, 6, 2, 4)), flat("row_active", p["active"], p["active_edge"], (18, 11, 16, 11), (3, 0, 0, 1), (2, 6, 2, 4)),
          '[sub_resource type="StyleBoxEmpty" id="section"]\ncontent_margin_left = 24.0\n', f'[sub_resource type="StyleBoxLine" id="separator"]\ncolor = {color(p["line"])}\nthickness = 1\n',
          '[sub_resource type="StyleBoxEmpty" id="empty"]\n', flat("tooltip", p["tip"], p["edge"], (12, 8, 12, 8)),
          flat("scroll", p["edge"], p["edge"], (4, 4, 4, 4), (0, 0, 0, 0), (4, 4, 4, 4)), flat("scroll_hover", p["hover_edge"], p["edge"], (4, 4, 4, 4), (0, 0, 0, 0), (4, 4, 4, 4))]
    # Interrupteurs : plus bas que les boutons, pour que la page des options tienne dans l'écran.
    low = (26, 5, 26, 5)
    s += [flat("check_normal", p["btn"], p["btn_edge"], low, (1, 1, 2, 2), r), flat("check_hover", p["hover"], p["hover_edge"], low, (2, 2, 2, 3), r),
          flat("slider", p["row"], p["edge"], (4, 4, 4, 4), (1, 1, 1, 1), (4, 4, 4, 4)), flat("slider_fill", (.72, .46, .16), (.40, .23, .09), (4, 4, 4, 4), (1, 1, 1, 1), (4, 4, 4, 4))]
    # Cartes : de vraies cartes de papier, dans les deux thèmes. Cases d'objets : un fond de cuir.
    c, cr = (12, 10, 12, 10), (6, 6, 6, 6)
    s += [flat("card_normal", (.86, .76, .58), (.30, .19, .11), c, (2, 2, 2, 2), cr, ((0, 0, 0, .45), 6)), flat("card_hover", (.95, .86, .68), (.93, .70, .32), c, (3, 3, 3, 3), cr, ((.05, .02, 0, .6), 14)),
          flat("card_pressed", (.98, .88, .66), (1, .80, .36), c, (3, 3, 3, 3), cr, ((1, .62, .18, .45), 16)), flat("card_disabled", (.52, .44, .33), (.24, .16, .10), c, (2, 2, 2, 2), cr),
          flat("status_normal", (.66, .57, .62), (.36, .16, .36), c, (2, 2, 2, 2), cr, ((0, 0, 0, .45), 6)), flat("status_hover", (.75, .65, .71), (.62, .26, .60), c, (3, 3, 3, 3), cr, ((.05, 0, .05, .6), 14)),
          flat("slot_normal", (.135, .088, .058), (.36, .24, .14), (5, 5, 5, 5), (2, 2, 2, 2), cr), flat("slot_hover", (.21, .14, .085), (.93, .72, .38), (5, 5, 5, 5), (2, 2, 2, 2), cr, (dark, 5)),
          flat("slot_pressed", (.27, .17, .09), (1, .78, .36), (5, 5, 5, 5), (3, 3, 3, 3), cr, (dark, 6)), flat("slot_disabled", (.135, .088, .058, .45), (.36, .24, .14, .45), (5, 5, 5, 5), (1, 1, 1, 1), cr)]
    s.append("[resource]\ndefault_font = SubResource(\"font_main\")\ndefault_font_size = 22")

    def put(kind, **values):
        for key, value in values.items():
            group, name = key.split("__")
            text = f'SubResource("{value}")' if group in ("fonts", "styles") else color(value) if group == "colors" else value
            s.append(f"{kind}/{group}/{name} = {text}")

    def label(kind, c, size, face, **more):
        s.append(f'{kind}/base_type = &"Label"')
        put(kind, colors__font_color=c, font_sizes__font_size=size, fonts__font=face, **more)

    put("Button", colors__font_color=p["text"], colors__font_disabled_color=(*p["muted"], .6), colors__font_focus_color=p["text"], colors__font_hover_color=p["hover_text"],
        colors__font_hover_pressed_color=p["press_text"], colors__font_pressed_color=p["press_text"], font_sizes__font_size=21, fonts__font="font_wide",
        styles__disabled="button_disabled", styles__focus="button_focus", styles__hover="button_hover", styles__hover_pressed="button_pressed", styles__normal="button_normal", styles__pressed="button_pressed")
    put("CheckButton", colors__font_pressed_color=p["text"], colors__font_hover_pressed_color=p["hover_text"], styles__hover_pressed="check_hover", styles__pressed="check_normal", styles__normal="check_normal", styles__hover="check_hover")
    put("HSlider", styles__slider="slider", styles__grabber_area="slider_fill", styles__grabber_area_highlight="slider_fill")
    put("HSeparator", constants__separation=12, styles__separator="separator")
    put("VScrollBar", styles__grabber="scroll", styles__grabber_highlight="scroll_hover", styles__grabber_pressed="scroll_hover", styles__scroll="empty")
    put("Label", colors__font_color=p["text"])
    put("RichTextLabel", colors__default_color=p["text"])
    put("LineEdit", colors__font_color=p["text"], colors__font_placeholder_color=(*p["muted"], .7), colors__caret_color=p["text"], styles__normal="button_normal", styles__focus="button_focus")
    label("HeaderLabel", p["head"], 19, "font_wide")
    label("MutedLabel", p["muted"], 18, "font_main")
    label("NoticeLabel", p["text"], 23, "font_main")
    label("SectionLabel", p["section"], 21, "font_wide", styles__normal="section")
    halo = dict(colors__font_shadow_color=p["glow"], constants__shadow_offset_x=0, constants__shadow_offset_y=0)
    label("WindowTitle", p["title"], 44, "font_window", constants__shadow_outline_size=14, **halo)
    label("TitleLabel", p["title"], 118, "font_title", constants__shadow_outline_size=20, **halo)
    put("Panel", styles__panel="panel_default")
    put("PanelContainer", styles__panel="panel_default")
    for kind, box in (("Row", "row"), ("ActiveRow", "row_active"), ("SystemWindow", "system_window")):
        s.append(f'{kind}/base_type = &"PanelContainer"')
        put(kind, styles__panel=box)
    put("TooltipPanel", styles__panel="tooltip")
    put("TooltipLabel", colors__font_color=p["text"])
    ink, faint = (.16, .095, .055), (.30, .22, .15)
    for kind, face in (("CardButton", ("card_disabled", "card_hover", "card_pressed", "card_normal")), ("StatusCardButton", ("card_disabled", "status_hover", "card_pressed", "status_normal")),
                       ("SlotButton", ("slot_disabled", "slot_hover", "slot_pressed", "slot_normal"))):
        s.append(f'{kind}/base_type = &"Button"')
        put(kind, colors__font_color=ink, colors__font_hover_color=ink, colors__font_pressed_color=ink, colors__font_disabled_color=faint, font_sizes__font_size=16, fonts__font="font_main",
            styles__disabled=face[0], styles__focus="empty", styles__hover=face[1], styles__hover_pressed=face[2], styles__normal=face[3], styles__pressed=face[2])
    return "\n".join(s) + "\n"


for name, palette in (("isekai_theme", LEATHER), ("notebook_theme", PAPER)):
    with open(os.path.join(ROOT, name + ".tres"), "w", encoding="utf-8", newline="\n") as f:
        f.write(theme(palette))
