using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Le terrain comme arme (§7.14) : poussées contre le décor, chutes, feu qui court dans l'herbe,
/// eau gelée, toiles au sol.
/// </summary>
/// <remarks>
/// Aucun hasard ici : une poussée, une brûlure ou la prochaine case en feu se lisent d'avance, et
/// l'aperçu du tour (§7.10) reste exact. Le vent, tiré une fois au début du combat, dit où va le feu.
/// </remarks>
public sealed partial class CombatSession
{
    // Celui qui vient de réussir une parade parfaite contre la carte en cours : elle ne le repousse pas.
    private Combatant? _unmoved;

    /// <summary>État passager du sol.</summary>
    public GroundLayer Ground { get; private init; } = new();

    /// <summary>Le vent pousse le feu d'une case à chaque tour de table (<c>null</c> : pas de vent, sous terre).</summary>
    public HexDirection? Wind { get; init; }

    /// <summary>L'herbe prend-elle feu ? Non sur un sol de pierre (les toiles et les arbres, si).</summary>
    public bool GrassBurns { get; init; } = true;

    /// <summary>Il pleut ou il neige : le feu prend encore où on le pose, mais il ne court pas et meurt dans le tour.</summary>
    public bool Damp
    {
        get => _damp || (MasterEnraged && Master is { CallsRain: true });
        init => _damp = value;
    }

    private readonly bool _damp;

    // ───────────────────────────── Marcher ─────────────────────────────

    /// <summary>Peut-on se tenir sur cette case, eau gelée comprise (sans compter les occupants) ?</summary>
    public bool CanStand(HexCoord cell) => ((Arena.IsWalkable(cell) || Ground.Toppled.Contains(cell)) && !Ground.Flooded.Contains(cell)) || IsFrozenWater(cell);

    /// <summary>Nombre de pas que coûte l'entrée sur une case.</summary>
    public int StepsInto(Combatant combatant, HexCoord cell)
        => Ground.KindAt(cell) switch
        {
            GroundKind.Web or GroundKind.Bramble or GroundKind.Amber when !combatant.WalksWebs => Rules.WebSteps,
            GroundKind.Rubble when !IsMaster(combatant) => 2,
            _ => 1,
        };

    /// <summary>Nombre de pas d'un chemin.</summary>
    public int StepsOf(Combatant combatant, IEnumerable<HexCoord> path) => path.Sum(c => StepsInto(combatant, c));

    /// <summary>Cette case brûlerait-elle ce combattant ?</summary>
    public bool Burns(Combatant combatant, HexCoord cell) => !combatant.IsFireproof && Ground.KindAt(cell) == GroundKind.Fire;

    /// <summary>Dégâts que ferait le feu à ce combattant s'il marchait jusque-là (0 sans incendie).</summary>
    public int FireOnTheWay(Combatant combatant, HexCoord destination)
        => combatant.IsFireproof || Ground.IsEmpty || PathTo(combatant, destination) is not { } path
            ? 0
            : path.Count(c => Burns(combatant, c)) * FireDamage(combatant);

    /// <summary>Règles de marche de ce combattant : occupants, eau gelée, toiles, et le moins de feu possible à pas égaux.</summary>
    private HexTravel TravelOf(Combatant combatant) => new()
    {
        IsBlocked = c => IsOccupied(c, combatant) || (Ground.Flooded.Contains(c) && !IsFrozenWater(c)),
        IsOpen = Ground.IsEmpty ? null : c => IsFrozenWater(c) || Ground.Toppled.Contains(c),
        Steps = Ground.IsEmpty ? null : c => StepsInto(combatant, c),
        IsAvoided = Ground.IsEmpty ? null : c => Burns(combatant, c),
    };

    /// <summary>Cases à portée de <paramref name="steps"/> pas.</summary>
    public Dictionary<HexCoord, int> CellsWithin(Combatant combatant, int steps)
        => HexPathfinder.Reachable(Arena, combatant.Position, steps, TravelOf(combatant));

    /// <summary>Se voient-ils ? Un arbre couché ne cache plus rien.</summary>
    public bool Sees(HexCoord from, HexCoord to) => HexPathfinder.HasLineOfSight(Arena, from, to, Ground.Toppled);

