using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Forme au sol d'un grand coup.</summary>
public enum BlowShape
{
    /// <summary>Autour de la proie.</summary>
    Blast,

    /// <summary>Tout droit, du maître jusqu'au bord, à travers la proie.</summary>
    Line,

    /// <summary>Autour du maître.</summary>
    Ring,
}

/// <summary>
/// Ce qui fait d'un ennemi un maître de donjon (§8.3) : un grand coup annoncé au sol un tour d'avance, et une colère à
/// mi-vie qui change la salle.
/// </summary>
/// <param name="Who">Identifiant du maître dans ce combat.</param>
/// <param name="Name">Nom du grand coup.</param>
/// <param name="Damage">Ses dégâts, avant puissance et moral.</param>
/// <param name="Ground">Ce qu'il laisse au sol, et ce dont la salle se couvre à mi-vie.</param>
/// <param name="Shape">Sa forme, et son ampleur en cases.</param>
/// <param name="Reach">Ampleur (rayon ; pour la ligne, largeur de chaque côté).</param>
/// <param name="AngryShape">La même chose, une fois en colère.</param>
/// <param name="AngryReach">Ampleur en colère.</param>
/// <param name="Rage">Dégâts gagnés par ses attaques ordinaires en colère.</param>
/// <param name="Cry">Ce qu'il dit à mi-vie.</param>
/// <param name="CallsKin">En colère, il fait venir ceux qui attendaient (<see cref="CombatSession.Waves"/>).</param>
/// <param name="CallsRain">En colère, il fait pleuvoir : le feu meurt et la foudre court d'un voisin à l'autre.</param>
public sealed record MasterPlan(int Who, string Name, int Damage, GroundKind Ground, BlowShape Shape, int Reach, BlowShape AngryShape, int AngryReach, int Rage, string Cry, bool CallsKin = false, bool CallsRain = false);

/// <summary>Un grand coup se prépare : ces cases seront frappées au prochain tour du maître.</summary>
public sealed record BlowAnnouncedEvent(Combatant Master, string Name, IReadOnlyList<HexCoord> Cells);

/// <summary>Le grand coup tombe. <c>Hit</c> : quelqu'un se tenait encore là.</summary>
public sealed record BlowFellEvent(Combatant Master, string Name, IReadOnlyList<HexCoord> Cells, bool Hit);

/// <summary>À mi-vie, le maître se met en colère et la salle change.</summary>
public sealed record MasterEnragedEvent(Combatant Master, string Cry);

/// <summary>
/// Les maîtres de donjon. Rien n'est tiré au sort et tout arrive au début du tour du maître : l'autre joueur, qui rejoue
/// les mêmes gestes, voit les mêmes cases rougir.
/// </summary>
public sealed partial class CombatSession
{
    private const int CalmPace = 3;
    private const int AngryPace = 2;

    private List<HexCoord>? _blow;
    private int _masterTurns;

    /// <summary>Le maître de ce combat (<c>null</c> : un combat ordinaire).</summary>
    public MasterPlan? Master { get; init; }

    /// <summary>Le maître est passé sous la moitié de sa vie, et il l'a fait savoir.</summary>
    public bool MasterEnraged { get; private set; }

    /// <summary>Cases que le grand coup annoncé frappera (vide : rien ne se prépare).</summary>
    public IReadOnlyList<HexCoord> Blow => _blow is { } cells && MasterFighter is not null ? cells : Array.Empty<HexCoord>();

    /// <summary>Le maître, s'il tient encore debout.</summary>
    public Combatant? MasterFighter => Master is { } plan ? _combatants.FirstOrDefault(c => c.Id == plan.Who && c.IsActive) : null;

    /// <summary>Un maître ne fuit pas : c'est chez lui.</summary>
    public bool IsMaster(Combatant combatant) => Master?.Who == combatant.Id;

    /// <summary>Dégâts que ferait le grand coup annoncé à ce combattant s'il finissait sur cette case (0 : à l'abri).</summary>
    public int BlowDamage(Combatant target, HexCoord cell)
        => Master is { } plan && MasterFighter is { } master && master.Team != target.Team && Blow.Contains(cell) ? PreviewDamage(master, target, plan.Damage) : 0;

