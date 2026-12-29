using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// La salle du dépeceur, au fond du hall de la guilde (demande de l'auteur du 28/12/2026) : lui seul débite les plus
/// grosses bêtes, pour une part du butin ou en rachetant tout. À la capitale, le maître sait en plus extraire un noyau
/// sans le briser, et le coucher dans une carte. Rien ne s'envoie : on y va. Règles dans <see cref="Butchery"/> et
/// <see cref="ManaCores"/>.
/// </summary>
public partial class WorldController
{
    private const string KnackeryPlace = "knackery";

    /// <summary>Bêtes marquées dehors et ramenées par la charrette de la guilde ; elles attendent sur sa table.</summary>
    private readonly List<Carcass> _hauled = new();

    /// <summary>La première de ces bêtes, couchée sur la dalle pendant la visite.</summary>
    private UnitView? _onSlab;

    private HouseView? Knackery => _here?.Knackery;

    /// <summary>À la capitale, c'est un maître qui tient la salle.</summary>
    private bool MasterHere => Village?.HasMasterKnacker == true;

    private void PlaceKnackery()
    {
        if (Village!.Knackery?.Instantiate() is HouseView room)
        {
            _here!.Knackery = room;
            PlaceRoom(room, "Knackery", RoomSpacing * (2 + _here.Houses.Count));
        }
    }

    /// <summary>Du hall à la salle : une porte intérieure, on ne repasse pas par la rue.</summary>
    private void EnterKnackery()
    {
        if (Knackery is null || !InGuild)
        {
            return;
        }

        LeaveRoom();
        EnterRoom(Knackery);
        LayOnSlab();
    }

    private void BackToHall()
    {
        ClearSlab();
        LeaveRoom();
        EnterRoom(Hall);
        _heroView.SnapTo(Hall!.PlacePosition(KnackeryPlace));
        _heroView.FaceNow(_heroView.GlobalPosition + Vector3.Left);
        CameraRig.SnapTo(_heroView.GlobalPosition);
    }

    private void LayOnSlab()
    {
        ClearSlab();
        if (Knackery is null || _hauled.FirstOrDefault() is not { } beast || Species.FirstOrDefault(m => m.Id == beast.Species) is not { Visual: { } look } data)
        {
            return;
        }

        _onSlab = UnitView.Create(look, "OnSlab");
        Knackery.AddChild(_onSlab);
        // La table fait trois mètres : au-delà, on n'y voit qu'une bête à sa mesure.
        _onSlab.Scale = Vector3.One * (float)System.Math.Min(1, System.Math.Pow(90 / data.CarcassKilos, 1.0 / 3));
        _onSlab.GlobalPosition = Knackery.PlacePosition("slab");
        _onSlab.LieDead();
    }

    private void ClearSlab()
    {
        _onSlab?.QueueFree();
        _onSlab = null;
    }

    // ───────────────────────────── Les bêtes ─────────────────────────────

    /// <summary>Une bête trop grosse pour le héros, quel que soit son niveau de boucher.</summary>
    private bool TooBigFor(string species) => Butchery.NeedsKnacker(Species.FirstOrDefault(s => s.Id == species)?.CarcassKilos ?? 0);

    private string MarkForKnacker(Carcass carcass)
    {
        if (carcass.Quarters <= 0)
        {
            return "Il n'en reste rien.";
        }

        Butcher(carcass, carcass.Quarters, cut: false);
        _hauled.Add(carcass);
        LearnTrade(Profession.Butcher, CutXp * carcass.Quarters);
        SaveNow();
        return "Un ruban de la guilde à la patte. Leur charrette passera avant toi.";
    }

    private IEnumerable<MenuChoice> KnackerChoices(Villager villager)
    {
        if (villager.Current?.Place != KnackeryPlace)
        {
            yield break;
        }

        int beasts = _hauled.Count;
        int quarters = Quarters().Sum(q => q.Count);
        if (beasts + quarters > 0)
        {
            string what = string.Join(" ET ", new[] { beasts > 0 ? $"{beasts} BÊTE(S)" : string.Empty, quarters > 0 ? $"{quarters} QUARTIER(S)" : string.Empty }.Where(t => t.Length > 0));
            yield return new MenuChoice($"DÉBITER {what}", () => GuildDismantles(sell: false), true, "Tu gardes les parties de valeur. La guilde en prend une sur cinq.");
            yield return new MenuChoice("TOUT VENDRE À LA GUILDE", () => GuildDismantles(sell: true), true, "Payé tout de suite, moins un cinquième. Rien à porter.");
        }

        if (!MasterHere)
        {
            if (Blocks().Count > 0)
            {
                yield return new MenuChoice("ET CE NOYAU ?", () => "« Si je l'ouvre, je le casse. Il n'y a qu'un maître pour ça, à la capitale. Et il s'en vante. »");
            }

            yield break;
        }

        foreach (MenuChoice choice in CoreChoices())
        {
            yield return choice;
        }
    }

