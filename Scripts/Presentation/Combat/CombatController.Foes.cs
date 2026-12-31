using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Ne jamais chercher les ennemis des yeux (demande de l'auteur, 31/12/2026) : quand l'un tombe, la vue va au suivant ; ceux
/// qu'on ne voit pas ont un repère au bord de l'écran.
/// </summary>
public partial class CombatController
{
    /// <summary>Le temps (s) que la vue met à glisser jusqu'au suivant, avant que le combat reprenne.</summary>
    private const double GlanceSeconds = 0.45;

    private void TickFoes()
    {
        bool busy = _session.IsOver || _finisherAt != 0 || DeckOpen;
        _hud.Foes.Show(busy ? Array.Empty<FoeMark>() : KnownFoes(_session, _hero).Where(e => e.IsActive).Select(MarkOf));
    }

    private FoeMark MarkOf(Combatant foe)
    {
        Vector3 chest = _views[foe].GlobalPosition + (Vector3.Up * 0.9f);
        return new FoeMark(foe.Id, Portraits.GetValueOrDefault(foe), _camera.UnprojectPosition(chest), _camera.IsPositionBehind(chest), foe.Position.DistanceTo(Shown.Position));
    }

    private bool IsOnScreen(Vector3 at)
        => !_camera.IsPositionBehind(at) && _camera.GetViewport().GetVisibleRect().Grow(-50f).HasPoint(_camera.UnprojectPosition(at));

    /// <summary>Le joueur a cliqué sur son visage : la vue le montre, et le héros avec lui.</summary>
    private void OnFoeChosen(int id)
    {
        if (_session.ById(id) is { IsActive: true } foe && Knows(foe))
        {
            Game.Instance.Audio.PlayUi(UiSound.Select);
            LookAt(foe);
        }
    }

    private void LookAt(Combatant foe)
    {
        _rig?.Reveal(_views[_hero].GlobalPosition, _views[foe].GlobalPosition);
        _views[foe].Flash(new Color(Inks.Gold, 0.7f), 0.7);
    }

    private Combatant? NearestFoe() => KnownFoes(_session, _hero).Where(e => e.IsActive).OrderBy(e => e.Position.DistanceTo(_hero.Position)).ThenBy(e => e.Id).FirstOrDefault();

    /// <summary>Un ennemi vient de tomber : où est le prochain ? S'il se voit déjà, la caméra ne bouge pas, il luit seulement.</summary>
    private async Task ShowNextFoe()
    {
        if (_session.IsOver || !_hero.IsActive || NearestFoe() is not { } next)
        {
            return;
        }

        if (IsOnScreen(_views[next].GlobalPosition))
        {
            _views[next].Flash(new Color(Inks.Gold, 0.7f), 0.7);
            return;
        }

        LookAt(next);
        await Wait(GlanceSeconds);
    }

    /// <summary>À chaque tour du joueur, le héros et au moins un ennemi se voient.</summary>
    private void KeepFoesInSight()
    {
        List<Combatant> foes = KnownFoes(_session, _hero).Where(e => e.IsActive).ToList();
        if (foes.Count > 0 && (!IsOnScreen(_views[_hero].GlobalPosition) || !foes.Any(f => IsOnScreen(_views[f].GlobalPosition))))
        {
            LookAt(NearestFoe()!);
        }
    }
}
