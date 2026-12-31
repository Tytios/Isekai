using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>
/// L'arbre de compétences (touche T, demande de l'auteur du 26/12/2026) : quatre constellations autour du cristal du
/// héros. On lit à droite, on apprend en validant ; en lieu sûr, on peut tout oublier et recommencer.
/// </summary>
public partial class SkillMenu : MenuWindow
{
    private SkillTreeResource _data = null!;
    private SkillTree _tree = null!;
    private HeroProgress _progress = null!;
    private Func<bool> _safe = () => false;
    private SkillSky _sky = null!;
    private Label _points = null!;
    private Label _name = null!;
    private Label _branch = null!;
    private Label _text = null!;
    private Label _word = null!;
    private Label _state = null!;
    private TextureRect _icon = null!;
    private Button _forget = null!;
    private SkillNodeResource? _shown;
    private Control _columns = null!;
    private VBoxContainer _choice = null!;
    private HBoxContainer _trio = null!;
    private HBoxContainer _owned = null!;

    /// <summary>Une compétence vient d'être apprise, ou toutes oubliées.</summary>
    public event Action? Changed;

    public override void _Ready()
    {
        SetUp("banner_deck", "COMPÉTENCES", InputActions.Skills, new Vector2(1300, 0), 0.2f);
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 18);
        Box.AddChild(columns);
        _columns = columns;
        _choice = new VBoxContainer { CustomMinimumSize = new Vector2(1238, SkillSky.Room.Y), Alignment = BoxContainer.AlignmentMode.Center, Visible = false };
        _choice.AddThemeConstantOverride("separation", 26);
        Box.AddChild(_choice);
        _choice.AddChild(Line("UN POUVOIR, UN SEUL", "HeaderLabel", HorizontalAlignment.Center));
        _trio = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _trio.AddThemeConstantOverride("separation", 26);
        _choice.AddChild(_trio);
        _sky = new SkillSky { CustomMinimumSize = SkillSky.Room };
        _sky.Chosen += Learn;
        _sky.Looked += Look;
        columns.AddChild(_sky);

        var side = new VBoxContainer { CustomMinimumSize = new Vector2(320, 0) };
        side.AddThemeConstantOverride("separation", 10);
        columns.AddChild(side);
        _points = Line(string.Empty, "HeaderLabel", HorizontalAlignment.Center);
        side.AddChild(_points);
        side.AddChild(new HSeparator());
        _icon = new TextureRect { CustomMinimumSize = new Vector2(96, 96), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        side.AddChild(_icon);
        _name = Line(string.Empty, "HeaderLabel", HorizontalAlignment.Center);
        _name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        side.AddChild(_name);
        _branch = Line(string.Empty, "MutedLabel", HorizontalAlignment.Center);
        side.AddChild(_branch);
        _text = Line(string.Empty, "NoticeLabel", HorizontalAlignment.Center);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.CustomMinimumSize = new Vector2(320, 104);
        _text.VerticalAlignment = VerticalAlignment.Center;
        side.AddChild(_text);
        _word = Line(string.Empty, "MutedLabel", HorizontalAlignment.Center);
        _word.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _word.CustomMinimumSize = new Vector2(320, 0);
        side.AddChild(_word);
        side.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        _owned = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        side.AddChild(_owned);
        _state = Line(string.Empty, "NoticeLabel", HorizontalAlignment.Center);
        _state.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        side.AddChild(_state);
        _forget = new Button { Text = "TOUT OUBLIER" }.WithGlyph();
        _forget.Pressed += Forget;
        side.AddChild(_forget);
    }

    /// <param name="data">L'arbre.</param>
    /// <param name="tree">Ses règles.</param>
    /// <param name="progress">Progression du héros.</param>
    /// <param name="safe">Le héros est-il en lieu sûr ? (il faut du calme pour tout reprendre)</param>
    public void Open(SkillTreeResource data, SkillTree tree, HeroProgress progress, Func<bool> safe)
    {
        (_data, _tree, _progress, _safe) = (data, tree, progress, safe);
        _sky.Fill(data);
        Refresh();
        Look(_shown ?? data.Nodes.FirstOrDefault(n => StateOf(n) == SkillState.Open) ?? data.Nodes[0]);
        Show();
        if (!ShowChoice())
        {
            _sky.Focus(_shown!.Id);
        }
    }

