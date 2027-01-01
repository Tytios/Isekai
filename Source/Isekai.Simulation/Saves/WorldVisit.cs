using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.Saves;

/// <summary>Ce qu'un monde retient d'un ami de passage. C'est rangé avec ce monde : il retrouve tout à sa prochaine visite.</summary>
public sealed record VisitorSave
{
    /// <summary>Nom de son personnage à sa dernière visite.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Ce qu'il a vu de ce monde (<see cref="World.CellRuns"/>).</summary>
    public List<string> Explored { get; init; } = new();

    /// <summary>Comment chaque village le voit, et ce qu'il y a vendu.</summary>
    public Dictionary<string, VillageSave> Villages { get; init; } = new();

    /// <summary>Humeur des compagnies envers lui.</summary>
    public Dictionary<string, int> PartyMoods { get; init; } = new();

    /// <summary>Ses exploits dans ce monde-ci.</summary>
    public ChronicleSave Chronicle { get; init; } = new();

    /// <summary>Quêtes prises dans ce monde, et date de retour de celles qu'il a rendues.</summary>
    public List<QuestProgressSave> Active { get; init; } = new();

    public Dictionary<string, double> RenewAt { get; init; } = new();

    /// <summary>Ce qu'il a récolté : chacun sa récolte, personne ne vide les buissons de l'autre.</summary>
    public Dictionary<string, double> Gathered { get; init; } = new();

    /// <summary>Les sanctuaires où il a veillé, et quel jour.</summary>
    public Dictionary<string, int> ShrineDays { get; init; } = new();

    /// <summary>Grands repères dont on a atteint le sommet (« q,r »).</summary>
    public List<string> Climbed { get; init; } = new();

    /// <summary>Coffres des sommets déjà ouverts, avec ce qu'on y a laissé.</summary>
    public List<LootHeap> SummitHeaps { get; init; } = new();
}

/// <summary>
/// Le personnage et le monde sont deux choses (demande de l'auteur du 25/12/2026) : rejoindre un ami, c'est entrer dans
/// <b>son</b> monde avec <b>son propre</b> personnage, et en repartir avec tout ce que ce personnage a gagné.
/// </summary>
/// <remarks>
/// <para>
/// Au personnage : <see cref="HeroSave"/> (niveau, cartes, équipement, sac, bourse, métiers, magie, cheval…), ses points
/// de rang, son bestiaire et les armes d'alpha qu'il porte encore. Tout le reste est au monde.
/// </para>
/// <para>
/// Les deux restent dans un même fichier : écrits ensemble, ils ne peuvent pas se contredire après une coupure (un objet
/// à la fois vendu et dans le sac). Pendant une visite, seul le personnage y est mis à jour (<see cref="Return"/>).
/// </para>
/// </remarks>
public static class WorldVisit
{
    /// <summary>Le monde tel qu'on le montre à un ami : sans le personnage de celui qui héberge, ni ce qui n'est qu'à lui.</summary>
    public static SaveGame Show(SaveGame host) => new()
    {
        Name = host.Name,
        World = host.World with
        {
            Bestiary = new(),
            Spoils = new(),
            // Une bête se débite une fois, un noyau se paie une fois : c'est l'affaire de celui qui les a eus.
            Carcasses = new(),
            Cores = new(),
            Lapsed = new(),
            Hunt = null,
            LastHunt = null,
            Encounters = new(),
            Stories = new(),
            PartyMoods = new(),
            Chronicle = new(),
            Gathered = new(),
            ShrineDays = new(),
            Climbed = new(),
            SummitHeaps = new(),
            Visitors = new(),
            Villages = host.World.Villages.ToDictionary(v => v.Key, v => v.Value with { Visited = false, Standing = 0, DiceDay = -1, DiceGames = 0 }),
        },
        Guild = host.Guild with { RankPoints = 0, RankQuests = 0, Rank = null, Exam = null, Active = new(), RenewAt = new(), Posted = host.Guild.Posted.Where(q => q.Kind != QuestKind.Escort).ToList() },
    };

