using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;

namespace Isekai.Presentation.UI;

/// <summary>
/// Écran de chargement (demande de l'auteur du 24/12/2026) : il répond dès le clic, un sceau de lumière se
/// trace et une fine barre de lumière se remplit pendant que le monde se prépare.
/// </summary>
/// <remarks>
/// Il vit sous <see cref="Game"/> : il doit survivre au changement de scène. Son horloge est à lui, parce que
/// le chargement fait des images longues : un temps réel y ferait des bonds.
/// </remarks>
public partial class LoadingScreen : CanvasLayer
{
    /// <summary>Part de la barre pour les fichiers ; le reste, pour la mise en place du monde.</summary>
    public const float FilesShare = 0.45f;

    private const string Title = "LE MONDE S'ÉVEILLE";

    /// <summary>Temps laissé à chaque jour raconté : pour le voir arriver, puis pour le lire.</summary>
    private const float DaySeconds = 0.5f;
    private const float ReadSeconds = 1.7f;

    /// <summary>Hauteur du conseil, et des trois lignes qui le remplacent au retour.</summary>
    private const float TipHeight = 0.945f;
    private const float AbsenceHeight = 0.932f;

    private const float FadeIn = 0.16f;
    private const float FadeOut = 0.5f;
    private const float BarWidth = 720f;
    private const float BarHeight = 58f;

    private Control _root = null!;
    private ShaderMaterial _seal = null!;
    private ShaderMaterial _bar = null!;
    private Label _step = null!;
    private Label _tip = null!;
    private Label _percent = null!;
    private Tween? _fade;
    private float _target;
    private float _shown;
    private float _clock;
    private bool _finishing;
    private Label _title = null!;

    /// <summary>Temps (s) qu'il faut encore pour lire ce qui s'est passé pendant l'absence ; une touche l'annule.</summary>
    private float _reading;
    private bool _daysPass;
    private bool _skipped;

    /// <summary>Couvre l'écran.</summary>
    public bool IsOpen => Visible && !_finishing;