    private bool IsFrozenWater(HexCoord cell)
        => Ground.KindAt(cell) == GroundKind.Ice && IsWater(cell);

    // ───────────────────────────── Dégâts du décor ─────────────────────────────

    /// <summary>Dégâts d'un choc contre le décor ou un autre combattant.</summary>
    public int ShockDamage(Combatant combatant) => Scaled(Rules.ShockDamage, Rules.ShockRatio, combatant);

    /// <summary>Dégâts d'une chute de <paramref name="levels"/> niveaux.</summary>
    public int FallDamage(Combatant combatant, int levels) => Scaled(Rules.FallDamage, Rules.FallRatio, combatant) * levels;

    /// <summary>Dégâts d'une case en feu.</summary>
    public int FireDamage(Combatant combatant) => Scaled(Rules.FireDamage, Rules.FireRatio, combatant);

    // Une part des PV : sinon le décor, redoutable au début, ne ferait plus rien aux grosses bêtes.
    private static int Scaled(int flat, float ratio, Combatant combatant) => Math.Max(flat, (int)MathF.Round(combatant.MaxHp * ratio));

    /// <summary>Le décor blesse : ni moral, ni armure, ni parade n'y changent rien.</summary>
    private void Harm(Combatant combatant, TerrainHarm cause, int damage)
    {
        if (!combatant.IsActive || damage <= 0 || IsOver)
        {
            return;
        }

        combatant.Hp = LifeAfter(combatant, damage);
        Events.Publish(new TerrainDamageEvent(combatant, cause, damage));
        AfterWound(combatant);
    }

    // ───────────────────────────── Pousser ─────────────────────────────

    /// <summary>
    /// Calcule une poussée sans l'appliquer. La cible recule tout droit, à l'opposé de
    /// <paramref name="from"/>. Sur la glace, elle glisse sans que cela compte.
    /// </summary>
    public PushForecast ForecastPush(HexCoord from, Combatant target, int distance)
    {
        var path = new List<HexCoord>();
        if (target.IsHeavy || target.Perks.Rooted > 0)
        {
            return new PushForecast(path, PushEnd.Held);
        }

        List<HexCoord> line = HexCoord.Line(from, target.Position);
        if (line.Count < 2)
        {
            return new PushForecast(path, PushEnd.Free);
        }

        HexCoord step = line[^1] - line[^2];
        HexCoord cell = target.Position;
        for (int left = distance; left > 0;)
        {
            HexCoord next = cell + step;
            if (!Arena.Contains(next))
            {
                return new PushForecast(path, PushEnd.Edge);
            }

            if (IsWater(next) && !IsFrozenWater(next))
            {
                return new PushForecast(path, PushEnd.Water);
            }

            int climb = HeightDifference(next, cell);
            if (!CanStand(next) || climb > 0)
            {
                return new PushForecast(path, PushEnd.Wall, ShockDamage(target));
            }

            if (_combatants.FirstOrDefault(c => c.IsActive && c != target && c.Position == next) is { } struck)
            {
                return new PushForecast(path, PushEnd.Fighter, ShockDamage(target), struck);
            }

            path.Add(next);
            cell = next;
            if (climb < 0)
            {
                return new PushForecast(path, PushEnd.Fall, FallDamage(target, -climb));
            }

            switch (Ground.KindAt(cell))
            {
                case GroundKind.Web or GroundKind.Bramble or GroundKind.Amber:
                    return new PushForecast(path, PushEnd.Free);
                case GroundKind.Ice:
                    break;
                default:
                    left--;
                    break;
            }
        }

        return new PushForecast(path, PushEnd.Free);
    }

