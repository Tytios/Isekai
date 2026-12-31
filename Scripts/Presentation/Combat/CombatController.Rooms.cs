using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Presentation.World;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Les salles qui ont leur propre règle, à l'écran (<see cref="RoomRule"/>) : l'eau qui prend le terrain, et le noir.
/// </summary>
/// <remarks>
/// Dans le noir, un ennemi hors de la lumière n'est pas dessiné du tout, ni nommé dans les listes : pousser la luminosité
/// de l'écran ne montre donc rien de plus.
/// </remarks>
public partial class CombatController
{
    private static readonly Color NextFloodColor = new(0.25f, 0.62f, 1f, 0.55f);

    private static readonly Color NextEmberColor = new(1f, 0.45f, 0.1f, 0.5f);

    private bool InTheDark => _session.Rule == RoomRule.Dark;

    /// <summary>Le joueur sait-il où est ce combattant (du vrai combat ou d'un aperçu) ?</summary>
    /// <remarks>
    /// On se fie au vrai combat, jamais à l'aperçu : sinon, promener son fantôme suffirait à éclairer toute la salle sans
    /// dépenser un pas.
    /// </remarks>
    private bool Knows(Combatant combatant)
        => !InTheDark || combatant.Team == _hero.Team || _session.ById(combatant.Id) is not { } real || _session.IsSeen(real);

    /// <summary>Cibles de cette carte, au bout de la file, parmi celles qu'on voit.</summary>
    private IEnumerable<Combatant> TargetsOf(CardInstance card) => _plan is null ? Array.Empty<Combatant>() : View.ValidTargets(_plan.Ghost, card).Where(Knows);

    private IEnumerable<Combatant> KnownFoes(CombatSession view, Combatant of) => view.EnemiesOf(of).Where(Knows);

    /// <summary>Quelqu'un se tient-il là, qu'on ne voit pas ?</summary>
    private bool HidesSomeone(HexCoord cell) => InTheDark && View.Combatants.Any(c => c.IsActive && c.Position == cell && !Knows(c));

    private bool IsColdBrazier(HexCoord cell)
        => InTheDark && !_session.LitBraziers.Contains(cell) && _session.Arena.TryGet(cell, out HexCell content) && content.Feature == HexFeature.Brazier;

    private void SubscribeToRooms(Action<IDisposable> keep)
    {
        void On<T>(Func<T, Task> animate) => keep(_session.Events.Subscribe<T>(e => _pending.Enqueue(() => animate(e))));

        On<WaterRoseEvent>(async e =>
        {
            foreach (HexCoord cell in e.Cells)
            {
                _ground!.Flood(cell);
            }

            Game.Instance.Audio.Play(Sfx.Splash, -3f, 0.8f);
            _rig?.AddTrauma(0.12f * Feel.ShakeScale);
            await Wait(0.6);
        });

        On<SweptAwayEvent>(e => _views[e.Combatant].Shove(new[] { _grid.CellToWorld(e.Cell) }));

        On<BrazierLitEvent>(e =>
        {
            _ground!.Kindle(e.Cell);
            Game.Instance.Audio.Play(Sfx.CastFire, -6f, 0.8f);
            return Wait(0.35);
        });
    }

    /// <summary>La première fois, on dit la règle : elle se lit ensuite sur le terrain.</summary>
    private string RoomNotice() => _session.Rule switch
    {
        RoomRule.Tide => "L'eau monte. Le dallage du milieu reste sec.",
        RoomRule.Dark => "Ta lanterne éclaire à deux cases. Longe un brasero pour l'allumer.",
        RoomRule.Rubble => "Des gravats partout : les franchir coûte deux pas.",
        RoomRule.Webs => "Des toiles partout. Elles retiennent, et elles brûlent.",
        RoomRule.Embers => "Il pleut des braises : les cases orange brûleront au prochain tour.",
        _ => "Un ennemi te barre la route.",
    };

    /// <summary>Met le terrain et les silhouettes en accord avec la lumière.</summary>
    /// <param name="reveal">
    /// Vrai avant de jouer une série d'animations : on montre ceux qui y paraîtront. Faux après : on efface ceux qui sont
    /// retournés dans l'ombre. Personne ne disparaît donc au milieu d'un geste.
    /// </param>
    private void RefreshSight(bool reveal)
    {
        if (!InTheDark)
        {
            return;
        }

        foreach (Combatant bearer in _session.Combatants.Where(c => c.Team == _hero.Team && c.IsActive))
        {
            _views[bearer].CarriesLantern = true;
        }

        foreach (Combatant foe in _session.Combatants.Where(c => c.Team != _hero.Team && c.IsActive))
        {
            bool seen = _session.IsSeen(foe);
            if (seen || !reveal)
            {
                _views[foe].Visible = seen;
            }
        }

        var light = new FogOfWar(_grid.Map);
        light.Remember(_grid.Map.Coords);
        light.AddAlwaysVisible(_session.Arena.Coords.Where(_session.IsLit));
        _grid.SetFog(light);
    }

    /// <summary>Cases que l'eau ou les braises prendront au prochain tour de table.</summary>
    private IEnumerable<(HexCoord Cell, Color Color)> FloodHints(CombatSession view) => view.NextFlood().Select(c => (c, NextFloodColor)).Concat(view.NextEmbers().Select(c => (c, NextEmberColor)));

    /// <summary>Ce que la case survolée a de particulier dans cette salle (<c>null</c> : rien).</summary>
    private string? RoomHint(CombatSession view, HexCoord cell)
    {
        if (HidesSomeone(cell))
        {
            return "Quelqu'un respire, là, dans le noir.";
        }

        if (IsColdBrazier(cell))
        {
            return "Brasero éteint : passe à côté pour l'allumer.";
        }

        return null;
    }
}
