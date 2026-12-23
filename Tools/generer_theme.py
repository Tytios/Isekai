"""Fabrique le thème de l'interface (charte graphique) : Assets/UI/isekai_theme.tres.

Encres lumineuses sur parchemin de nuit. Le fond des fenêtres et des cartes est dessiné par le shader
notebook.gdshader (WindowDressing, CardSheet) ; ici, seulement les textes, les boutons et les marges.
Usage : python Tools/generer_theme.py   (puis ouvrir ou importer le projet)
"""
import os

ROOT = os.path.join(os.path.dirname(__file__), "..", "Assets", "UI")

NIGHT = dict(
    text=(.863, .902, .949), muted=(.60, .67, .77), head=(.498, .816, 1), section=(1, .86, .60), title=(.93, .97, 1), glow=(.12, .45, .95, .60),
    btn=(.045, .085, .175, .62), btn_edge=(.247, .663, 1, .50), hover=(.08, .19, .36, .88), hover_edge=(.498, .816, 1, 1), hover_text=(.90, .97, 1),
    press=(.13, .37, .66, .92), press_edge=(.812, .937, 1, 1), press_text=(1, 1, 1), off=(.05, .08, .14, .35), off_edge=(.549, .608, .69, .25),
    panel=(.045, .075, .145, .80), edge=(.247, .663, 1, .38), row=(.09, .16, .30, .42), row_edge=(.247, .663, 1, .45), active=(.24, .19, .10, .62), active_edge=(1, .784, .341, .9),
    line=(.247, .663, 1, .60), tip=(.027, .05, .10, .96))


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
         font("font_main", "hand"), font("font_wide", "hand", 1, .25), font("font_window", "brush", 2), '[sub_resource type="FontVariation" id="font_title"]\nbase_font = ExtResource("exo")\nvariation_opentype = {\n2003265652: 800\n}\nspacing_glyph = 18\n']
    b, r = (26, 9, 26, 10), (4, 7, 3, 6)
    s += [flat("button_normal", p["btn"], p["btn_edge"], b, (1, 1, 2, 2), r), flat("button_hover", p["hover"], p["hover_edge"], b, (2, 2, 2, 3), r, ((.247, .663, 1, .40), 10)),
          flat("button_pressed", p["press"], p["press_edge"], b, (2, 2, 2, 2), r, ((.247, .663, 1, .50), 12)), flat("button_focus", p["btn"], p["hover_edge"], b, (2, 2, 2, 2), r, center=False),
          flat("button_disabled", p["off"], p["off_edge"], b, (1, 1, 1, 1), r), flat("panel_default", p["panel"], p["edge"], (16, 16, 16, 16)),
          # Le fond des fenêtres (le parchemin) est dessiné par WindowDressing : ici, seulement les marges.
          '[sub_resource type="StyleBoxEmpty" id="system_window"]\ncontent_margin_left = 40.0\ncontent_margin_top = 28.0\ncontent_margin_right = 40.0\ncontent_margin_bottom = 32.0\n',
          flat("row", p["row"], p["row_edge"], (18, 11, 16, 11), (0, 0, 0, 1), (2, 6, 2, 4)), flat("row_active", p["active"], p["active_edge"], (18, 11, 16, 11), (3, 0, 0, 1), (2, 6, 2, 4)),
          '[sub_resource type="StyleBoxEmpty" id="section"]\ncontent_margin_left = 24.0\n', f'[sub_resource type="StyleBoxLine" id="separator"]\ncolor = {color(p["line"])}\nthickness = 1\n',
          '[sub_resource type="StyleBoxEmpty" id="empty"]\n', flat("tooltip", p["tip"], p["edge"], (12, 8, 12, 8)),
          flat("scroll", p["edge"], p["edge"], (4, 4, 4, 4), (0, 0, 0, 0), (4, 4, 4, 4)), flat("scroll_hover", p["hover_edge"], p["edge"], (4, 4, 4, 4), (0, 0, 0, 0), (4, 4, 4, 4))]
    # Interrupteurs : plus bas que les boutons, pour que la page des options tienne dans l'écran.
    low = (26, 5, 26, 5)
    s += [flat("check_normal", p["btn"], p["btn_edge"], low, (1, 1, 2, 2), r), flat("check_hover", p["hover"], p["hover_edge"], low, (2, 2, 2, 3), r),
          flat("slider", p["row"], p["edge"], (4, 4, 4, 4), (1, 1, 1, 1), (4, 4, 4, 4)), flat("slider_fill", (.247, .663, 1, .9), (.498, .816, 1), (4, 4, 4, 4), (1, 1, 1, 1), (4, 4, 4, 4))]
    # Cartes : leur parchemin est dessiné par CardSheet. Cases d'objets : un creux dans la feuille.
    halo, five = (.247, .663, 1, .45), (5, 5, 5, 5)
    s += ['[sub_resource type="StyleBoxEmpty" id="card"]\ncontent_margin_left = 12.0\ncontent_margin_top = 10.0\ncontent_margin_right = 12.0\ncontent_margin_bottom = 10.0\n',
          flat("slot_normal", (.022, .040, .085, .85), (.247, .663, 1, .38), five, (1, 1, 1, 1), r), flat("slot_hover", (.06, .13, .26, .95), (.498, .816, 1), five, (2, 2, 2, 2), r, (halo, 9)),
          flat("slot_pressed", (.17, .14, .09, .95), (1, .784, .341), five, (2, 2, 2, 2), r, ((1, .7, .25, .35), 9)), flat("slot_disabled", (.022, .040, .085, .40), (.247, .663, 1, .15), five, (1, 1, 1, 1), r)]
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
    # Interrupteur éteint : son dessin d'origine est presque noir, on l'éclaircit pour le voir sur la nuit.
    put("CheckButton", colors__button_checked_color=(.498, .816, 1), colors__button_unchecked_color=(3, 3.6, 4.6), colors__font_pressed_color=p["text"], colors__font_hover_pressed_color=p["hover_text"], styles__hover_pressed="check_hover", styles__pressed="check_normal", styles__normal="check_normal", styles__hover="check_hover")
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
    label("TitleLabel", (.812, .937, 1), 96, "font_title", constants__shadow_outline_size=20, **halo)
    put("Panel", styles__panel="panel_default")
    put("PanelContainer", styles__panel="panel_default")
    for kind, box in (("Row", "row"), ("ActiveRow", "row_active"), ("SystemWindow", "system_window")):
        s.append(f'{kind}/base_type = &"PanelContainer"')
        put(kind, styles__panel=box)
    put("TooltipPanel", styles__panel="tooltip")
    put("TooltipLabel", colors__font_color=p["text"])
    for kind, face in (("CardButton", ("card",) * 4), ("StatusCardButton", ("card",) * 4), ("SlotButton", ("slot_disabled", "slot_hover", "slot_pressed", "slot_normal"))):
        s.append(f'{kind}/base_type = &"Button"')
        put(kind, colors__font_color=p["text"], colors__font_disabled_color=p["muted"], font_sizes__font_size=16, fonts__font="font_main",
            styles__disabled=face[0], styles__focus="empty", styles__hover=face[1], styles__hover_pressed=face[2], styles__normal=face[3], styles__pressed=face[2])
    return "\n".join(s) + "\n"


with open(os.path.join(ROOT, "isekai_theme.tres"), "w", encoding="utf-8", newline="\n") as f:
    f.write(theme(NIGHT))
