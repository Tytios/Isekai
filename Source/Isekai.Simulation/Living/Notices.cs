using System;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Living;

/// <summary>Les annonces que la guilde tire des ennuis du monde : texte, rang, prime.</summary>
public static class Notices
{
    /// <summary>Une espèce déborde. Plus il y en a, plus il faut en abattre, et plus la prime monte.</summary>
    public static QuestDefinition Cull(Herd herd, Wilds wilds)
    {
        Territory land = herd.Land;
        int excess = wilds.Excess(herd);
        int count = Math.Clamp(excess, 2, 6);
        double crowding = herd.Population / (double)wilds.Capacity(land);
        return new QuestDefinition(
            LivingWorld.CullPrefix + land.Species,
            land.Stray ? $"{land.Plural} : ils sont dehors" : $"{land.Plural} : ils débordent",
            land.Stray ? $"Ils sont {herd.Population}, sortis d'en bas, et personne ne les attendait. Ils ne sont pas chez eux ici. Aidez-les à le comprendre." : $"On en compte {herd.Population} là où il en vivait {wilds.Capacity(land)}. Ils n'ont plus de quoi manger chez eux, alors ils sortent. Faites de la place, avant qu'ils ne prennent la vôtre.",
            QuestKind.Hunt,
            land.Species,
            count,
            MonsterRanks.HunterFor(MonsterRanks.OfLevel(land.Level)),
            Math.Max(4, (int)Math.Round(count * MonsterRanks.Bounty(land.Level) * (1.0 + (crowding / 2)))),
            count * (3 + land.Level),
            2 + count,
            0);
    }

    /// <summary>Un donjon se remplit : il suffit d'y vider deux salles pour que les autres respirent.</summary>
    public static QuestDefinition Delve(Delve land, Depths depths)
    {
        int outside = depths.Outside(land);
        int count = Math.Min(2, land.Rooms);
        string text = outside > 0
            ? $"Ils n'ont plus la place en bas, alors ils sont montés. On en a compté {outside} dehors. Descendez, faites du vide, et fermez en partant. Il n'y a pas de porte. Débrouillez-vous."
            : "On entend du bruit sous la terre, et de plus en plus. S'ils continuent à arriver, ils finiront par sortir. Deux salles vidées suffiraient à calmer tout le monde.";
        return new QuestDefinition(
            LivingWorld.DelvePrefix + land.Id,
            outside > 0 ? $"{land.Name} : ils sortent" : $"{land.Name} : trop de monde en bas",
            text,
            QuestKind.Delve,
            land.Id,
            count,
            MonsterRanks.HunterFor(MonsterRanks.OfLevel(land.Level)),
            Math.Max(8, count * land.Crowd * MonsterRanks.Bounty(land.Level) * (outside > 0 ? 3 : 2)),
            count * land.Crowd * (3 + land.Level),
            8,
            0);
    }

    /// <summary>Ce qu'on raconte d'un donjon qui déborde, ou qu'on croyait vide.</summary>
    public static string Tell(DepthEvent e) => e.Out == 0
        ? $"{e.Land.Name} : on disait que c'était vide. Il y a de nouveau de la lumière en bas."
        : $"{e.Land.Name} : ils étaient trop, en bas. Il en est sorti {e.Out}. Ils n'ont pas l'air de savoir où aller. C'est ça le pire.";

    /// <summary>Un alpha qui a fait des victimes. S'il garde l'arme de quelqu'un, c'est écrit.</summary>
    public static QuestDefinition Alpha(Herd herd, VeteranRecord alpha, Wilds wilds)
    {
        int level = wilds.LevelOf(herd);
        string spoil = alpha.Spoil is { } taken
            ? $" Il traîne encore une arme qui était à {taken.Party}. La guilde aimerait la revoir ; eux aussi, sans doute."
            : string.Empty;
        return new QuestDefinition(
            LivingWorld.AlphaPrefix + herd.Land.Id,
            $"Un alpha chez les {Lower(herd.Land.Plural)}",
            $"Niveau {level}, à peu près : celui qui a mesuré n'est pas resté longtemps. Dernière victime connue : {alpha.LastVictim}.{spoil}",
            QuestKind.Alpha,
            herd.Land.Id,
            1,
            MonsterRanks.HunterFor(MonsterRanks.OfLevel(level)),
            15 + (MonsterRanks.Bounty(level) * 5),
            20 + (level * 8),
            6 + level,
            0);
    }

    /// <summary>Un village manque de quelque chose : celui qui s'en sert signe l'annonce.</summary>
    public static QuestDefinition Need(Township town, Good good, double normal, double scarcity)
    {
        int count = Math.Clamp((int)Math.Ceiling(normal - town.Market.Exact(good.Id)), 2, 8);
        string who = town.UserOf(good.Id)?.Who ?? "Le marchand";
        string text = town.UserOf(good.Id) is not null
            ? $"« J'ai les outils, les bras et la commande. Il me manque {Lower(good.Name)}. J'en veux {count}, et je paie mieux que l'étal. » Signé : {who}."
            : $"« Plus un seul en réserve : {Lower(good.Name)}. J'en prends {count}, au-dessus du cours, sans discuter la provenance. » Signé : {who}.";
        return new QuestDefinition(
            $"{LivingWorld.NeedPrefix}{town.Plan.Id}_{good.Id}",
            $"{who} cherche : {Lower(good.Name)}",
            text,
            QuestKind.Gather,
            good.Id,
            count,
            AdventurerRank.F,
            // Toujours mieux que de les vendre au comptoir d'en face.
            Math.Max(3, (int)Math.Ceiling(good.Price * town.Market.Factor(good.Id) * count * 1.3)),
            count * 3,
            2,
            0);
    }

    public static QuestDefinition Lair(BanditCamp camp) => new(
        camp.QuestId,
        "Un repaire de bandits",
        $"Ils sont une {(camp.Strength >= 6 ? "bonne dizaine, chef compris" : "demi-douzaine, chef compris")}, sous terre, pas loin de la route. On ne demande pas des prisonniers. Ce qu'ils ont volé et que personne ne réclame est à toi.",
        QuestKind.Raid,
        camp.QuestId,
        1,
        camp.Strength >= 6 ? AdventurerRank.C : AdventurerRank.D,
        60 + (camp.Strength * 22),
        60 + (camp.Strength * 14),
        12 + (camp.Strength * 2),
        0);

    public static QuestDefinition Escort(Journey trip, string peddler, string destination, double danger) => new(
        trip.EscortId,
        $"Escorter {peddler}",
        $"« Je pars pour {destination} avec tout ce que je possède dans une carriole. La route n'est pas sûre. Il y a une place à côté de moi, et à manger. » Rendez-vous au portail du village.",
        QuestKind.Escort,
        trip.EscortId,
        1,
        danger >= 0.5 ? AdventurerRank.C : AdventurerRank.D,
        50 + (int)(danger * 160),
        50 + (int)(danger * 120),
        10 + (int)(danger * 12),
        0);

    private static string Lower(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];
}