    /// <summary>Un pouvoir est à prendre (§6.2 bis) : trois grandes cartes, à la place de l'arbre.</summary>
    private bool ShowChoice()
    {
        IReadOnlyList<HeroPower> offered = _progress.OfferedPowers;
        _choice.Visible = offered.Count > 0;
        _columns.Visible = offered.Count == 0;
        foreach (Node old in _trio.GetChildren())
        {
            old.Free();
        }

        foreach (PowerResource power in offered.Select(p => _data.Powers.First(d => d.Power == p)))
        {
            var card = new Button { CustomMinimumSize = new Vector2(330, 380) };
            card.Pressed += () => Take(power);
            var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            box.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 22);
            box.AddThemeConstantOverride("separation", 16);
            box.AddChild(new TextureRect { Texture = power.Icon, SelfModulate = power.Ink, CustomMinimumSize = new Vector2(120, 120), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore });
            foreach ((string text, string style) in new[] { (power.Name.ToUpperInvariant(), "HeaderLabel"), (power.Text, "NoticeLabel"), ($"« {power.Word} »", "MutedLabel") })
            {
                Label line = Line(text, style, HorizontalAlignment.Center);
                line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                line.CustomMinimumSize = new Vector2(280, 0);
                line.MouseFilter = Control.MouseFilterEnum.Ignore;
                box.AddChild(line);
            }

            card.AddChild(box);
            _trio.AddChild(card);
        }

        if (offered.Count > 0)
        {
            _trio.GetChild<Button>(1).GrabFocus();
        }

        return offered.Count > 0;
    }

    private void Take(PowerResource power)
    {
        if (!_progress.TakePower(power.Power))
        {
            return;
        }

        Log.Info("Skills", $"Pouvoir choisi : {power.Power}.");
        Game.Instance.Audio.Play(Sfx.LevelUp);
        Refresh();
        Changed?.Invoke();
        // Plus tard : cette carte vient d'être pressée, elle ne peut pas disparaître pendant son propre signal.
        Callable.From(() =>
        {
            if (!ShowChoice())
            {
                _sky.Focus(_shown!.Id);
            }
        }).CallDeferred();
    }

    private SkillState StateOf(SkillNodeResource node) => _tree.StateOf(node.Id, _progress.Level, _progress.Skills);

    private void Refresh()
    {
        int left = _tree.Left(_progress.Level, _progress.Skills);
        _points.Text = left switch { 0 => "AUCUN POINT", 1 => "1 POINT À PLACER", _ => $"{left} POINTS À PLACER" };
        _points.Tint(left > 0 ? Inks.Gold : Inks.Faded);
        _forget.Visible = _progress.Skills.Count > 0 || _progress.Powers != HeroPower.None;
        foreach (Node old in _owned.GetChildren())
        {
            old.QueueFree();
        }

        foreach (PowerResource power in _data.Powers.Where(p => _progress.Powers.HasFlag(p.Power)))
        {
            _owned.AddChild(new TextureRect { Texture = power.Icon, SelfModulate = power.Ink, CustomMinimumSize = new Vector2(44, 44), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TooltipText = $"{power.Name}\n{power.Text}" });
        }

        _forget.Disabled = !_safe();
        _forget.TooltipText = _forget.Disabled ? "Il faut du calme : au village ou près d'un feu de camp." : "Tous les points te reviennent, et les pouvoirs sont à rechoisir.";
        _sky.Refresh(StateOf, _progress.Level);
    }

    private void Look(SkillNodeResource node)
    {
        _shown = node;
        SkillBranchResource branch = _data.Branches[node.Branch];
        SkillState state = StateOf(node);
        _icon.Texture = node.Icon;
        _icon.SelfModulate = state == SkillState.Locked ? branch.Ink with { A = 0.45f } : branch.Ink;
        _name.Text = node.Name.ToUpperInvariant();
        _branch.Text = $"{branch.Name}  ·  {(node.Cost == 1 ? "1 point" : $"{node.Cost} points")}";
        _text.Text = node.Text;
        _word.Text = $"« {node.Word} »";
        (string text, Color ink) = state switch
        {
            SkillState.Learned => ("Apprise", Inks.Good),
            SkillState.Open => ($"{(InputActions.OnPad ? InputActions.KeyOf(InputActions.Interact) : "CLIC OU ENTRÉE")} : APPRENDRE", Inks.Gold),
            SkillState.TooDear => ("Il te manque des points : ils viennent avec les niveaux.", Inks.Faded),
            _ => ("Apprends d'abord " + string.Join(" ou ", node.Requires.Select(id => _data.Nodes.First(n => n.Id == id).Name)) + ".", Inks.Faded),
        };
        _state.Text = text;
        _state.Tint(ink);
    }

    private void Learn(SkillNodeResource node)
    {
        Look(node);
        if (StateOf(node) != SkillState.Open)
        {
            if (StateOf(node) != SkillState.Learned)
            {
                Game.Instance.Audio.PlayUi(UiSound.Error);
            }

            return;
        }

        _progress.LearnSkill(node.Id);
        Log.Info("Skills", $"Compétence apprise : {node.Id}.");
        Game.Instance.Audio.Play(Sfx.CastArcane, -6f, 1.25f);
        _sky.Burst(node.Id);
        Refresh();
        Look(node);
        Changed?.Invoke();
    }

    private void Forget()
    {
        _progress.ForgetSkills();
        Game.Instance.Audio.Play(Sfx.Glass, -8f, 0.7f);
        Refresh();
        Look(_shown!);
        Changed?.Invoke();
        if (!ShowChoice())
        {
            _sky.Focus(_shown!.Id);
        }
    }
}

