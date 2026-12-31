using System.Collections.Generic;
using System.Linq;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le carnet de collection (§11.17) : bêtes, poissons, plantes et pierres. Il se remplit tout seul, en jouant ; une page
/// pleine se montre à la mère du héros, qui les dessine. Rien ne le signale à l'écran : c'est écrit sur la page.
/// </summary>
public partial class WorldController
{
    /// <summary>Celle qui dessine les pages.</summary>
    private const string PageKeeper = "ysane";

    private CollectionSave _collection = new();

    private bool HasFound(CollectionKind kind, string id) => kind switch
    {
        CollectionKind.Beasts => _bestiary.Kills(id) > 0,
        CollectionKind.Fish => _fishLog.Best.ContainsKey(id),
        _ => _collection.Found.ContainsKey(id),
    };

    private IEnumerable<CollectionPageResource> PagesToShow
        => Catalog.Collection.Where(p => Collection.ToShow(new[] { p.ToPage(Catalog.Monsters) }, _collection, id => HasFound(p.Kind, id)).Any());

    /// <summary>Une partie d'avant le carnet : ce qu'on a déjà dans le sac compte.</summary>
    private CollectionSave OldFinds()
        => Catalog.Gathering.Select(g => g.ItemId).Distinct().Aggregate(new CollectionSave(), (save, item) => Collection.Find(save, item, _inventory.Count(item)));

    private IEnumerable<MenuChoice> PageChoices(Villager villager)
    {
        if (villager.Data.Id != PageKeeper)
        {
            yield break;
        }

        // Rien à montrer : elle n'en parle pas. Le bestiaire dit à qui porter une page pleine.
        if (PagesToShow.FirstOrDefault() is { } page)
        {
            yield return new MenuChoice("COLLECTION", () => ShowPage(page), true, $"Lui montrer une page remplie : {page.Title}.");
        }
    }

    private string ShowPage(CollectionPageResource page)
    {
        _collection = Collection.Reward(_collection, page.Id);
        _purse.Earn(page.Copper);
        foreach ((string item, int count) in page.Gifts)
        {
            _inventory.Add(item, count);
        }

        Game.Instance.Audio.Play(Sfx.PaperTouch);
        Note(NoteKind.Deed, $"Page de collection : {page.Title}");
        RefreshExplorationHud();
        SaveNow();
        string gains = string.Join(", ", page.Gifts.Select(g => GameTranslation.Say($"{ItemName(g.Key)} ×{g.Value}")).Prepend($"+{Coins.Text(page.Copper)}"));
        return $"« {page.Words} »\n\n{gains}";
    }

    private CollectionFacts CollectionFacts()
        => new(_bestiary, Species.ToList(), Catalog.Collection, Catalog.Monsters, Catalog.Fish, Catalog.Gathering, _itemsById, _fishLog, _collection, HasFound);
}
