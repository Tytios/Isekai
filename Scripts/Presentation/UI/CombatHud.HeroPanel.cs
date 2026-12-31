using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le cadre du héros, en haut à gauche (demande de l'auteur du 26/12/2026) : replié, il ne montre que des jauges
/// graduées, sans un mot ;
/// sa flèche, ou une touche, ouvre le détail. Le choix est retenu d'une partie à l'autre.
/// </summary>
public partial class CombatHud
{
    private const float OpenWidth = 270f;
    private const float FoldedWidth = 150f;

    private PanelContainer _heroPanel = null!;
    private VBoxContainer _heroBox = null!;
    private Button _heroArrow = null!;
    private bool _heroOpen;
    private bool _heroFighting;
    private bool _hasPoints;
    private int _skillPoints;
    private int _maxMana;

    /// <summary>Bord droit du cadre du héros, en pixels d'interface.</summary>
    public float HeroPanelEnd => _heroPanel.Position.X + _heroPanel.Size.X;

    /// <summary>Bas du cadre du héros, en pixels d'interface.</summary>
    public float HeroPanelBottom => _heroPanel.Position.Y + _heroPanel.Size.Y;

    /// <summary>Le bruit que fait le héros, sous son cadre.</summary>
    public NoiseSign Noise { get; } = new();

    /// <summary>Des points de compétence attendent : un petit hexagone d'or sous la flèche, sans un mot.</summary>
    public void ShowSkillPoints(int points)
    {
        _heroArrow.TooltipText = points > 0 ? $"{points} point(s) de compétence à placer ({K(InputActions.Skills)})" : _heroOpen ? "Replier" : "Voir le détail";
        if (_skillPoints != points)
        {
            _skillPoints = points;
            _heroArrow.QueueRedraw();
        }
    }

    /// <summary>Le détail est-il montré ?</summary>
    public bool IsHeroPanelOpen => _heroOpen;

    /// <summary>Ouvre ou replie le détail, et s'en souvient.</summary>
    public void ToggleHeroPanel()
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        Game.Instance.Settings.SetHeroPanelOpen(!_heroOpen);
        FoldHero(!_heroOpen);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_heroPanel.IsVisibleInTree() && inputEvent.IsActionPressed(InputActions.HeroPanel))
        {
            ToggleHeroPanel();
            GetViewport().SetInputAsHandled();
        }
    }

    private void FoldHero(bool open)
    {
        _heroOpen = open;
        _heroPortrait.CustomMinimumSize = Vector2.One * (open ? 76f : 48f);
        _heroBox.CustomMinimumSize = new Vector2(open ? OpenWidth : FoldedWidth, 0f);
        _heroArrow.TooltipText = open ? "Replier" : "Voir le détail";
        _heroArrow.QueueRedraw();
        RefreshHeroLines();
    }

    /// <summary>Replié : des jauges seulement, même en combat. Ouvert : les mêmes, avec leurs chiffres et tout le détail.</summary>
    private void RefreshHeroLines()
    {
        _heroName.Visible = _heroOpen;
        _hpLabel.Visible = _heroOpen;
        _staminaLabel.Visible = _heroOpen;
        _staminaLabel.Text = _staminaText;
        _dpBar.Visible = _heroFighting && _hasPoints;
        _dpLabel.Visible = _heroOpen && _dpBar.Visible;
        _heroExtra.Text = _heroDetail;
        _heroExtra.Visible = _heroOpen && _heroDetail.Length > 0;
    }

    private Control BuildHeroPanel()
    {
        PanelContainer panel = _heroPanel = new PanelContainer { ThemeTypeVariation = "SystemWindow", Position = new Vector2(24, 20) };
        // Un panneau grandit avec son contenu, mais ne rétrécit pas tout seul.
        panel.MinimumSizeChanged += () => panel.CallDeferred(Control.MethodName.ResetSize);
        // Portrait à gauche (masqué tant qu'aucun n'est fourni), jauges au milieu, flèche à droite.
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        panel.AddChild(row);
        _heroPortrait = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        row.AddChild(_heroPortrait);

        VBoxContainer box = _heroBox = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        row.AddChild(box);

        _heroName = new Label { ThemeTypeVariation = "HeaderLabel" };
        _hpBar = new Gauge("Vie", HpColor, 11f);
        _staminaBar = new Gauge("Endurance", StaminaColor, 8f);
        _dpBar = new Gauge("Points de décision", DpColor, 8f);
        _manaBar = new Gauge("Mana", Inks.Amethyst, 8f) { Visible = false };
        _hpLabel = new Label { ThemeTypeVariation = "NoticeLabel" };
        _dpLabel = new Label { ThemeTypeVariation = "NoticeLabel" }.Tint(DpColor);
        _heroExtra = new Label { ThemeTypeVariation = "MutedLabel" };
        _staminaLabel = new Label { ThemeTypeVariation = "MutedLabel" };
        _breathBar = new ProgressBar { ShowPercentage = false, MaxValue = 1.0, Step = 0.001, CustomMinimumSize = new Vector2(0, 5) };
        _breathBar.AddThemeStyleboxOverride("background", Flat(Inks.Hollow));
        _breathBar.AddThemeStyleboxOverride("fill", Flat(Inks.Halo));

        box.AddChild(_heroName);
        box.AddChild(_hpBar);
        box.AddChild(_hpLabel);
        box.AddChild(_staminaBar);
        box.AddChild(_staminaLabel);
        box.AddChild(_dpBar);
        box.AddChild(_dpLabel);
        box.AddChild(_manaBar);
        box.AddChild(_breathBar);
        box.AddChild(_heroExtra);
        box.AddChild(BuildBurden());

        _heroArrow = new Button { Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30, 30), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        _heroArrow.Pressed += ToggleHeroPanel;
        _heroArrow.MouseEntered += _heroArrow.QueueRedraw;
        _heroArrow.MouseExited += _heroArrow.QueueRedraw;
        _heroArrow.Draw += DrawHeroArrow;
        row.AddChild(_heroArrow);

        WindowDressing.Dress(panel, WindowDressing.Look.Panel);
        FoldHero(Game.Instance.Settings.HeroPanelOpen);
        return panel;
    }

    /// <summary>
    /// Sac trop lourd : une plaque rouge, un poids, et le compte. Elle se voit même quand le cadre est replié, et
    /// n'existe pas tant qu'on porte sans peiner (retour de l'auteur, 29/12/2026).
    /// </summary>
    private PanelContainer BuildBurden()
    {
        var back = new StyleBoxFlat { BgColor = new Color(0.36f, 0.06f, 0.06f, 0.92f), BorderColor = Inks.Ember, ContentMarginLeft = 8f, ContentMarginRight = 10f, ContentMarginTop = 3f, ContentMarginBottom = 3f };
        back.SetBorderWidthAll(2);
        back.SetCornerRadiusAll(5);
        _burden = new PanelContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        _burden.AddThemeStyleboxOverride("panel", back);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 7);
        Control weight = _burdenSign = new Control { CustomMinimumSize = new Vector2(34f, 32f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        weight.Draw += () =>
        {
            // Un poids de balance qui se remplit : vide quand on commence à peiner, plein quand on ne peut plus avancer.
            Color ink = _load >= Isekai.Simulation.Progression.Burden.Crushed ? new Color(1f, 0.36f, 0.32f) : Isekai.Simulation.Progression.Burden.CanSprint(_load) ? Inks.Gold : Inks.Ember;
            float full = Mathf.Clamp((float)((_load - 1) / (Isekai.Simulation.Progression.Burden.Crushed - 1)), 0.08f, 1f);
            Vector2[] mass = { new(9f, 11f), new(25f, 11f), new(31f, 30f), new(3f, 30f) };
            float top = Mathf.Lerp(30f, 11f, full), inset = Mathf.Lerp(0f, 6f, full);
            weight.DrawColoredPolygon(mass, ink with { A = 0.22f });
            weight.DrawColoredPolygon(new Vector2[] { new(3f + inset, top), new(31f - inset, top), new(31f, 30f), new(3f, 30f) }, ink);
            weight.DrawPolyline(new[] { mass[0], mass[1], mass[2], mass[3], mass[0] }, ink, 2f, true);
            weight.DrawArc(new Vector2(17f, 6f), 4.5f, 0f, Mathf.Tau, 20, ink, 2.5f, true);
            if (!Isekai.Simulation.Progression.Burden.CanSprint(_load))
            {
                // Une barre en travers : plus de course ; une seconde : plus un pas.
                weight.DrawLine(new Vector2(4f, 4f), new Vector2(30f, 30f), Inks.Text, 3f, true);
            }

            if (_load >= Isekai.Simulation.Progression.Burden.Crushed)
            {
                weight.DrawLine(new Vector2(30f, 4f), new Vector2(4f, 30f), Inks.Text, 3f, true);
            }
        };
        _burdenText = new Label { ThemeTypeVariation = "NoticeLabel" }.Tint(Inks.Text);
        row.AddChild(weight);
        row.AddChild(_burdenText);
        _burden.AddChild(row);
        return _burden;
    }

    private PanelContainer _burden = null!;
    private Label _burdenText = null!;
    private Control _burdenSign = null!;
    private double _load;

    public bool ShowsBurden => _burden.Visible;

    /// <param name="kilos">Ce que pèse le sac.</param>
    /// <param name="capacity">Ce qu'on porte sans peiner.</param>
    public void UpdateBurden(double kilos, double capacity)
    {
        double load = kilos / capacity;
        _burden.Visible = load > 1;
        if (load > 1)
        {
            // Replié, le signe suffit ; déplié, on veut le compte.
            _burdenText.Visible = _heroOpen;
            string text = $"{kilos:0} / {capacity:0} KG";
            if (Mathf.Abs(_load - load) > 0.005)
            {
                _load = load;
                _burdenSign.QueueRedraw();
            }

            if (_burdenText.Text != text)
            {
                _burdenText.Text = text;
                _burden.SelfModulate = load >= Isekai.Simulation.Progression.Burden.Crushed ? new Color(1.5f, 1.2f, 1.2f) : Colors.White;
            }
        }
    }

    /// <summary>Vers le bas pour déplier, vers le haut pour replier.</summary>
    private void DrawHeroArrow()
    {
        Vector2 middle = _heroArrow.Size / 2f;
        float way = _heroOpen ? -1f : 1f;
        Color color = _heroArrow.IsHovered() ? Inks.Gold : Inks.Halo;
        _heroArrow.DrawPolyline(new[] { middle + new Vector2(-8f, -4f * way), middle + new Vector2(0f, 4f * way), middle + new Vector2(8f, -4f * way) }, color, 3f, true);
        if (_skillPoints > 0)
        {
            Vector2 at = middle + new Vector2(0f, 24f);
            _heroArrow.DrawColoredPolygon(SkillHex.Corners(at, 9f), Inks.Gold with { A = 0.22f });
            _heroArrow.DrawColoredPolygon(SkillHex.Corners(at, 5.5f), Inks.Gold);
        }
    }
}