/// <summary>Le ciel de l'arbre : étoiles, liens, cristal du héros ; chaque compétence y est un bouton hexagonal.</summary>
public partial class SkillSky : Control
{
    /// <summary>Place que prend l'arbre.</summary>
    public static readonly Vector2 Room = new(900, 580);

    private readonly Dictionary<string, SkillHex> _hexes = new();
    private SkillTreeResource? _data;
    private int _level = 1;
    private float _time;
    private float _drawAt;
    private readonly Dictionary<string, float> _bursts = new();

    public event Action<SkillNodeResource>? Chosen;

    public event Action<SkillNodeResource>? Looked;

    private Vector2 Heart => Size / 2f;

    public void Fill(SkillTreeResource data)
    {
        if (_data == data)
        {
            return;
        }

        _data = data;
        var grid = new Control { ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore };
        grid.SetAnchorsPreset(LayoutPreset.FullRect);
        grid.Draw += () => DrawGrid(grid);
        AddChild(grid);
        foreach (SkillNodeResource node in data.Nodes)
        {
            var hex = new SkillHex(node, data.Branches[node.Branch].Ink);
            hex.Pressed += () => Chosen?.Invoke(node);
            hex.FocusEntered += () => Looked?.Invoke(node);
            hex.MouseEntered += () => Looked?.Invoke(node);
            _hexes[node.Id] = hex;
            AddChild(hex);
        }

        Place();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
        {
            Place();
        }
    }

    private void Place()
    {
        foreach (SkillHex hex in _hexes.Values)
        {
            hex.Position = Heart + hex.Node.Spot - (hex.Size / 2f);
        }
    }

    public void Focus(string id) => _hexes[id].GrabFocus();

    public void Refresh(Func<SkillNodeResource, SkillState> stateOf, int level)
    {
        _level = level;
        foreach (SkillHex hex in _hexes.Values)
        {
            hex.State = stateOf(hex.Node);
            hex.QueueRedraw();
        }
    }

