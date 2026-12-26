using System;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>
/// La méditation (touche M) : le héros ferme les yeux et suit son souffle pour élargir son noyau de mana.
/// On tient la touche pour inspirer, on la relâche pour expirer ; il faut garder son cercle dans la bande de
/// lumière malgré les pensées parasites. Règles : <see cref="Meditation"/> et <see cref="MagicPath"/>.
/// </summary>
public partial class MeditationMenu : MenuWindow
{
    private static readonly string[] Stray =
    {
        "Est-ce que j'ai éteint le feu ?",
        "Marthe a dit douze. Pas onze.",
        "Un gobelin, ça médite ?",
        "Le nez me gratte.",
        "Trente-sept écuelles…",
        "Et si je respirais mal depuis toujours ?",
        "Quelque chose marche sur ma main.",
        "Ne pas penser à un slime. Raté.",
    };

    private MagicPath _magic = null!;
    private Func<int> _day = () => 0;
    private Func<string?> _refusal = () => null;
    private Label _facts = null!;
    private Label _help = null!;
    private Button _start = null!;
    private MeditationCircle _circle = null!;
    private Meditation? _session;
    private bool _holding;
    private int _thought;

    /// <summary>Une séance vient de finir (sauvegarde, journal).</summary>
    public event Action<MeditationResult>? Finished;

    /// <summary>Essais : la séance se joue toute seule.</summary>
    public bool Demo { get; set; }