    /// <summary>La partie à charger chez l'ami : mon personnage, son monde, et ce que ce monde se rappelle de moi.</summary>
    /// <param name="home">Ma partie.</param>
    /// <param name="world">Son monde (<see cref="Show"/>).</param>
    /// <param name="memory">Ma dernière visite (<c>null</c> : la première).</param>
    /// <param name="at">Où j'arrive.</param>
    public static SaveGame Enter(SaveGame home, SaveGame world, VisitorSave? memory, HexCoord at)
    {
        VisitorSave past = memory ?? new VisitorSave();
        return world with
        {
            // Sans date : ce monde-là n'a pas dormi en m'attendant.
            SavedAtUtc = default,
            Hero = Rebase(home.Hero, home.World.PlaySeconds, world.World.PlaySeconds) with { CellQ = at.Q, CellR = at.R },
            World = world.World with
            {
                Bestiary = home.World.Bestiary,
                Spoils = home.World.Spoils,
                // L'ami montre sa carte ; on y ajoute ce qu'on avait vu soi-même.
                Explored = World.CellRuns.Encode(World.CellRuns.Decode(world.World.Explored).Concat(World.CellRuns.Decode(past.Explored)).ToHashSet()),
                PartyMoods = past.PartyMoods,
                Chronicle = past.Chronicle,
                Gathered = past.Gathered,
                ShrineDays = past.ShrineDays,
                Climbed = past.Climbed,
                SummitHeaps = past.SummitHeaps,
                Villages = world.World.Villages.ToDictionary(v => v.Key, v => past.Villages.TryGetValue(v.Key, out VillageSave? mine)
                    ? mine with { Known = mine.Known || v.Value.Known, Board = v.Value.Board }
                    : v.Value),
            },
            Guild = world.Guild with { RankPoints = home.Guild.RankPoints, RankQuests = home.Guild.RankQuests, Rank = home.Guild.Rank, Active = past.Active, RenewAt = past.RenewAt },
        };
    }

    /// <summary>
    /// Ma partie après la visite (ou pendant, à chaque sauvegarde) : mon personnage a changé, mon monde l'attend où il
    /// l'avait laissé, tel quel.
    /// </summary>
    /// <param name="home">Ma partie avant de partir.</param>
    /// <param name="played">La partie en cours chez l'ami.</param>
    public static SaveGame Return(SaveGame home, SaveGame played) => home with
    {
        Hero = Rebase(played.Hero, played.World.PlaySeconds, home.World.PlaySeconds) with { CellQ = home.Hero.CellQ, CellR = home.Hero.CellR },
        World = home.World with { Bestiary = played.World.Bestiary, Spoils = played.World.Spoils },
        Guild = home.Guild with { RankPoints = played.Guild.RankPoints, RankQuests = played.Guild.RankQuests, Rank = played.Guild.Rank },
    };

    /// <summary>Ce que le monde de l'ami doit retenir de moi.</summary>
    public static VisitorSave Remember(SaveGame played, string name) => new()
    {
        Name = name,
        Explored = played.World.Explored,
        Villages = played.World.Villages.ToDictionary(v => v.Key, v => v.Value with { Board = null }),
        PartyMoods = played.World.PartyMoods,
        Chronicle = played.World.Chronicle,
        Active = played.Guild.Active,
        RenewAt = played.Guild.RenewAt,
        Gathered = played.World.Gathered,
        ShrineDays = played.World.ShrineDays,
        Climbed = played.World.Climbed,
        SummitHeaps = played.World.SummitHeaps,
    };

    /// <summary>Chaque monde a son horloge : ce qui dure (repas, bénédictions, bandage, séances du jour) garde le même temps restant.</summary>
    private static HeroSave Rebase(HeroSave hero, double from, double to)
    {
        double shift = to - from;
        return hero with
        {
            Meal = hero.Meal is { } meal ? meal with { Until = meal.Until + shift } : null,
            Blessings = hero.Blessings.Select(b => b with { Until = b.Until + shift, Day = b.Day + DayClock.Day(to) - DayClock.Day(from) }).ToList(),
            Hands = hero.Hands is { } hands ? hands with { SootAt = hands.SootAt + shift, BandageUntil = hands.BandageUntil + shift } : null,
            Magic = hero.Magic is { } magic ? magic with { Day = magic.Day + DayClock.Day(to) - DayClock.Day(from) } : null,
        };
    }
}