    public override void _Ready()
    {
        Layer = 90;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var night = new ColorRect { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/UI/menu_background.gdshader") } };
        night.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(night);

        _seal = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/loading_seal.gdshader") };
        var seal = new ColorRect { Material = _seal, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(seal, 0.40f, 500f, 500f);

        _root.AddChild(_title = Text(Title, "TitleLabel", 0.735f, 46, null));
        _bar = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/loading_bar.gdshader") };
        _bar.SetShaderParameter("size", new Vector2(BarWidth, BarHeight));
        Place(new ColorRect { Material = _bar, MouseFilter = Control.MouseFilterEnum.Ignore }, 0.815f, BarWidth, BarHeight);
        // Le pourcentage se lit à côté : par-dessus, il cacherait le remplissage.
        _percent = Text(string.Empty, "NoticeLabel", 0.815f, 20, new Color(0.81f, 0.94f, 1f));
        _percent.HorizontalAlignment = HorizontalAlignment.Left;
        _percent.AnchorLeft = 0.5f;
        _percent.OffsetLeft = (BarWidth / 2f) - 4f;
        _root.AddChild(_percent);
        _root.AddChild(_step = Text(string.Empty, "NoticeLabel", 0.868f, 22, new Color(0.81f, 0.94f, 1f)));
        _root.AddChild(_tip = Text(string.Empty, "MutedLabel", TipHeight, 19, null));
    }

    private void Place(Control control, float height, float width, float tall)
    {
        control.AnchorLeft = control.AnchorRight = 0.5f;
        control.AnchorTop = control.AnchorBottom = height;
        control.OffsetLeft = -width / 2f;
        control.OffsetRight = width / 2f;
        control.OffsetTop = -tall / 2f;
        control.OffsetBottom = tall / 2f;
        _root.AddChild(control);
    }

    private static Label Text(string text, string variation, float height, int size, Color? color)
    {
        var label = new Label { Text = text, ThemeTypeVariation = variation, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        label.AnchorRight = 1f;
        label.AnchorTop = label.AnchorBottom = height;
        label.OffsetTop = -30f;
        label.OffsetBottom = 30f;
        label.GrowVertical = Control.GrowDirection.Both;
        label.AddThemeFontSizeOverride("font_size", size);
        return color is { } ink ? label.Tint(ink) : label;
    }

    /// <summary>Couvre l'écran tout de suite : le joueur voit que son clic a compté.</summary>
    public void Open()
    {
        _finishing = false;
        _target = _shown = 0f;
        _tip.AnchorTop = _tip.AnchorBottom = TipHeight;
        _tip.RemoveThemeColorOverride("font_color");
        _reading = 0f;
        _daysPass = _skipped = false;
        _title.Text = Title;
        _step.Text = "Le parchemin se déplie…";
        string[] tips = GD.Load<LoadingLinesResource>("res://Data/loading_lines.tres")?.Tips ?? System.Array.Empty<string>();
        _tip.Text = tips.Length == 0 ? string.Empty : tips[GD.RandRange(0, tips.Length - 1)];
        Visible = true;
        _root.Modulate = Colors.White with { A = 0f };
        _fade?.Kill();
        _fade = CreateTween().SetIgnoreTimeScale(true);
        _fade.TweenProperty(_root, "modulate:a", 1f, FadeIn);
        Paint();
    }

    /// <summary>Où en est le chargement, et ce qui se prépare.</summary>
    public void Report(float progress, string? step = null)
    {
        _target = Mathf.Max(_target, progress);
        if (step is not null)
        {
            _step.Text = step;
        }
    }

    /// <summary>Le joueur revient après une longue absence : le titre le dit, et la place du conseil se libère.</summary>
    public void TellAbsence(int days)
    {
        _title.Text = days switch { 1 => "UN JOUR A PASSÉ", 2 => "DEUX JOURS ONT PASSÉ", 3 => "TROIS JOURS ONT PASSÉ", _ => $"{days} JOURS ONT PASSÉ" };
        _tip.Text = string.Empty;
        _tip.AnchorTop = _tip.AnchorBottom = AbsenceHeight;
        _tip.AddThemeColorOverride("font_color", new Color(0.72f, 0.82f, 0.92f));
        _daysPass = true;
        _skipped = false;
    }

    /// <summary>Un jour de plus, et ce qu'on en retient.</summary>
    public async Task TellDay(int day, string line)
    {
        if (!Visible)
        {
            return;
        }

        _tip.Text += (_tip.Text.Length > 0 ? "\n" : string.Empty) + $"Jour {day}   ·   {line}";
        _reading = _skipped ? 0f : _reading + ReadSeconds;
        await Wait(DaySeconds);
    }

    /// <summary>Laisse finir de lire, sans retenir le joueur pressé : une touche ou un clic suffit.</summary>
    public async Task LetRead()
    {
        _daysPass = false;
        if (Visible && _reading > 0f)
        {
            _step.Text = "Une touche pour reprendre la route";
            _target = 1f;
            await Wait(_reading);
        }
    }

    /// <summary>Attend, sauf si le joueur a déjà fait signe de passer.</summary>
    private async Task Wait(float seconds)
    {
        ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000f);
        SceneTree tree = GetTree();
        while (Visible && _reading > 0f && Time.GetTicksMsec() < end)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    /// <summary>Tout est prêt : la barre finit de se remplir, puis le monde apparaît.</summary>
    public void Finish()
    {
        if (!Visible || _finishing)
        {
            return;
        }

        _finishing = true;
        _target = 1f;
        _root.MouseFilter = Control.MouseFilterEnum.Stop;
        _fade?.Kill();
        _fade = CreateTween().SetIgnoreTimeScale(true);
        _fade.TweenMethod(Callable.From<float>(value => _shown = Mathf.Max(_shown, value)), _shown, 1f, 0.25);
        _fade.TweenProperty(_root, "modulate:a", 0f, FadeOut).SetDelay(0.1);
        _fade.TweenCallback(Callable.From(() => Visible = false));
    }

    /// <summary>Un chargement a échoué : on ne laisse pas le joueur devant une barre arrêtée.</summary>
    public void Cancel()
    {
        _fade?.Kill();
        _finishing = false;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        // Une image d'une demi-seconde ne doit pas faire sauter le dessin.
        float step = Mathf.Min((float)delta, 0.05f);
        // Des jours entiers défilent : le sceau tourne plus vite.
        _clock += _daysPass ? step * 6f : step;
        if (_shown < _target)
        {
            _shown = Mathf.MoveToward(_shown, _target, step * Mathf.Max(0.35f, (_target - _shown) * 6f));
        }
        else if (!_finishing)
        {
            // Le moteur annonce sa lecture par à-coups (souvent « la moitié » pendant plusieurs secondes) : entre
            // deux, la lumière avance vers la fin de l'étape, de moins en moins vite, sans jamais la dépasser.
            float end = _target < FilesShare ? FilesShare : Mathf.Min(_target + 0.08f, 0.99f);
            _shown += Mathf.Max(0f, end - _shown) * step * 0.35f;
        }

        Paint();
    }

    private void Paint()
    {
        _seal.SetShaderParameter("progress", _shown);
        _seal.SetShaderParameter("clock", _clock);
        _bar.SetShaderParameter("progress", _shown);
        _bar.SetShaderParameter("clock", _clock);
        _percent.Text = $"{_shown * 100f:0} %";
    }

    /// <summary>Rien de ce qui est dessous ne reçoit de touche.</summary>
    public override void _Input(InputEvent inputEvent)
    {
        if (IsOpen && inputEvent is InputEventKey or InputEventMouseButton or InputEventJoypadButton)
        {
            if (inputEvent.IsPressed() && !inputEvent.IsEcho())
            {
                _reading = 0f;
                _skipped = true;
            }

            GetViewport().SetInputAsHandled();
        }
    }
}