    /// <summary>Repousse la cible de <paramref name="distance"/> cases ; le décor décide de la suite.</summary>
    public void Push(Combatant source, Combatant target, int distance)
    {
        if (!target.IsActive || IsOver)
        {
            return;
        }

        // Une parade parfaite tient bon : ni dégâts, ni recul.
        if (_unmoved == target)
        {
            return;
        }

        PushForecast push = ForecastPush(source.Position, target, distance);
        List<HexCoord> path = push.Path.ToList();
        HexCoord start = target.Position;
        target.Position = path.Count > 0 ? path[^1] : start;
        Events.Publish(new CombatantPushedEvent(source, target, path, push.End, push.Struck));

        // Repoussé hors de la sortie, il ne peut plus s'y glisser.
        if (target.IsFleeing && !_exitCells.Contains(target.Position))
        {
            target.IsFleeing = false;
            Events.Publish(new FleeFailedEvent(target));
        }

        foreach (HexCoord cell in path.Where(c => Burns(target, c)))
        {
            Harm(target, TerrainHarm.Fire, FireDamage(target));
        }

        switch (push.End)
        {
            case PushEnd.Wall:
            case PushEnd.Fighter:
                Harm(target, TerrainHarm.Shock, push.Damage);
                if (push.Struck is { } struck)
                {
                    Harm(struck, TerrainHarm.Shock, ShockDamage(struck));
                }

                break;
            case PushEnd.Fall:
                Harm(target, TerrainHarm.Fall, push.Damage);
                break;
            case PushEnd.Water when target.IsActive:
                target.LostDecisionPoints = Rules.SoakedDecisionPoints;
                Events.Publish(new CombatantSoakedEvent(target, Rules.SoakedDecisionPoints));
                break;
        }
    }

    /// <summary>Attire la cible vers celui qui tire, case par case, tant que rien ne gêne et sans monter une butte.</summary>
    public void Pull(Combatant source, Combatant target, int distance)
    {
        if (!target.IsActive || IsOver || _unmoved == target)
        {
            return;
        }

        if (target.IsHeavy || target.Perks.Rooted > 0)
        {
            Events.Publish(new CombatantPushedEvent(source, target, System.Array.Empty<HexCoord>(), PushEnd.Held, null));
            return;
        }

        HexCoord last = target.Position;
        List<HexCoord> path = ChargePath(target.Position, source).Take(distance).TakeWhile(c =>
        {
            bool climbs = HeightDifference(c, last) > 0;
            last = c;
            return !climbs;
        }).ToList();
        if (path.Count > 0)
        {
            Settle(target, path[^1]);
            Events.Publish(new CombatantPushedEvent(source, target, path, PushEnd.Free, null));
            foreach (HexCoord _ in path.Where(c => Burns(target, c)))
            {
                Harm(target, TerrainHarm.Fire, FireDamage(target));
            }
        }
    }

    /// <summary>Deux combattants échangent leurs places ; un poids lourd ne bouge pas.</summary>
    public void TradePlaces(Combatant source, Combatant target)
    {
        if (target.IsHeavy || _unmoved == target)
        {
            Events.Publish(new CombatantPushedEvent(source, target, System.Array.Empty<HexCoord>(), PushEnd.Held, null));
            return;
        }

        (HexCoord mine, HexCoord theirs) = (source.Position, target.Position);
        Settle(source, theirs);
        Settle(target, mine);
        Events.Publish(new PlacesTradedEvent(source, target));
    }

    /// <summary>Le change de case malgré lui : s'il filait par la sortie, c'est raté.</summary>
    private void Settle(Combatant moved, HexCoord cell)
    {
        moved.Position = cell;
        if (moved.IsFleeing && !_exitCells.Contains(cell))
        {
            moved.IsFleeing = false;
            Events.Publish(new FleeFailedEvent(moved));
        }
    }

    /// <summary>Il aura ces PD de moins au prochain tour ; on ne cumule pas deux larcins.</summary>
    public void Rob(Combatant target, int points)
    {
        target.LostDecisionPoints = System.Math.Max(target.LostDecisionPoints, points);
        Events.Publish(new PointsRobbedEvent(target, points));
    }

    /// <summary>Quelques pas de plus, pour ce tour seulement.</summary>
    public void Quicken(Combatant combatant, int steps)
    {
        combatant.StepsLeft += steps * combatant.MoveCostMultiplier;
        Events.Publish(new QuickenedEvent(combatant, steps));
    }

    // ───────────────────────────── Feu, glace, toiles ─────────────────────────────

    /// <summary>Cette case peut-elle prendre feu ?</summary>
    public bool CanBurn(HexCoord cell)
    {
        if (!Arena.TryGet(cell, out HexCell content) || IsWater(cell))
        {
            return false;
        }

        return Ground.KindAt(cell) switch
        {
            GroundKind.Web or GroundKind.Bramble => true,
            GroundKind.None => !Ground.Burnt.Contains(cell) && (IsWood(cell) || (GrassBurns && content is { Feature: HexFeature.None, Terrain: HexTerrain.Grass })),
            _ => false,
        };
    }