    /// <summary>Un éclat sur la compétence qu'on vient d'apprendre.</summary>
    public void Burst(string id) => _bursts[id] = 0f;

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            return;
        }

        _time += (float)delta;
        foreach (string id in _bursts.Keys.ToList())
        {
            _bursts[id] += (float)delta;
            if (_bursts[id] > 1f)
            {
                _bursts.Remove(id);
            }
        }

        // Trente fois par seconde suffisent à un scintillement, et seules les compétences à prendre palpitent.
        if (_time < _drawAt && _bursts.Count == 0)
        {
            return;
        }

        _drawAt = _time + (1f / 30f);
        foreach (SkillHex hex in _hexes.Values)
        {
            if (hex.State == SkillState.Open)
            {
                hex.Beat = _time;
                hex.QueueRedraw();
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_data is null)
        {
            return;
        }

        DrawNight();
        foreach (SkillHex hex in _hexes.Values)
        {
            Vector2 to = Heart + hex.Node.Spot;
            foreach (string from in hex.Node.Requires)
            {
                SkillHex start = _hexes[from];
                DrawLink(Heart + start.Node.Spot, to, start, hex);
            }

            if (hex.Node.Requires.Length == 0)
            {
                DrawLink(Heart, to, null, hex);
            }
        }

        DrawHeart();
        for (int b = 0; b < _data.Branches.Count; b++)
        {
            DrawTitle(_data.Branches[b]);
        }

        foreach ((string id, float age) in _bursts)
        {
            Vector2 at = Heart + _hexes[id].Node.Spot;
            Color ink = _hexes[id].Ink;
            float fade = 1f - age;
            DrawArc(at, 40f + (90f * age), 0f, Mathf.Tau, 48, ink with { A = 0.8f * fade }, 4f * fade, true);
            for (int i = 0; i < 14; i++)
            {
                Vector2 way = Vector2.Right.Rotated((Mathf.Tau * i / 14f) + (i % 3 * 0.12f));
                DrawLine(at + (way * (44f + (70f * age))), at + (way * (52f + (100f * age))), ink.Lightened(0.4f) with { A = fade }, 2f, true);
            }
        }
    }

    /// <summary>Un ciel de nuit : une lueur par branche, des hexagones en filigrane, des étoiles qui scintillent.</summary>
    private void DrawNight()
    {
        foreach (SkillBranchResource branch in _data!.Branches)
        {
            Vector2 at = Heart + (branch.Way * new Vector2(250f, 150f));
            float learned = _hexes.Values.Count(h => _data.Branches[h.Node.Branch] == branch && h.State == SkillState.Learned) / 6f;
            for (int i = 6; i > 0; i--)
            {
                DrawCircle(at, i * 30f, branch.Ink with { A = 0.006f + (0.016f * learned) });
            }
        }

        for (int i = 0; i < 130; i++)
        {
            // Toujours les mêmes étoiles : une suite sans hasard qui remplit bien le cadre.
            var at = new Vector2(Mathf.PosMod(i * 0.754878f, 1f) * Size.X, Mathf.PosMod(i * 0.569840f, 1f) * Size.Y);
            float light = 0.18f + (0.22f * Mathf.Sin((_time * (0.5f + (i % 7 * 0.13f))) + i)) + (i % 9 == 0 ? 0.3f : 0f);
            DrawCircle(at, i % 9 == 0 ? 1.8f : 1.1f, Inks.Halo with { A = Mathf.Max(0.05f, light) });
        }
    }

    /// <summary>Les hexagones en filigrane ne bougent jamais : dessinés une fois, derrière le reste.</summary>
    private static void DrawGrid(Control grid)
    {
        Vector2 heart = grid.Size / 2f;
        const float cell = 38f;
        for (int row = -9; row <= 9; row++)
        {
            for (int column = -8; column <= 8; column++)
            {
                Vector2 at = heart + new Vector2(((column * 1.732f) + (row % 2 == 0 ? 0f : 0.866f)) * cell, row * 1.5f * cell);
                float far = Mathf.Clamp(1f - (at.DistanceTo(heart) / 460f), 0f, 1f);
                if (far > 0f && Mathf.Abs(at.X - heart.X) < heart.X - 30f && Mathf.Abs(at.Y - heart.Y) < heart.Y - 30f)
                {
                    grid.DrawPolyline(SkillHex.Corners(at, cell).Append(at + new Vector2(0f, -cell)).ToArray(), Inks.Awakening with { A = 0.055f * far }, 1f, true);
                }
            }
        }
    }

    private void DrawLink(Vector2 from, Vector2 to, SkillHex? start, SkillHex end)
    {
        Vector2 way = (to - from).Normalized();
        from += way * (start?.Reach ?? 40f);
        to -= way * end.Reach;
        bool lit = start is null || start.State == SkillState.Learned;
        if (lit && end.State == SkillState.Learned)
        {
            DrawLine(from, to, end.Ink with { A = 0.18f }, 9f, true);
            DrawLine(from, to, end.Ink.Lightened(0.25f) with { A = 0.95f }, 3f, true);
            // Une étincelle remonte du cœur vers le sommet.
            float along = Mathf.PosMod((_time * 0.45f) + (end.Node.Spot.Length() * 0.004f), 1f);
            DrawCircle(from.Lerp(to, along), 3.2f, Colors.White with { A = 0.85f * Mathf.Sin(along * Mathf.Pi) });
            return;
        }

        Color ink = lit ? end.Ink with { A = 0.55f } : Inks.Faded with { A = 0.22f };
        if (lit)
        {
            DrawLine(from, to, ink, 2f, true);
        }
        else
        {
            DrawDashedLine(from, to, ink, 1.5f, 6f, true, true);
        }
    }

    /// <summary>Le cristal du héros, d'où tout part ; son niveau est écrit dessus.</summary>
    private void DrawHeart()
    {
        float beat = 1f + (0.04f * Mathf.Sin(_time * 2f));
        for (int i = 4; i > 0; i--)
        {
            DrawCircle(Heart, (20f + (i * 11f)) * beat, Inks.Awakening with { A = 0.05f });
        }

        Vector2[] ring = SkillHex.Corners(Heart, 36f);
        for (int i = 0; i < 6; i++)
        {
            float shade = i is 0 or 5 ? 0.42f : i is 1 or 4 ? 0.26f : 0.14f;
            DrawColoredPolygon(new[] { Heart, ring[i], ring[(i + 1) % 6] }, new Color(0.03f, 0.06f, 0.13f).Lerp(Inks.Awakening, shade));
        }

        DrawPolyline(ring.Append(ring[0]).ToArray(), Inks.Halo, 2.5f, true);
        Write(_level.ToString(System.Globalization.CultureInfo.InvariantCulture), Heart + new Vector2(0f, 9f), 28, Colors.White);
    }

    private void DrawTitle(SkillBranchResource branch)
    {
        Vector2 at = Heart + new Vector2(branch.Way.X * 208f, branch.Way.Y < 0f ? -262f : 250f);
        Write(branch.Name.ToUpperInvariant(), at, 25, branch.Ink);
        Write(branch.Motto, at + new Vector2(0f, 21f), 15, Inks.Faded);
    }

    private void Write(string text, Vector2 at, int size, Color ink)
    {
        text = GameTranslation.Say(text);
        Font font = GetThemeDefaultFont();
        Vector2 room = font.GetStringSize(text, fontSize: size);
        DrawStringOutline(font, at - new Vector2(room.X / 2f, 0f), text, fontSize: size, size: 6, modulate: Inks.Outline);
        DrawString(font, at - new Vector2(room.X / 2f, 0f), text, fontSize: size, modulate: ink);
    }
}

