using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.World;

/// <summary>
/// Les trophées du héros, chez ses parents (notes de conception §10.12) : les têtes des bêtes qui comptaient au mur,
/// un souvenir de chaque donjon vidé sur l'étagère. On ne ramasse rien : on les trouve là en rentrant.
/// </summary>
public partial class WorldController
{
    private const string TrophyNode = "Trophy";

    private TrophyRoom _trophies = new();

    /// <summary>Une bête qui méritait qu'on s'en souvienne est tombée.</summary>
    private void HangTrophy(MonsterResource species, string name, int level)
    {
        if (_trophies.Hang(new Trophy(species.Id, name, level, Today)))
        {
            Log.Info(LogCategory, $"Trophée : {name}, niveau {level}.");
        }
    }

    private void KeepMemento(DungeonSite site) => _trophies.Keep(new Trophy(site.Data.Id, site.Data.Name, site.Data.Level, Today));

    /// <summary>Une partie d'avant les trophées : les donjons déjà vidés ont laissé leur souvenir.</summary>
    private void RecallMementos()
    {
        foreach (DungeonSite site in _dungeonSites.Where(s => _living?.Depths.StateOf(s.Data.Id).Looted == true))
        {
            KeepMemento(site);
        }
    }

    /// <summary>Accroche ce qu'on a rapporté, chaque fois qu'on rentre.</summary>
    private void DressHome(HouseView house)
    {
        // Chaque crochet est sur son mur : il s'efface avec lui.
        List<Node3D> hooks = house.FindChildren("Head*", nameof(Marker3D), true, false).Concat(house.FindChildren("Memento?", nameof(Marker3D), true, false)).OfType<Node3D>().OrderBy(h => h.Name.ToString(), System.StringComparer.Ordinal).ToList();
        foreach (Node3D hook in hooks)
        {
            hook.GetNodeOrNull(TrophyNode)?.Free();
        }

        IReadOnlyList<Trophy> heads = _trophies.Heads;
        foreach ((Node3D hook, int rank) in hooks.Where(h => !h.HasMeta("dungeon")).Select((h, i) => (h, i)))
        {
            if (rank < heads.Count)
            {
                Set(hook, Species.FirstOrDefault(s => s.Id == heads[rank].Id)?.Trophy ?? Catalog.DefaultTrophy);
            }
        }

        foreach (Node3D hook in hooks.Where(h => h.HasMeta("dungeon")))
        {
            string id = hook.GetMeta("dungeon").AsString();
            if (_trophies.Mementos.Any(m => m.Id == id))
            {
                Set(hook, SiteOf(id)?.Data.Memento);
            }
        }

        static void Set(Node3D hook, PackedScene? model)
        {
            if (model?.Instantiate() is Node3D node)
            {
                node.Name = TrophyNode;
                hook.AddChild(node);
            }
        }
    }

    /// <summary>Ce qu'on lit devant l'étagère et les têtes.</summary>
    private string TrophyText()
    {
        IReadOnlyList<Trophy> heads = _trophies.Heads, mementos = _trophies.Mementos;
        if (heads.Count + mementos.Count == 0)
        {
            return "Une étagère vide, et des clous dans le mur, bien espacés. Ton père a dit que c'était pour les casseroles. Personne n'accroche de casseroles dans une chambre.";
        }

        IEnumerable<string> lines = heads.Take(6).Select(h => $"{h.Name}, niveau {h.Level} · jour {h.Day}").Concat(mementos.Select(m => $"{m.Name} · jour {m.Day}"));
        string mother = heads.Count == 0 ? "Pas un grain de poussière. Ta mère passe le chiffon dessus avant de le passer sur la table."
            : "Sous chaque tête, une étiquette de la main de ta mère. Elle a mis la date, et rien d'autre. L'encre a un peu bavé.";
        return $"{mother}\n\n{string.Join("\n", lines)}{(heads.Count > 6 ? $"\n… et {heads.Count - 6} autre(s) dans la remise : il n'y a plus de place." : string.Empty)}";
    }
}
