using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Common;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>
/// Création du personnage, devant le miroir de la chambre : le héros à gauche, peu de choix à droite, tous visibles
/// d'un coup. On peut commencer l'aventure sans rien toucher.
/// </summary>
public partial class HeroCreator : Control
{
    private const float LabelWidth = 170f;

    private readonly List<Action> _refresh = new();
    private IRandom _random = null!;
    private HeroLookOptions _options = null!;
    private HeroLook _look = null!;
    private HeroPreview _preview = null!;
    private Control _mirror = null!;
    private LineEdit _name = null!;
    private int _shownBody;
    private bool _leaving;

    [Export]
    public HeroResource Hero { get; set; } = null!;

    [Export]
    public HeroLooksResource Looks { get; set; } = null!;

    /// <summary>Dessin de la chambre, repris de la dernière case de l'introduction.</summary>
    [Export]
    public Texture2D? Room { get; set; }

    /// <summary>Les habits du premier jour : on choisit une silhouette, jamais en chemise.</summary>
    [Export]
    public Godot.Collections.Array<ItemResource> Clothes { get; set; } = new();

    public override void _Ready()
    {
        _random = new SeededRandom((int)(Time.GetTicksUsec() % int.MaxValue));
        _options = Looks.Options;
        _look = Looks.DevLook() ?? _options.Default;

        var room = new TextureRect { Texture = Room, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, Modulate = new Color(0.20f, 0.25f, 0.36f), MouseFilter = MouseFilterEnum.Ignore, AnchorLeft = -0.06f, AnchorTop = -0.06f, AnchorRight = 1.06f, AnchorBottom = 1.06f };
        AddChild(room);

        AddChild(_mirror = new MirrorFrame { AnchorLeft = 0.045f, AnchorRight = 0.44f, AnchorTop = 0.05f, AnchorBottom = 0.95f });
        BuildWindow();
        Show(_look);
        if (OS.GetCmdlineUserArgs().Contains("--face"))
        {
            _preview.FaceView = true;
        }

        Modulate = Colors.Black;
        CreateTween().TweenProperty(this, "modulate", Colors.White, 0.6);
        if (OS.GetCmdlineUserArgs().Contains(StoryPlayer.RushArgument))
        {
            GetTree().CreateTimer(0.5).Timeout += Start;
        }
    }

    // ───────────────────────────── Fenêtre ─────────────────────────────