    // ───────────────────────────── Les noyaux ─────────────────────────────

    private int FeeFor(string species) => ManaCores.ExtractionFee(SpeciesLevel(species));

    private bool IsGreat(string species) => Species.FirstOrDefault(s => s.Id == species) is { GreatCore: true };

    /// <summary>Noyaux extraits, prêts à graver.</summary>
    private List<(string Species, int Count)> PureCores()
        => _inventory.Items.Select(i => (Species: ManaCores.PureSpeciesOf(i.Key), i.Value)).Where(c => c.Species is not null).Select(c => (c.Species!, c.Value)).ToList();

    private IEnumerable<MenuChoice> CoreChoices()
    {
        List<(string Species, int Count)> raw = Blocks();
        List<(string Species, int Count)> pure = PureCores();
        if (raw.Count > 0)
        {
            int fee = raw.Sum(b => b.Count * FeeFor(b.Species));
            yield return new MenuChoice($"EXTRAIRE {raw.Sum(b => b.Count)} NOYAU(X)  ·  {Coins.Text(fee).ToUpperInvariant()}", ExtractCores, _purse.Copper >= raw.Min(b => FeeFor(b.Species)), "Entier, sans une fêlure. C'est ce qu'il faut pour graver.");
        }

        int price = SalePrice(raw, pure);
        if (price > 0)
        {
            yield return new MenuChoice($"VENDRE MES NOYAUX  ·  {Coins.Text(price).ToUpperInvariant()}", SellCores, true, "Le maître se paie dessus. Les plus grands ne se vendent pas : personne n'a de quoi les payer.");
        }

        if (pure.Any(c => TraitIn(c.Species) is not null) && Engravable().Any())
        {
            yield return new MenuChoice("GRAVER UNE CARTE", () =>
            {
                ChooseCore();
                return null;
            }, true, "Le noyau disparaît, la carte garde un trait de la bête. Une seule fois par carte.");
        }
    }

    private int SalePrice(IEnumerable<(string Species, int Count)> raw, IEnumerable<(string Species, int Count)> pure)
        => raw.Where(b => !IsGreat(b.Species)).Sum(b => b.Count * ManaCores.Payment(SpeciesLevel(b.Species))) + pure.Where(c => !IsGreat(c.Species)).Sum(c => c.Count * ManaCores.Worth(SpeciesLevel(c.Species)));

    /// <summary>Extrait ce que la bourse permet, les moins chers d'abord.</summary>
    private string? ExtractCores()
    {
        var done = new List<string>();
        foreach ((string species, int count) in Blocks().OrderBy(b => FeeFor(b.Species)))
        {
            for (int i = 0; i < count && _purse.TrySpend(FeeFor(species)); i++)
            {
                _inventory.TryRemove(ManaCores.BlockOf(species), 1);
                _inventory.Add(ManaCores.PureOf(species), 1);
                done.Add(MonsterDisplayName(species).ToLowerInvariant());
            }
        }

        if (done.Count == 0)
        {
            return null;
        }

        Game.Instance.Audio.Play(Sfx.Craft);
        AfterCounter();
        return $"« Pas une fêlure. Tenez-le à deux mains, il cherche encore son propriétaire. » ({string.Join(", ", done)})";
    }

    private string? SellCores()
    {
        int price = SalePrice(Blocks(), PureCores());
        if (price == 0)
        {
            return null;
        }

        foreach ((string id, int count) in Blocks().Where(b => !IsGreat(b.Species)).Select(b => (ManaCores.BlockOf(b.Species), b.Count)).Concat(PureCores().Where(c => !IsGreat(c.Species)).Select(c => (ManaCores.PureOf(c.Species), c.Count))))
        {
            _inventory.TryRemove(id, count);
        }

        _purse.Earn(price);
        Game.Instance.Audio.Play(Sfx.Coins);
        AfterCounter();
        return $"« Voilà {Coins.Text(price)}. Quelqu'un, quelque part, va avoir une très belle lampe. »";
    }

