using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Feel;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le geste en temps réel (parade, enchaînement ; notes de conception §7.11) : la touche dans son hexagone, un liseré
/// d'or autour, et un hexagone clair qui se resserre dessus. On appuie quand il est dans l'or ; en son milieu, c'est
/// parfait.
/// </summary>
/// <remarks>
/// <para>
/// Le liseré ne triche pas : l'hexagone avance à vitesse constante, et la largeur de l'or est exactement la distance
/// qu'il parcourt pendant la fenêtre tolérée. Un geste difficile a donc un liseré plus mince.
/// </para>
/// <para>
/// Il reste petit, posé sur le combattant : ni voile, ni bandeau, ni consigne (demande de l'auteur du 29/12/2026). Le son
/// et le ralenti préviennent déjà. Le mot disparaît avec l'habitude, comme pour la touche « interagir ».
/// </para>
/// <para>
/// Ce n'est qu'un affichage : le contrôleur de combat mesure le temps, note l'appui et donne ici le temps écoulé
/// (<see cref="Elapsed"/>) et le résultat (<see cref="ShowResult"/>).
/// </para>
/// </remarks>
public partial class ReactionRing : Control
{
    private const float TargetRadius = 39f;
    private const float StartRadius = 104f;
    private const float KeyRadius = 21f;

    /// <summary>Ce qui prévient d'un geste : qui frappe et avec quoi, et d'où cela vient.</summary>
    /// <param name="Detail">Qui frappe, et avec quoi ; ou l'enchaînement.</param>
    /// <param name="Tint">Rouge pour se défendre, or pour attaquer.</param>
    /// <param name="From">D'où vient le coup, à l'écran (<c>null</c> : de soi).</param>
    public sealed record Herald(string Detail, Color Tint, Vector2? From);

    private static readonly Color Gold = Inks.Gold;
    private static readonly Color Bright = new(1f, 0.95f, 0.78f);

    private readonly List<(Vector2 Way, float Speed, float Size)> _sparks = new();
    private readonly RandomNumberGenerator _random = new();
    private Herald? _herald;
    private string _key = string.Empty;
    private string _word = string.Empty;
    private string _result = string.Empty;
    private bool _dodgeKnown;
    private double _heraldSeconds;
    private double _elapsed;
    private double _lead = 1;
    private double _window;
    private double _perfect;
    private double _dodge;
    private double _verdictAt = -1;
    private Color _verdictColor;
    private Tween? _fade;

    /// <summary>Les gestes que le joueur connaît : leur mot ne s'affiche plus.</summary>
    public ActionHabits Habits { get; set; } = new();

    /// <summary>Secondes depuis que l'hexagone bouge (négatif : l'annonce dure encore) ; l'impact est à la fin du resserrement.</summary>
    public double Elapsed
    {
        get => _elapsed;
        set
        {
            _elapsed = value;
            _heraldSeconds = Math.Max(_heraldSeconds, -value);
            QueueRedraw();
        }
    }

    /// <summary>Pixels parcourus par l'hexagone en une seconde.</summary>
    private float Speed => (float)((StartRadius - TargetRadius) / _lead);