    public override void _Ready()
    {
        SetUp("banner_camp", "MÉDITATION", InputActions.Meditate, new Vector2(860, 860), 0.3f);
        _facts = Line(string.Empty, "NoticeLabel", HorizontalAlignment.Center);
        Box.AddChild(_facts);
        _circle = new MeditationCircle { CustomMinimumSize = new Vector2(0, 460), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        Box.AddChild(_circle);
        _help = ItemText.Muted(string.Empty, 760f);
        _help.HorizontalAlignment = HorizontalAlignment.Center;
        _help.CustomMinimumSize = new Vector2(760, 84);
        _help.VerticalAlignment = VerticalAlignment.Center;
        Box.AddChild(_help);
        _start = new Button { Text = "FERMER LES YEUX", CustomMinimumSize = new Vector2(320, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _start.Pressed += Begin;
        Box.AddChild(_start);
    }

    /// <param name="magic">Magie du héros.</param>
    /// <param name="day">Jour du monde.</param>
    /// <param name="refusal">Motif qui empêche de méditer ici, ou <c>null</c>.</param>
    public void Open(MagicPath magic, Func<int> day, Func<string?> refusal)
    {
        (_magic, _day, _refusal) = (magic, day, refusal);
        _session = null;
        Refresh(null);
        Show();
        if (!_start.Disabled)
        {
            _start.GrabFocus();
        }

        if (Demo)
        {
            Begin();
        }
    }

    protected override void Close()
    {
        // Rouvrir les yeux au milieu d'une séance la perd, sans la compter.
        _session = null;
        base.Close();
    }

    private void Refresh(string? message)
    {
        bool active = _session is not null;
        _circle.Session = _session;
        _circle.Awakened = _magic.Awakened;
        _start.Visible = !active;
        CloseButton.Visible = !active;
        if (!_magic.Awakened)
        {
            _facts.Text = "TON NOYAU DORT";
            _help.Text = message ?? "Tu fermes les yeux. Rien. « La magie, on naît avec », répètent-ils tous. Pourtant, il t'a semblé sentir quelque chose bouger, tout au fond. Il te manque une étincelle : on raconte que les monstres des environs en portent parfois un fragment.";
            _start.Disabled = true;
            _start.Text = "RIEN NE VIENT";
            return;
        }

        int left = _magic.SessionsLeft(_day());
        _facts.Text = $"MANA {_magic.Mana} / {_magic.MaxMana}  ·  NOYAU {_magic.Progress} / {_magic.NextStep}  ·  MAGIE NIV. {_magic.Level}" + (_magic.NextLevelXp is { } next ? $" ({_magic.Xp} / {next} XP)" : string.Empty);
        string? refusal = _refusal();
        _start.Disabled = left == 0 || refusal is not null;
        _start.Text = left == 0 ? "L'ESPRIT EST SATURÉ" : $"FERMER LES YEUX ({left})";
        _help.Text = message ?? refusal ?? (left == 0
            ? "Ton esprit bourdonne : plus rien n'y entre aujourd'hui. Dors, et reviens demain."
            : $"Tiens {InputActions.KeyOf(InputActions.EndTurn)} (ou le clic) pour inspirer, relâche pour expirer. Garde ton cercle dans la bande de lumière. " + (_magic.CanGrow(_day()) ? "Ton noyau peut encore grandir aujourd'hui." : "Ton noyau a assez grandi pour aujourd'hui ; méditer le remplit encore."));
    }

    private void Begin()
    {
        _session = new Meditation(_magic.MaxMana);
        _holding = false;
        _thought = 0;
        Refresh(string.Empty);
        // Le bouton a disparu : plus rien ne doit réagir à la touche du souffle.
        GetViewport().GuiReleaseFocus();
        Game.Instance.Audio.Play(Sfx.CastArcane, -8f, 0.6f);
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!Visible || _session is null)
        {
            return;
        }

        bool breath = inputEvent.IsAction(InputActions.EndTurn) || inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left };
        if (breath)
        {
            _holding = inputEvent.IsPressed();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || _session is not { } session)
        {
            return;
        }

        bool inhale = Demo ? session.Target + (0.25f * Mathf.Sin(session.Time / Meditation.Breath * Mathf.Tau)) > session.Lungs : _holding;
        session.Advance((float)delta, inhale);
        if (session.Thoughts != _thought)
        {
            _thought = session.Thoughts;
            _circle.Think(Stray[(int)(GD.Randi() % (uint)Stray.Length)]);
            Game.Instance.Audio.Play(Sfx.Glass, -10f, 0.7f);
        }

        _help.Text = $"{(session.Target > session.Lungs + 0.03f ? "INSPIRE" : session.Target < session.Lungs - 0.03f ? "EXPIRE" : "TIENS")}   ·   CONCENTRATION {session.Quality * 100:0} %";
        if (session.IsOver)
        {
            _session = null;
            End(session.Quality);
        }
    }

    private void End(float quality)
    {
        if (_magic.Meditate(_day(), quality) is not { } result)
        {
            Refresh(null);
            return;
        }

        string text = quality switch
        {
            > 0.85f => "Le monde s'est tu. Il n'y avait plus que ton souffle.",
            > 0.5f => "Par moments, tu y étais presque.",
            _ => "Tu as surtout pensé à ton dos.",
        };
        text += $"\nNoyau +{result.Progress}, magie +{result.Xp} XP.";
        if (result.ManaGained > 0)
        {
            text += $"\nTON NOYAU S'ÉLARGIT : {_magic.MaxMana} points de mana.";
            Game.Instance.Audio.PlayUi(UiSound.Notice);
        }

        if (result.LevelsGained > 0)
        {
            text += $"\nMagie de niveau {_magic.Level}.";
        }

        Refresh(text);
        _circle.Flash = 1f;
        Finished?.Invoke(result);
        (_start.Disabled ? CloseButton : _start).GrabFocus();
    }
}

/// <summary>Le noyau et le souffle : la bande à suivre, le cercle du joueur, des poussières de mana.</summary>
public partial class MeditationCircle : Control
{
    private float _time;
    private string _thought = string.Empty;
    private float _thoughtAge = 9f;
    private float _calm;

    public Meditation? Session { get; set; }

    public bool Awakened { get; set; }

    /// <summary>Éclat de fin de séance, qui retombe.</summary>
    public float Flash { get; set; }

    public MeditationCircle() => MouseFilter = MouseFilterEnum.Ignore;

    public void Think(string thought) => (_thought, _thoughtAge) = (thought, 0f);

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            return;
        }