/// <summary>Une compétence : un hexagone taillé en facettes, éteint, prêt ou allumé.</summary>
public partial class SkillHex : Button
{
    public SkillHex(SkillNodeResource node, Color ink)
    {
        Node = node;
        Ink = ink;
        Flat = true;
        Reach = node.IsCrown ? 43f : 32f;
        Size = CustomMinimumSize = Vector2.One * Reach * 2f;
        // Le bouton n'a pas d'aspect à lui : tout est dessiné ici, le contour du choix aussi.
        foreach (string style in new[] { "normal", "hover", "pressed", "focus", "disabled" })
        {
            AddThemeStyleboxOverride(style, new StyleBoxEmpty());
        }
    }

    public SkillNodeResource Node { get; }

    public Color Ink { get; }

    /// <summary>Du centre à la pointe.</summary>
    public float Reach { get; }

    public SkillState State { get; set; }

    public float Beat { get; set; }

    /// <summary>Six coins, la pointe en haut.</summary>
    public static Vector2[] Corners(Vector2 at, float reach) => Enumerable.Range(0, 6).Select(i => at + (Vector2.Up.Rotated(Mathf.Tau * i / 6f) * reach)).ToArray();

    public override bool _HasPoint(Vector2 point) => point.DistanceTo(Size / 2f) < Reach * 0.95f;