    private bool InBand => Math.Abs(_elapsed - _lead) <= _window;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    /// <summary>Fait apparaître le geste, l'hexagone grand ouvert, centré sur <see cref="Control.Position"/>.</summary>
    /// <param name="action">Ce qu'on fait en appuyant (« Pare », « Enchaîne ») ; vide : rien à dire.</param>
    /// <param name="lead">Secondes jusqu'à l'impact.</param>
    /// <param name="window">Écart toléré autour de l'impact.</param>
    /// <param name="perfect">Écart toléré pour un geste parfait.</param>
    /// <param name="dodge">Écart toléré pour esquiver (0 : on ne peut pas).</param>
    /// <param name="key">Touche à appuyer, si ce n'est pas celle de la parade.</param>
    /// <param name="herald">Ce qui prévient du geste.</param>
    public void Begin(string action, double lead, double window, double perfect, double dodge = 0, string? key = null, Herald? herald = null)
    {
        _fade?.Kill();
        (_lead, _window, _perfect, _dodge) = (lead, window, perfect, dodge);
        _verdictAt = -1;
        (_herald, _heraldSeconds) = (herald, 0);
        _word = action.Length > 0 && !Habits.Knows(action) ? action : string.Empty;
        Habits.Did(action);
        _dodgeKnown = Habits.Knows(DodgeWord);
        if (dodge > 0)
        {
            Habits.Did(DodgeWord);
        }

        _key = key ?? InputActions.KeyOf(InputActions.React);
        _sparks.Clear();
        Modulate = Colors.White;
        Scale = Vector2.One;
        Elapsed = 0;
        Visible = true;
    }

    private const string DodgeWord = "Esquive";

    /// <summary>Affiche le verdict, puis s'efface.</summary>
    /// <param name="text">Le verdict.</param>
    /// <param name="color">Sa couleur.</param>
    /// <param name="sparks">0 : raté ; 1 : réussi ; 2 : parfait.</param>
    public void ShowResult(string text, Color color, int sparks = 0)
    {
        _result = text;
        _verdictAt = Now;
        _verdictColor = color;
        for (int i = 0; i < sparks * 9; i++)
        {
            _sparks.Add((Vector2.Right.Rotated(_random.RandfRange(0f, Mathf.Tau)), _random.RandfRange(50f, 90f + (sparks * 30f)), _random.RandfRange(2f, 4f)));
        }

        _fade?.Kill();
        Scale = Vector2.One * (sparks > 0 ? 1.2f : 1.05f);
        _fade = CreateTween();
        _fade.SetIgnoreTimeScale();
        _fade.TweenProperty(this, "scale", Vector2.One, 0.16).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _fade.TweenInterval(0.45);
        _fade.TweenProperty(this, "modulate:a", 0f, 0.25);
        _fade.TweenCallback(Callable.From(() => Visible = false));
    }

    /// <summary>Part de l'annonce déjà passée (1 : l'hexagone bouge).</summary>
    private float Heralded => _elapsed >= 0 || _heraldSeconds <= 0 ? 1f : 1f - (float)(-_elapsed / _heraldSeconds);

    private static double Now => Time.GetTicksUsec() / 1_000_000.0;

    public override void _Process(double delta)
    {
        if (Visible && _verdictAt >= 0)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_verdictAt >= 0)
        {
            DrawVerdict((float)(Now - _verdictAt));
            return;
        }

        if (_herald is { From: { } from } herald && _elapsed < 0)
        {
            DrawThread(from - Position, herald.Tint);
        }

        float half = Mathf.Max(3.5f, (float)_window * Speed), core = Mathf.Max(1.5f, (float)_perfect * Speed);
        bool hot = InBand;
        // Un fond sombre juste sous l'or : il se lit sur la neige comme sur l'herbe.
        Trace(TargetRadius, Inks.Outline with { A = 0.5f }, (half * 2f) + 5f);
        Trace(TargetRadius, new Color(Gold, hot ? 0.8f : 0.45f), half * 2f);
        Trace(TargetRadius, new Color(Bright, hot ? 1f : 0.85f), core * 2f);

        // L'esquive : deux traits bleus, plus serrés que l'or.
        if (_dodge > 0)
        {
            float slip = (float)_dodge * Speed;
            Trace(TargetRadius - slip, Inks.Awakening, 1.5f);
            Trace(TargetRadius + slip, Inks.Awakening, 1.5f);
        }

