using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// La bête qui te bat (§9.4 bis, demandé par l'auteur le 28/12/2026) : dès le premier jour, elle rôde autour du village, bien
/// trop forte. Elle ne tue pas : elle gagne, et elle s'en va. On la recroise, on lui en prend un peu plus à chaque fois, et
/// un jour elle tombe, pour de bon. C'est la mesure des progrès du héros.
/// </summary>
/// <remarks>Volontairement simple : elle ne monte pas en grade, ne retient rien de ce qu'on lui a fait et ne parle pas.</remarks>
public partial class WorldController
{
    private const string RivalRumor = "rival";

    /// <summary>Le jour et le nombre de rencontres pour lesquels <see cref="_haunt"/> a été cherché.</summary>
    private (int Day, int Meetings) _hauntKey = (-1, -1);
    private HexCoord? _haunt;

    private bool IsRival(WorldMonster monster) => Catalog.Rival is { } rival && monster.Data == rival.Beast;

    private bool RivalAbout => Catalog.Rival is { Beast: not null } rival && GreatState(rival).Slain == 0 && _tutorial.IsDone;

    /// <summary>L'endroit où elle se tient aujourd'hui.</summary>
    private HexCoord? Haunt()
    {
        (int, int) key = (Today, GreatState(Catalog.Rival!).Step);
        if (_hauntKey != key)
        {
            (_hauntKey, _haunt) = (key, GreatBeasts.Haunt(_settlements[0].Cell, key.Item1, key.Item2, IsTraceGround, Seed));
        }

        return _haunt;
    }

    private void TickRival()
    {
        WorldMonster? there = _monsters.FirstOrDefault(IsRival);
        if (_combat is not null)
        {
            return;
        }

        HexCoord? spot = RivalAbout ? Haunt() : null;
        if (there is not null && !(spot is { } haunt && there.Home.DistanceTo(haunt) <= 1) && !there.Busy && !_fog.IsVisible(there.Cell))
        {
            // Un autre jour, un autre coin. Jamais sous les yeux du joueur.
            _monsters.Remove(there);
            there.View.QueueFree();
            there = null;
        }

        // La place est prise ? Juste à côté fera l'affaire.
        if (there is null && spot is { } center && _map.Contains(center)
            && HexCoord.Range(center, 1).OrderBy(c => c.DistanceTo(center)).Where(c => _map.Contains(c) && IsTraceGround(c) && c.DistanceTo(_heroCell) > 2 && !_fog.IsVisible(c) && _monsters.All(m => m.Cell != c))
                .Cast<HexCoord?>().FirstOrDefault() is { } cell)
        {
            SpawnMonster(Catalog.Rival!.Beast!, cell);
            _monsters[^1].IsMaster = true;
            Log.Info(LogCategory, $"{Catalog.Rival.Beast!.Name} rôde en {cell}.");
        }
    }

    /// <summary>A-t-on perdu contre elle ? À deux, la défaite suit son cours habituel : l'autre écran attend la même.</summary>
    private bool SparesHero(CombatSession session, Dictionary<Combatant, WorldMonster> foes)
        => session.Outcome == CombatOutcome.Defeat && !_friendFought && !IsGuest && foes.Any(f => f.Key.IsAlive && IsRival(f.Value));

    /// <summary>Combat perdu ou fui contre elle : ce qu'on lui a pris, et ce qu'il en reste à dire.</summary>
    private void SettleRival(CombatSession session, Dictionary<Combatant, WorldMonster> foes, bool spared)
    {
        if (IsGuest || foes.Where(f => f.Key.IsAlive && IsRival(f.Value)).Select(f => f.Key).FirstOrDefault() is not { } beast || Catalog.Rival is not { } rival)
        {
            return;
        }

        GreatBeastState before = GreatState(rival);
        int taken = 100 - Mathf.CeilToInt(beast.Hp * 100f / beast.MaxHp);
        _greats[rival.Beast!.Id] = GreatBeasts.Meet(before, taken);
        Log.Info(LogCategory, $"{beast.Name} : {taken} % de sa vie, record {before.Best} %.");
        if (!spared)
        {
            return;
        }

        foreach (WorldMonster gone in _monsters.Where(IsRival).ToList())
        {
            _monsters.Remove(gone);
            gone.View.QueueFree();
        }

        _engageAllowedAt = _time + (EngageCooldown * 2f);
        _ = _heroView.PlayAction("Spawn_Ground");
        string sign = rival.Signs[Mathf.Min(taken * rival.Signs.Length / 100, rival.Signs.Length - 1)];
        string record = before.Step == 0 ? $"Tu lui as pris {taken} % de sa vie." : $"Tu lui as pris {taken} % de sa vie. Ton record : {before.Best} %.";
        _choiceMenu.Open(rival.Beast.Name, $"{sign}\n{record}", () => System.Array.Empty<MenuChoice>(), "banner_choice");
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Tant qu'on ne l'a pas rencontrée, la taverne prévient.</summary>
    private IEnumerable<Rumor> RivalFacts()
    {
        if (RivalAbout && _here == _settlements[0] && Catalog.Rival is { } rival && GreatState(rival).Step == 0 && Haunt() is { } cell)
        {
            yield return new Rumor(RumorKind.Monster, RivalRumor, rival.Hearsay, cell.Q, cell.R);
        }
    }

    private bool IsStaleRivalRumor(Rumor rumor) => rumor.Subject == RivalRumor && (!RivalAbout || GreatState(Catalog.Rival!).Step > 0);
}