    public override void _Draw()
    {
        Vector2 at = Size / 2f;
        bool chosen = HasFocus() || IsHovered();
        float reach = Reach * (chosen ? 1f : 0.92f);
        Vector2[] ring = Corners(at, reach);
        float pulse = 0.5f + (0.5f * Mathf.Sin(Beat * 3f));
        if (State is SkillState.Learned or SkillState.Open)
        {
            for (int i = 3; i > 0; i--)
            {
                DrawColoredPolygon(Corners(at, reach + (i * 4f)), Ink with { A = State == SkillState.Learned ? 0.10f : 0.03f + (0.05f * pulse) });
            }
        }

        var night = new Color(0.022f, 0.036f, 0.075f);
        float strength = State switch { SkillState.Learned => 0.62f, SkillState.Open => 0.20f, SkillState.TooDear => 0.10f, _ => 0.03f };
        for (int i = 0; i < 6; i++)
        {
            // La lumière vient d'en haut : trois tons de facette, comme sur les modèles du jeu.
            float facet = i is 0 or 5 ? 1.15f : i is 1 or 4 ? 0.85f : 0.55f;
            DrawColoredPolygon(new[] { at, ring[i], ring[(i + 1) % 6] }, night.Lerp(Ink, strength * facet));
        }

        Color edge = State switch
        {
            SkillState.Learned => Ink.Lightened(0.35f),
            SkillState.Open => Ink with { A = 0.65f + (0.35f * pulse) },
            SkillState.TooDear => Ink with { A = 0.45f },
            _ => Inks.Faded with { A = 0.35f },
        };
        Vector2[] loop = ring.Append(ring[0]).ToArray();
        DrawPolyline(loop, edge, Node.IsCrown ? 3.5f : 2.5f, true);
        if (Node.IsCrown)
        {
            Vector2[] inner = Corners(at, reach - 6f);
            DrawPolyline(inner.Append(inner[0]).ToArray(), edge with { A = edge.A * 0.5f }, 1.2f, true);
        }

        if (chosen)
        {
            Vector2[] outer = Corners(at, reach + 5f);
            DrawPolyline(outer.Append(outer[0]).ToArray(), Colors.White with { A = 0.9f }, 2f, true);
        }

        if (Node.Icon is { } icon)
        {
            float side = reach * 1.12f;
            Color tint = State switch { SkillState.Learned => Colors.White, SkillState.Open => Ink.Lightened(0.45f), SkillState.TooDear => Ink with { A = 0.7f }, _ => Inks.Faded with { A = 0.45f } };
            DrawTextureRect(icon, new Rect2(at - (Vector2.One * side / 2f), Vector2.One * side), false, tint);
        }

        // Le prix, en points sous la pointe : rien à lire, on compte d'un coup d'œil.
        for (int i = 0; i < Node.Cost && State != SkillState.Learned; i++)
        {
            Vector2 dot = at + new Vector2((i - ((Node.Cost - 1) / 2f)) * 9f, reach - 9f);
            DrawCircle(dot, 2.8f, State == SkillState.Open ? Inks.Gold : Inks.Faded with { A = 0.7f });
        }
    }
}