    /// <summary>Change le sol d'une case, si elle s'y prête. Renvoie vrai si quelque chose a changé.</summary>
    public bool ChangeGround(HexCoord cell, GroundKind kind)
    {
        if (!Arena.Contains(cell))
        {
            return false;
        }

        GroundKind now = Ground.KindAt(cell);
        switch (kind)
        {
            case GroundKind.Fire when now == GroundKind.Ice:
                // Le feu fait fondre la glace, sauf sous les pieds de quelqu'un au milieu de l'eau.
                if (IsFrozenWater(cell) && IsOccupied(cell))
                {
                    return false;
                }

                SetGround(cell, GroundKind.None, 0);
                return true;
            case GroundKind.Fire when CanBurn(cell):
                SetGround(cell, GroundKind.Fire, Damp ? 1 : Rules.FireRounds);
                return true;
            case GroundKind.Ice when now == GroundKind.Fire && !CanStand(cell):
                SetGround(cell, GroundKind.None, 0);
                return true;
            case GroundKind.Ice when IsWater(cell) || CanStand(cell):
                SetGround(cell, GroundKind.Ice, Rules.IceRounds);
                return true;
            case GroundKind.Web or GroundKind.Bramble or GroundKind.Amber when now == GroundKind.None && CanStand(cell):
                SetGround(cell, kind, Rules.WebRounds);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Cases que le feu gagnera au prochain tour de table : celle que le vent désigne, et tout ce
    /// qui flambe d'un rien juste à côté (arbres, souches, toiles). Affichées d'avance au joueur.
    /// </summary>
    public List<HexCoord> NextFires()
    {
        var next = new HashSet<HexCoord>();
        if (Damp)
        {
            return new List<HexCoord>();
        }

        foreach (HexCoord cell in Ground.CellsOf(GroundKind.Fire))
        {
            foreach (HexCoord side in cell.Neighbors())
            {
                bool downwind = Wind is { } wind && side == cell.Neighbor(wind);
                if (CanBurn(side) && (downwind || IsWood(side) || Ground.KindAt(side) is GroundKind.Web or GroundKind.Bramble))
                {
                    next.Add(side);
                }
            }
        }

        return next.OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
    }

    /// <summary>Un tour de table a passé : le feu court puis meurt, la glace fond, les toiles se défont.</summary>
    private void AgeGround()
    {
        if (Ground.IsEmpty)
        {
            return;
        }

        List<HexCoord> spreading = NextFires();
        foreach ((HexCoord cell, GroundPatch patch) in Ground.Patches.OrderBy(p => p.Key.Q).ThenBy(p => p.Key.R).ToList())
        {
            // La glace tient tant que quelqu'un se trouve dessus au milieu de l'eau.
            if (patch.RoundsLeft > 1)
            {
                Ground.Set(cell, patch.Kind, patch.RoundsLeft - 1);
            }
            else if (!(IsFrozenWater(cell) && IsOccupied(cell)))
            {
                SetGround(cell, GroundKind.None, 0);
            }
        }

        foreach (HexCoord cell in spreading)
        {
            SetGround(cell, GroundKind.Fire, Rules.FireRounds);
        }
    }

    private bool IsWood(HexCoord cell) => !Ground.Toppled.Contains(cell) && Arena.TryGet(cell, out HexCell content) && content.Feature is HexFeature.Trees or HexFeature.Stump or HexFeature.Crate;

    private void SetGround(HexCoord cell, GroundKind kind, int rounds)
    {
        if (kind == GroundKind.None)
        {
            Ground.Clear(cell);
        }
        else
        {
            Ground.Set(cell, kind, rounds);
        }

        Events.Publish(new GroundChangedEvent(cell, kind));
    }

    // ───────────────────────────── Ordres aux alliés ─────────────────────────────

    /// <summary>Consigne en cours pour les alliés (<c>null</c> : ils font à leur idée).</summary>
    public AllyOrder? Order { get; private set; }

    /// <summary>
    /// Donne une consigne aux alliés, ou la retire (<c>null</c>). Seulement pendant son propre tour :
    /// elle vaut jusqu'à la prochaine, donc une par tour. Gratuite.
    /// </summary>
    public bool TryGiveOrder(Combatant leader, AllyOrderKind? kind, Combatant? target = null)
        => Act(new OrderStep(leader.Id, kind, target?.Id), () => GiveOrder(leader, kind, target));

    private bool GiveOrder(Combatant leader, AllyOrderKind? kind, Combatant? target)
    {
        if (!IsTurnOf(leader) || leader.Ai is not null || !AlliesOf(leader).Any())
        {
            return false;
        }

        if (kind == AllyOrderKind.Focus && (target is not { IsActive: true } || target.Team == leader.Team || !_combatants.Contains(target)))
        {
            return false;
        }

        Order = kind is { } chosen ? new AllyOrder(chosen, leader, chosen == AllyOrderKind.Focus ? target : null) : null;
        Events.Publish(new AllyOrderGivenEvent(leader, Order));
        return true;
    }

    /// <summary>Compagnons encore debout.</summary>
    public IEnumerable<Combatant> AlliesOf(Combatant combatant) => _combatants.Where(c => c != combatant && c.IsActive && c.Team == combatant.Team);

    /// <summary>La consigne que doit suivre ce combattant, si elle tient toujours.</summary>
    public AllyOrder? OrderFor(Combatant combatant)
        => (combatant.FollowsCaptain ? CaptainOrder : Order) is { } order && combatant.Ai is not null && combatant.Team == order.Leader.Team
            && (combatant != order.Leader || order.Kind != AllyOrderKind.Protect)
            && order.Leader.IsActive && order.Target is null or { IsActive: true }
            ? order
            : null;

    /// <summary>
    /// Celui qui prendra ce coup à la place de la cible, une fois par tour : l'allié à qui le héros a dit « Protège-moi »,
    /// ou la grosse bête qui se tient à côté des siens. Un maître de donjon, lui, ne se dérange pour personne : viser son
    /// sorcier et toucher le chef passait pour un bug.
    /// </summary>
    public Combatant? GuardOf(Combatant target, Combatant attacker)
        => attacker.Team == target.Team ? null : AlliesOf(target)
            .Where(a => a.Ai is not null && a.GuardedRound != Round && a.Position.DistanceTo(target.Position) <= 1
                && ((OrderFor(a) is { Kind: AllyOrderKind.Protect } order && order.Leader == target) || (a.Ai.Guards && !IsMaster(a) && target.Ai is not { Guards: true } && !IsChanting(a))))
            .OrderByDescending(a => a.Hp)
            .ThenBy(a => a.Id)
            .FirstOrDefault();

    /// <summary>
    /// Dégâts gagnés au contact, depuis <paramref name="from"/>, sur une cible prise en tenaille : l'un des siens juste en
    /// face, ou un arbre, un rocher, un mur dans son dos (§7.5 bis).
    /// </summary>
    /// <remarks>Une rafale n'y gagne qu'un point par coup : sinon les armes rapides le compteraient trois fois.</remarks>
    public int PincerBonus(Combatant source, HexCoord from, Combatant target, CardDefinition card)
    {
        if (card.Kind != CardKind.Attack || source.Team == target.Team || from.DistanceTo(target.Position) != 1)
        {
            return 0;
        }

        HexCoord behind = (target.Position * 2) - from;
        bool caught = AlliesOf(source).Any(a => a.Position == behind)
            || (Arena.TryGet(behind, out HexCell solid) && solid.Feature != HexFeature.None && !CanStand(behind));
        return !caught ? 0 : card.Effects.OfType<DamageEffect>().Sum(e => e.Hits) > 1 ? Math.Min(1, Rules.PincerDamage) : Rules.PincerDamage;
    }

    /// <summary>Le plus mal en point des siens, lui compris, à cette distance et en vue (<c>null</c> : personne n'est blessé).</summary>
    public Combatant? MostHurt(Combatant healer, int range)
        => AlliesOf(healer).Append(healer)
            .Where(a => a.IsActive && a.Hp < a.MaxHp && a.Position.DistanceTo(healer.Position) <= range && (a == healer || HexPathfinder.HasLineOfSight(Arena, healer.Position, a.Position)))
            .OrderByDescending(a => a.MaxHp - a.Hp)
            .ThenBy(a => a.Id)
            .FirstOrDefault();
}