    // ───────────────────────────── Graver une carte ─────────────────────────────

    /// <summary>Le trait gravé dans une carte du héros.</summary>
    private CardTraitResource? TraitOf(string cardId) => _progress.Card(cardId).Trait is { } id ? Catalog.CardTraits.FirstOrDefault(t => t.Id == id) : null;

    /// <summary>Le trait que porte le noyau d'une espèce.</summary>
    private CardTraitResource? TraitIn(string species) => Catalog.CardTraits.FirstOrDefault(t => t.Species.Contains(species));

    /// <summary>Les cartes du deck qu'on peut encore graver.</summary>
    private IEnumerable<CardResource> Engravable()
        => _progress.Deck.Where(id => _progress.Card(id).Trait is null)
            .Select(id => _cardsById.GetValueOrDefault(id)).OfType<CardResource>()
            .Where(c => Simulation.Cards.CardTrait.CanHold(c.ToDefinition()));

    private int SpeciesLevel(string species) => Species.FirstOrDefault(s => s.Id == species)?.Level ?? 1;

    /// <summary>Quel noyau coucher dans une carte ? On voit le trait avant de choisir.</summary>
    private void ChooseCore()
        => _choiceMenu.Open("Graver une carte", "« C'est comme un tatouage : on ne revient pas en arrière. Et je tiens l'aiguille à neuf doigts. »", () =>
        {
            var choices = new List<MenuChoice>();
            foreach ((string species, int _) in PureCores())
            {
                if (TraitIn(species) is { } trait)
                {
                    choices.Add(new MenuChoice($"{MonsterDisplayName(species).ToUpperInvariant()}  ·  {trait.Name.ToUpperInvariant()}", () =>
                    {
                        ChooseCard(species, trait);
                        return null;
                    }, true, trait.Text));
                }
            }

            choices.Add(new MenuChoice("PAS AUJOURD'HUI", () =>
            {
                _choiceMenu.Close();
                return null;
            }));
            return choices;
        }, "banner_village", aside: true);

    private void ChooseCard(string species, CardTraitResource trait)
        => _choiceMenu.Open(trait.Name, $"{trait.Text}\nDans quelle carte de ton deck ?", () =>
        {
            var choices = Engravable().Select(card => new MenuChoice(card.Name.ToUpperInvariant(), () => Engrave(species, card.Id), _inventory.Count(ManaCores.PureOf(species)) > 0, card.Describe(_progress.Card(card.Id).Level).Replace('\n', ' '))).ToList();
            choices.Add(new MenuChoice("CHOISIR UN AUTRE NOYAU", () =>
            {
                ChooseCore();
                return null;
            }));
            return choices;
        }, "banner_village", aside: true);

    private string? Engrave(string species, string cardId)
    {
        if (_inventory.Count(ManaCores.PureOf(species)) == 0 || TraitIn(species) is not { } trait || Engravable().All(c => c.Id != cardId) || !_progress.TryEngrave(cardId, trait.Id))
        {
            return null;
        }

        _inventory.TryRemove(ManaCores.PureOf(species), 1);
        Game.Instance.Audio.PlayUi(UiSound.Victory);
        AfterCounter();
        return $"« {CardName(cardId)} : {trait.Name.ToLowerInvariant()}. Posez la main dessus. C'est tiède, n'est-ce pas ? »";
    }

    /// <summary>
    /// Une ancienne partie avait des noyaux en route pour la capitale : plus rien ne s'envoie, tout revient. Une carte
    /// déjà payée est gravée (même si elle a évolué depuis) ; les autres noyaux reviennent extraits.
    /// </summary>
    private void ReturnShipments(IEnumerable<CoreShipment> shipments)
    {
        foreach (CoreShipment core in shipments)
        {
            string? card = core.CardId is { } id ? _cardsById.GetValueOrDefault(id)?.WithEvolutions().Select(c => c.Id).FirstOrDefault(_progress.Collection.Contains) : null;
            if (card is null || TraitIn(core.Species) is not { } trait || !_progress.TryEngrave(card, trait.Id))
            {
                _inventory.Add(ManaCores.PureOf(core.Species), 1);
            }
        }
    }
}