    /// <summary>Début du tour du maître : le coup annoncé tombe, la colère éclate, ou un nouveau coup se prépare.</summary>
    private void PlayMaster(Combatant master)
    {
        if (Master is not { } plan || plan.Who != master.Id)
        {
            return;
        }

        if (_blow is { } cells)
        {
            _blow = null;
            _masterTurns = 0;
            if (!DropBlow(plan, master, cells))
            {
                // Tout ce poids dans le vide : il lui faut un moment pour se reprendre. C'est la récompense de l'esquive.
                master.LostDecisionPoints = master.BaseDecisionPoints / 2;
            }

            if (IsOver || !master.IsActive)
            {
                return;
            }
        }
        else
        {
            _masterTurns++;
        }

        if (!MasterEnraged && master.Hp * 2 <= master.MaxHp)
        {
            MasterEnraged = true;
            _masterTurns = AngryPace;
            master.Edge += plan.Rage;
            Events.Publish(new MasterEnragedEvent(master, plan.Cry));
            ChangeRoom(plan.Ground);
            if (plan.CallsKin)
            {
                CallWave(clear: false);
            }
        }

        // Le premier coup vient dès son deuxième tour : on apprend la règle tôt, quand il reste de quoi se tromper.
        if (_masterTurns >= (MasterEnraged ? AngryPace : CalmPace) || (Round == 2 && _masterTurns == 2))
        {
            PrepareBlow(plan, master);
        }
    }

    private void PrepareBlow(MasterPlan plan, Combatant master)
    {
        Combatant? prey = EnemiesOf(master).OrderBy(e => e.Position.DistanceTo(master.Position)).ThenBy(e => master.Position.ClockTo(e.Position)).FirstOrDefault();
        if (prey is null)
        {
            return;
        }

        (BlowShape shape, int reach) = MasterEnraged ? (plan.AngryShape, plan.AngryReach) : (plan.Shape, plan.Reach);
        IEnumerable<HexCoord> cells = shape switch
        {
            BlowShape.Blast => HexCoord.Range(prey.Position, reach),
            BlowShape.Ring => HexCoord.Range(master.Position, reach),
            _ => Swath(master.Position, prey.Position, reach),
        };
        _blow = cells.Where(c => c != master.Position && Arena.Contains(c) && CanStand(c)).Distinct().OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
        // Il prend son élan : ce tour-là, il frappe moitié moins.
        master.LostDecisionPoints = Math.Max(master.LostDecisionPoints, master.BaseDecisionPoints / 2);
        Events.Publish(new BlowAnnouncedEvent(master, plan.Name, _blow));
    }

    /// <summary>Une bande droite du maître jusqu'au bord, par-dessus la proie.</summary>
    private IEnumerable<HexCoord> Swath(HexCoord from, HexCoord to, int width)
    {
        // Assez loin pour sortir de n'importe quelle salle, quelle que soit la distance de la proie.
        const int Far = 6;
        return HexCoord.Line(from, from + ((to - from) * Far)).Where(Arena.Contains).SelectMany(c => HexCoord.Range(c, width)).Where(c => c.DistanceTo(to) <= c.DistanceTo(from) || c.DistanceTo(from) == 1);
    }

    /// <summary>Le coup tombe sur ceux qui sont restés. Renvoie faux si personne n'était là.</summary>
    private bool DropBlow(MasterPlan plan, Combatant master, List<HexCoord> cells)
    {
        List<Combatant> caught = EnemiesOf(master).Where(e => cells.Contains(e.Position)).ToList();
        Events.Publish(new BlowFellEvent(master, plan.Name, cells, caught.Count > 0));
        foreach (Combatant target in caught)
        {
            DealDamage(master, target, plan.Damage);
            if (IsOver)
            {
                return true;
            }
        }

        foreach (HexCoord cell in cells.Where(c => plan.Ground != GroundKind.Rubble || Sown(c, 2)))
        {
            Lay(cell, plan.Ground);
        }

        return caught.Count > 0;
    }

    /// <summary>La salle change pour de bon : une case libre sur trois.</summary>
    private void ChangeRoom(GroundKind kind)
    {
        foreach (HexCoord cell in Arena.Coords.Where(c => Sown(c, 3) && !IsOccupied(c)).OrderBy(c => c.Q).ThenBy(c => c.R).ToList())
        {
            Lay(cell, kind);
        }
    }

    // Une case sur « one », toujours les mêmes : réparties sans dessin visible, et sans hasard à partager.
    private static bool Sown(HexCoord cell, int one) => (((cell.Q * 5) + (cell.R * 11) + (cell.Q * cell.R)) % one + one) % one == 0;

    /// <summary>Un maître met le feu à la pierre s'il le veut : l'huile, la braise ou les gravats viennent avec lui.</summary>
    private void Lay(HexCoord cell, GroundKind kind)
    {
        if (kind is GroundKind.Fire or GroundKind.Rubble)
        {
            if (CanStand(cell) && Ground.KindAt(cell) is GroundKind.None or GroundKind.Web or GroundKind.Bramble)
            {
                SetGround(cell, kind, kind == GroundKind.Fire ? Rules.FireRounds : int.MaxValue);
            }

            return;
        }

        ChangeGround(cell, kind);
    }

    private void CopyMaster(CombatSession original)
    {
        MasterEnraged = original.MasterEnraged;
        _masterTurns = original._masterTurns;
        _blow = original._blow;
    }
}
