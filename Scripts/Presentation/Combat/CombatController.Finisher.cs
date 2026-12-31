using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.World;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;

namespace Isekai.Presentation.Combat;

/// <summary>Le coup fatal (§4.1) : ralenti et gros plan ; et le bruit propre à chaque coup.</summary>
public partial class CombatController
{
    /// <summary>Vitesse du jeu au plus fort du ralenti.</summary>
    private const double FinisherSlow = 0.12;

    /// <summary>Durée (s, temps réel) du ralenti, puis du retour à la vitesse normale.</summary>
    private const double FinisherHold = 0.75;
    private const double FinisherRelease = 0.65;

    /// <summary>Distance de la caméra au plus près.</summary>
    private const float FinisherDistance = 7.5f;

    private ulong _finisherAt;

    /// <summary>Cette mort termine-t-elle le combat ? (le héros, ou le dernier ennemi debout)</summary>
    private bool EndsFight(Combatant fallen)
        => (fallen == _hero && Partner is not { IsActive: true }) || (fallen.Team != _hero.Team && !_session.Combatants.Any(c => c != fallen && c.Team == fallen.Team && c.IsActive));

    private void StartFinisher(Vector3 from, Vector3 to)
    {
        if (!Game.Instance.Settings.Finishers)
        {
            return;
        }

        _finisherAt = Time.GetTicksUsec();
        // Un peu plus près de la victime que de celui qui frappe : c'est elle qu'on regarde tomber.
        _rig?.CloseUp(from.Lerp(to, 0.7f) + (Vector3.Up * 0.9f), FinisherDistance);
        UpdateTimeScale();
    }

    /// <summary>Le maître lève son arme : un bref regard sur lui, puis la vue rend les cases à lire.</summary>
    private void StageBlow(Vector3 master, double seconds = 0.75, bool soft = true)
    {
        if (!Game.Instance.Settings.Finishers || _rig is not { } rig)
        {
            return;
        }

        rig.CloseUp(master + (Vector3.Up * 1.2f), 11f, soft);
        GetTree().CreateTimer(seconds).Timeout += () =>
        {
            if (_finisherAt == 0)
            {
                rig.EndCloseUp();
            }
        };
    }

    /// <summary>Vitesse imposée par le coup fatal (null : pas de coup fatal en cours).</summary>
    private double? FinisherScale()
    {
        if (_finisherAt == 0)
        {
            return null;
        }

        double since = (Time.GetTicksUsec() - _finisherAt) / 1_000_000.0;
        if (since < FinisherHold)
        {
            return FinisherSlow;
        }

        double back = (since - FinisherHold) / FinisherRelease;
        if (back >= 1)
        {
            _finisherAt = 0;
            return null;
        }

        return Mathf.Lerp(FinisherSlow, 1.0, back * back);
    }

    private StrikeSound StrikeOf(CardDefinition card)
        => _cardData.TryGetValue(card, out CardResource? data) ? data.StrikeOrFamily : StrikeSound.Fist;

    /// <summary>Le geste et la voix de celui qui attaque.</summary>
    private void PlayStrike(CardDefinition card, UnitView view, float gainDb = 0f, float pitch = 1f)
    {
        Game.Instance.Audio.PlaySwing(StrikeOf(card), gainDb, view.Visual.SoundPitch * pitch);
        Game.Instance.Audio.PlayVoice(view.Visual.Voice, VoiceCue.Attack, gainDb, view.Visual.SoundPitch * pitch);
    }
}