    private void BuildWindow()
    {
        var center = new CenterContainer { AnchorLeft = 0.46f, AnchorRight = 0.985f, AnchorBottom = 1f };
        AddChild(center);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(760, 0) };
        center.AddChild(window);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 5);
        window.AddChild(box);
        var title = new Label { Text = "QUI ES-TU ?", ThemeTypeVariation = "WindowTitle", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(title);

        _name = new LineEdit { PlaceholderText = Hero.Name, MaxLength = HeroLook.MaxNameLength, CustomMinimumSize = new Vector2(0, 42), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _name.TextChanged += text => _look = _look with { Name = text };
        Row(box, "NOM", false).AddChild(_name);

        box.AddChild(new SectionTitle("SILHOUETTE"));
        AddTypes(Row(box, "CORPS", false));
        AddSlider(box, "TAILLE", 0f, l => l.Height, (l, v) => l with { Height = v });
        AddSlider(box, "CORPULENCE", -1f, l => l.Build, (l, v) => l with { Build = v });
        AddSlider(box, "MUSCLES", 0f, l => l.Muscle, (l, v) => l with { Muscle = v });

        box.AddChild(new SectionTitle("VISAGE"));
        int faces = Looks.FaceShapes.Length;
        AddStepper(Row(box, "TRAITS", true), l => $"{l.Face} / {faces}", (l, step) => l with { Face = Wrap(l.Face - 1 + step, faces) + 1 });
        AddSwatches(Row(box, "PEAU", true), Looks.Skins, l => l.Skin, (l, id) => l with { Skin = id });
        AddSwatches(Row(box, "YEUX", true), Looks.Eyes, l => l.Eyes, (l, id) => l with { Eyes = id });
        AddChoice(box, "CHEVEUX", Looks.Hairs, l => l.Hair, (l, id) => l with { Hair = id });
        AddSwatches(Row(box, "COULEUR", true), Looks.HairColors, l => l.HairColor, (l, id) => l with { HairColor = id });
        AddChoice(box, "PILOSITÉ", Looks.Beards, l => l.Beard, (l, id) => l with { Beard = id });
        AddChoice(box, "CICATRICE", Looks.Scars, l => l.Scar, (l, id) => l with { Scar = id });

        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2) });
        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 12);
        box.AddChild(bottom);
        MakeButton(bottom, "AU HASARD", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Select);
            _preview.FaceView = false;
            Show(_options.Random(_random, _look.Name));
        }).CustomMinimumSize = new Vector2(200, 50);
        Button start = MakeButton(bottom, "COMMENCER L'AVENTURE", Start);
        start.CustomMinimumSize = new Vector2(0, 50);
        start.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window, start));
    }

    /// <summary>Une ligne : son nom à gauche, ses choix à droite. face : s'en occuper rapproche la caméra du visage.</summary>
    private HBoxContainer Row(Container box, string label, bool face)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        row.AddChild(new Label { Text = label, ThemeTypeVariation = "MutedLabel", CustomMinimumSize = new Vector2(LabelWidth, 0) });
        row.SetMeta("face", face);
        box.AddChild(row);
        return row;
    }

    private void AddTypes(HBoxContainer row)
    {
        for (int i = 1; i <= Looks.Bodies.Count; i++)
        {
            int body = i;
            Button button = MakeButton(row, $"TYPE {body}", () => Change(row, _look with { Body = body }));
            button.ToggleMode = true;
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _refresh.Add(() => button.SetPressedNoSignal(_look.Body == body));
        }
    }

    private void AddSlider(Container box, string label, float min, Func<HeroLook, float> read, Func<HeroLook, float, HeroLook> write)
    {
        HBoxContainer row = Row(box, label, false);
        var slider = new HSlider { MinValue = min, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(0, 26), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        slider.ValueChanged += v =>
        {
            _preview.FaceView = false;
            _look = write(_look, (float)v);
            Dress();
        };
        slider.DragEnded += _ => Game.Instance.Audio.PlayUi(UiSound.Select);
        _refresh.Add(() => slider.SetValueNoSignal(read(_look)));
        row.AddChild(slider);
    }

    private void AddChoice(Container box, string label, IReadOnlyList<HeroOptionResource> options, Func<HeroLook, string> read, Func<HeroLook, string, HeroLook> write)
    {
        int Index(HeroLook look) => Math.Max(0, options.ToList().FindIndex(o => o.Id == read(look)));
        AddStepper(Row(box, label, true), l => options[Index(l)].Label, (l, step) => write(l, options[Wrap(Index(l) + step, options.Count)].Id));
    }

    /// <summary>Deux flèches autour du choix en cours.</summary>
    private void AddStepper(HBoxContainer row, Func<HeroLook, string> text, Func<HeroLook, int, HeroLook> step)
    {
        MakeButton(row, "‹", () => Change(row, step(_look, -1))).CustomMinimumSize = new Vector2(54, 38);
        var value = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(value);
        MakeButton(row, "›", () => Change(row, step(_look, 1))).CustomMinimumSize = new Vector2(54, 38);
        _refresh.Add(() => value.Text = text(_look));
    }

    private void AddSwatches(HBoxContainer row, IEnumerable<HeroOptionResource> options, Func<HeroLook, string> read, Func<HeroLook, string, HeroLook> write)
    {
        foreach (HeroOptionResource option in options)
        {
            var swatch = new Swatch(option.Color) { TooltipText = option.Label };
            swatch.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
            swatch.Pressed += () => Change(row, write(_look, option.Id));
            _refresh.Add(() => swatch.Chosen = read(_look) == option.Id);
            row.AddChild(swatch);
        }
    }

    private static Button MakeButton(Container parent, string text, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 40) }.WithGlyph();
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    private static int Wrap(int index, int count) => ((index % count) + count) % count;

    // ───────────────────────────── Apparence ─────────────────────────────

    private void Change(Control row, HeroLook look)
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        _preview.FaceView = row.GetMeta("face").AsBool();
        Show(look);
    }

    private void Show(HeroLook look)
    {
        _look = look;
        Dress();
        _refresh.ForEach(refresh => refresh());
    }

    /// <summary>Met le reflet à jour. Le modèle n'est recréé que si la silhouette change.</summary>
    private void Dress()
    {
        UnitVisualResource visual = Looks.Compose(Hero.Visual!, _look.Wearing(Clothes.Select(c => KeyValuePair.Create(Outfit.SlotsFor(c.Gear)[0], c.Id))));
        visual.Weapon = null;
        if (_shownBody != _look.Body)
        {
            bool close = _shownBody != 0 && _preview.FaceView;
            if (_shownBody != 0)
            {
                _preview.QueueFree();
            }

            _shownBody = _look.Body;
            _preview = new HeroPreview(visual) { FaceView = close, Turn = 0.15f, Sway = 0.45f };
            _mirror.AddChild(_preview);
            _preview.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 26);
        }
        else
        {
            _preview.Restyle(visual);
        }

        _preview.EyeHeight = 2.185f * visual.Scale;
    }

    private void Start()
    {
        if (_leaving)
        {
            return;
        }

        _leaving = true;
        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        Game.Instance.Saves.PendingLook = _options.Clean(_look);
        Tween tween = CreateTween();
        tween.TweenProperty(this, "modulate", Colors.Black, 0.45);
        tween.TweenCallback(Callable.From(() => Game.Instance.Flow.ChangeState(GameStateId.Exploration)));
    }

    /// <summary>Pastille de couleur ; celle du choix en cours est cerclée.</summary>
    private sealed partial class Swatch : Button
    {
        private readonly Color _color;
        private bool _chosen;

        public Swatch(Color color)
        {
            _color = color;
            CustomMinimumSize = new Vector2(44, 38);
            Flat = true;
        }

        public Swatch()
        {
        }

        public bool Chosen
        {
            get => _chosen;
            set
            {
                _chosen = value;
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            Vector2 middle = Size * 0.5f;
            Vector2[] Hexagon(float radius) => Enumerable.Range(0, 7).Select(i => middle + (Vector2.FromAngle((i + 0.5f) * Mathf.Tau / 6f) * radius)).ToArray();
            if (_chosen)
            {
                DrawColoredPolygon(Hexagon(19f)[..6], Inks.Halo);
                DrawColoredPolygon(Hexagon(16f)[..6], new Color(0.02f, 0.035f, 0.07f));
            }

            DrawColoredPolygon(Hexagon(14f)[..6], _color);
            DrawPolyline(Hexagon(14f), Inks.Outline, 1.5f, true);
        }
    }

    /// <summary>Le miroir : un panneau de nuit cerclé d'une lueur, où se tient le héros.</summary>
    private sealed partial class MirrorFrame : Control
    {
        public override void _Draw()
        {
            var glass = new Rect2(Vector2.Zero, Size);
            for (int i = 0; i < 9; i++)
            {
                DrawRect(glass.Grow(2f + (i * 2.5f)), Inks.Awakening with { A = 0.075f * (1f - (i / 9f)) }, filled: false, width: 3f);
            }

            var top = new Color(0.035f, 0.075f, 0.155f, 0.96f);
            var bottom = new Color(0.012f, 0.025f, 0.06f, 0.96f);
            Vector2[] corners = { glass.Position, new(glass.End.X, 0f), glass.End, new(0f, glass.End.Y) };
            DrawPolygon(corners, new[] { top, top, bottom, bottom });
            // Deux reflets obliques, comme sur du verre.
            foreach ((float at, float width) in new[] { (0.16f, 0.13f), (0.36f, 0.035f) })
            {
                float x = Size.X * at, w = Size.X * width, lean = Size.X * 0.28f;
                DrawPolygon(new Vector2[] { new(x + lean, 2f), new(x + lean + w, 2f), new(x + w - lean, Size.Y - 2f), new(Mathf.Max(2f, x - lean), Size.Y - 2f) },
                    new[] { Inks.Halo with { A = 0.07f }, Inks.Halo with { A = 0.07f }, Inks.Halo with { A = 0f }, Inks.Halo with { A = 0f } });
            }

            DrawRect(glass, Inks.Awakening with { A = 0.9f }, filled: false, width: 3f);
        }
    }
}