        _time += (float)delta;
        _thoughtAge += (float)delta;
        Flash = Mathf.MoveToward(Flash, 0f, (float)delta * 0.8f);
        _calm = Mathf.Lerp(_calm, Session is { InTune: true } ? 1f : 0f, 1f - Mathf.Exp(-6f * (float)delta));
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        float reach = Mathf.Min(Size.X, Size.Y) * 0.46f;
        float Radius(float breath) => reach * (0.30f + (0.66f * breath));
        float light = Awakened ? 1f : 0.25f;
        float breath = Session?.Lungs ?? (0.25f + (0.08f * Mathf.Sin(_time * 1.1f)));

        // Lueur du noyau : elle grandit avec le calme.
        for (int i = 5; i > 0; i--)
        {
            DrawCircle(center, Radius(breath) * (0.55f + (i * 0.09f)), Inks.Awakening with { A = (0.025f + (0.03f * _calm) + (0.05f * Flash)) * light });
        }

        // Poussières de mana, aspirées par l'inspiration.
        for (int i = 0; i < 46; i++)
        {
            float turn = (i * 2.399f) + (_time * (0.10f + (0.05f * (i % 5))));
            float far = Mathf.PosMod((i * 0.137f) - (_time * 0.05f * (1f + _calm)), 1f);
            Vector2 at = center + (Vector2.Right.Rotated(turn) * reach * (0.25f + (far * 0.95f)));
            DrawCircle(at, 1.2f + (i % 3 * 0.7f), Inks.Halo with { A = (1f - far) * (0.25f + (0.55f * _calm)) * light });
        }

        if (Session is { } session)
        {
            float width = reach * 0.66f * session.Tolerance * 2f;
            Color band = Inks.Halo.Lerp(Inks.Gold, _calm);
            DrawArc(center, Radius(session.Target), 0f, Mathf.Tau, 96, band with { A = 0.16f + (0.14f * _calm) }, width, true);
            DrawArc(center, Radius(session.Target), 0f, Mathf.Tau, 96, band with { A = 0.55f }, 1.5f, true);
            DrawArc(center, reach * 1.07f, -Mathf.Pi / 2f, (-Mathf.Pi / 2f) + (Mathf.Tau * session.Time / session.Duration), 96, Inks.Awakening with { A = 0.8f }, 3f, true);
        }

        DrawArc(center, Radius(breath), 0f, Mathf.Tau, 96, (Session is null ? Inks.Halo : Inks.Ember.Lerp(Colors.White, _calm)) with { A = 0.9f * light }, 4f, true);
        DrawHeart(center, reach * (0.10f + (0.02f * breath)), light);
        if (_thoughtAge < 2.6f && Session is not null)
        {
            float fade = Mathf.Min(1f, Mathf.Min(_thoughtAge * 3f, (2.6f - _thoughtAge) * 1.6f));
            Font font = GetThemeDefaultFont();
            string thought = GameTranslation.Say(_thought);
            Vector2 size = font.GetStringSize(thought, fontSize: 26);
            DrawString(font, center + new Vector2(-size.X * 0.5f, (-reach * 0.55f) - (_thoughtAge * 14f)), thought, fontSize: 26, modulate: Inks.Text with { A = fade });
        }
    }

    /// <summary>Le noyau : un cristal qui bat.</summary>
    private void DrawHeart(Vector2 at, float size, float light)
    {
        float beat = 1f + (0.06f * Mathf.Sin(_time * 3f)) + (0.5f * Flash);
        Vector2 up = at + new Vector2(0f, -size * 1.35f * beat), down = at + new Vector2(0f, size * 1.35f * beat);
        Vector2 left = at + new Vector2(-size * 0.85f * beat, 0f), right = at + new Vector2(size * 0.85f * beat, 0f);
        Color color = Awakened ? Inks.Awakening : Inks.Faded.Darkened(0.4f);
        DrawColoredPolygon(new[] { up, left, down }, color.Lightened(0.35f * light));
        DrawColoredPolygon(new[] { up, down, right }, color.Darkened(0.2f));
        DrawPolyline(new[] { up, left, down, right, up }, Colors.White with { A = 0.6f * light }, 1.5f, true);
    }
}