        // Pendant l'annonce, l'hexagone attend, grand ouvert, et la touche bat : c'est elle qu'il faut avoir sous le doigt.
        float radius = Mathf.Max(6f, StartRadius - (Speed * (float)Math.Max(0, _elapsed)));
        Trace(radius, Inks.Outline with { A = 0.75f }, 7f);
        Trace(radius, hot ? Colors.White : Inks.Halo, 3.5f);
        float beat = _elapsed < 0 ? 1f + (0.14f * Mathf.Sin(Heralded * Mathf.Tau * 2f)) : 1f;
        KeyBadge.DrawKey(this, Vector2.Zero, KeyRadius * beat, _key, hot ? Gold : Inks.Halo, 19);
        DrawWords();
    }

    /// <summary>À droite, tout petit : le geste tant qu'on l'apprend, qui frappe, et la touche d'esquive.</summary>
    private void DrawWords()
    {
        float x = (StartRadius * 0.866f) + 12f, y = -10f;
        if (_word.Length > 0)
        {
            KeyBadge.Write(this, _word, new Vector2(x, y), 21, Inks.Text);
        }

        if (_herald is { } herald)
        {
            KeyBadge.Write(this, herald.Detail, new Vector2(x, _word.Length > 0 ? y + 21f : 6f), 16, herald.Tint.Lerp(Colors.White, 0.35f));
        }

        if (_dodge > 0)
        {
            float wide = KeyBadge.DrawKey(this, new Vector2(x + 18f, y + 46f), 14f, InputActions.KeyOf(InputActions.Dodge), Inks.Awakening, 15);
            if (!_dodgeKnown)
            {
                KeyBadge.Write(this, DodgeWord, new Vector2(x + 18f + wide + 7f, y + 52f), 16, Inks.Halo);
            }
        }
    }

    /// <summary>Un fil fin court de l'attaquant vers sa cible : on sait d'où vient le coup.</summary>
    private void DrawThread(Vector2 start, Color tint)
    {
        float t = Heralded, stop = StartRadius + 6f, length = start.Length();
        if (length <= stop)
        {
            return;
        }

        Vector2 tip = start.Lerp(start.Normalized() * stop, Mathf.Min(1f, t * 1.8f));
        DrawLine(start, tip, new Color(tint, 0.7f * (1f - (t * 0.4f))), 2f, true);
    }

    /// <summary>Un hexagone pointe en haut, comme les cases ; le premier côté est repassé pour fermer l'angle.</summary>
    private void Trace(float radius, Color color, float width)
    {
        Vector2[] edge = KeyBadge.Hexagon(Vector2.Zero, radius, radius * 0.866f);
        Vector2 middle = edge[0].Lerp(edge[1], 0.5f);
        DrawPolyline(edge.Skip(1).Prepend(middle).Append(edge[0]).Append(middle).ToArray(), color, width, true);
    }

    /// <summary>Le verdict : un mot, une onde courte, et quelques étincelles quand c'est réussi.</summary>
    private void DrawVerdict(float t)
    {
        float wide = GetThemeDefaultFont().GetStringSize(GameTranslation.Say(_result), HorizontalAlignment.Left, -1f, 24).X;
        KeyBadge.Write(this, _result, new Vector2(-wide / 2f, 8f), 24, _verdictColor);
        float fade = Mathf.Clamp(1f - (t / 0.5f), 0f, 1f);
        if (fade <= 0.03f)
        {
            return;
        }

        Trace(TargetRadius + (44f * Mathf.Sqrt(t)), new Color(_verdictColor, fade * (_sparks.Count > 0 ? 0.8f : 0.3f)), Mathf.Max(1f, 4f * fade));
        foreach ((Vector2 way, float speed, float size) in _sparks)
        {
            Vector2 at = way * (TargetRadius + (speed * Mathf.Sqrt(t)));
            Vector2 along = way * size * 2.6f * fade, side = way.Orthogonal() * size * 0.6f * fade;
            DrawColoredPolygon(new[] { at - along, at + side, at + along, at - side }, new Color(Bright.Lerp(_verdictColor, 0.5f), fade));
        }
    }
}
