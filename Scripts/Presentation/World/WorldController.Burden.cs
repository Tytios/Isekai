using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le poids du sac, les grosses bêtes qu'on débite, et le cheval qui porte le tout (demande de l'auteur du
/// 24/12/2026). Les règles sont dans <see cref="Burden"/> et <see cref="Butchery"/>.
/// </summary>
public partial class WorldController
{
    /// <summary>Au bout d'une journée, les corbeaux ont fini le travail.</summary>
    private const double CarcassSeconds = DayClock.DayLengthSeconds;

    private const int CutXp = 2;
    private const int DismantleXp = 4;

    private readonly List<Carcass> _carcasses = new();
    private readonly Dictionary<Carcass, UnitView> _carcassViews = new();

    /// <summary>Charge du sac (1 : plein), recalculée à chaque image par <see cref="TickSprint"/>.</summary>
    private double _load;
    private double _crushedToldAt;

    /// <summary>Le héros possède un cheval.</summary>
    private bool _ownsHorse;

    /// <summary>Et il est dessus.</summary>
    private bool _riding;
    private UnitView? _horse;

    // ───────────────────────────── Poids ─────────────────────────────

    private double SackKilos => _inventory.Items.Sum(i => (_itemsById.GetValueOrDefault(i.Key)?.Weight ?? 0.5) * i.Value);

    /// <summary>Les sacoches comptent dès qu'on a le cheval : il attend à l'écurie, ou il suit.</summary>
    private double SackCapacity => Burden.Capacity(_progress.Level, _ownsHorse ? Catalog.Living?.SaddleKilos ?? 0 : 0);

    private string BurdenText => $"SAC {SackKilos:0.#} / {SackCapacity:0} KG  ·  {Burden.Describe(SackKilos / SackCapacity).ToUpperInvariant()}";

    private void FeelBurden()
    {
        bool wasHeavy = _load > 1;
        double before = Burden.Speed(_load);
        _load = SackKilos / SackCapacity;
        _breath.Mount = _riding ? Catalog.Living?.HorseBreath ?? 1f : 1f;
        if (wasHeavy != _load > 1 || (before > 0) != (Burden.Speed(_load) > 0))
        {
            RefreshExplorationHud();
        }

        bool tries = Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack) != Vector2.Zero || _heroRoute.Count > 0;
        if (tries && _load >= Burden.Crushed && _time >= _crushedToldAt && _combat is null && !MenuOpen)
        {
            _crushedToldAt = _time + 6;
            _toasts.Show(null, $"Trop lourd : jette quelque chose ({InputActions.KeyOf(InputActions.Bag)})", Inks.Ember);
        }
    }

    double IBagHost.WeightOf(string itemId) => _itemsById.GetValueOrDefault(itemId)?.Weight ?? 0.5;

    string? IBagHost.DropItem(string itemId, int count, int pile)
    {
        int dropped = System.Math.Min(count, _inventory.Count(itemId));
        _bagLayout.Piles(_inventory);
        if (!_inventory.TryRemove(itemId, dropped))
        {
            return null;
        }

        _bagLayout.TakeFrom(pile, dropped);
        if (_inventory.Count(itemId) == 0)
        {
            _outfit.DetachAll(itemId);
        }

        SaveNow();
        return $"Laissé sur place : {ItemName(itemId)} ×{dropped}.";
    }

    // ───────────────────────────── Débiter ─────────────────────────────

    /// <summary>Un quartier par espèce qu'on peut débiter : des objets comme les autres, tirés du bestiaire.</summary>
    private void SetUpQuarters()
    {
        foreach (MonsterResource beast in Species.Where(HasCore))
        {
            string id = ManaCores.BlockOf(beast.Id);
            _itemsById[id] = new ItemResource
            {
                Id = id,
                Name = $"Noyau captif : {beast.Name.ToLowerInvariant()}",
                Description = "Un noyau de monstre, encore pris dans l'os. Un coup de lame de travers et il n'en reste que des éclats : seuls les dépeceurs de la capitale savent le sortir. Un comptoir de la guilde l'enverra.",
                Icon = _itemsById.GetValueOrDefault("mana_heart")?.Icon,
                Weight = (float)ManaCores.BlockKilos,
            };
        }

        foreach (MonsterResource beast in Species.Where(m => m.CarcassKilos > 0))
        {
            string id = Butchery.QuarterOf(beast.Id);
            _itemsById[id] = new ItemResource
            {
                Id = id,
                Name = $"Quartier : {beast.Name.ToLowerInvariant()}",
                Description = "Débité à la hâte. La guilde le démantèle proprement et garde un cinquième ; un bon boucher s'en passe.",
                Icon = Catalog.Living?.CarcassIcon,
                Weight = (float)Butchery.QuarterWeight(beast.CarcassKilos),
            };
        }
    }

    /// <summary>Les grosses bêtes tuées restent où elles sont tombées.</summary>
    private void LeaveCarcasses(CombatSession session, IReadOnlyDictionary<Combatant, WorldMonster> foes)
    {
        if (session.Outcome == CombatOutcome.Defeat || InDen)
        {
            return;
        }

        List<HexCoord> free = _heroCell.Neighbors().Prepend(_heroCell).Where(c => IsLand(c) && _carcasses.All(d => new HexCoord(d.Q, d.R) != c)).ToList();
        foreach (WorldMonster beast in foes.Where(f => !f.Key.IsAlive && !f.Key.HasFled && f.Value.Data.CarcassKilos > 0).Select(f => f.Value).Take(free.Count))
        {
            HexCoord cell = free[0];
            free.RemoveAt(0);
            _carcasses.Add(new Carcass(beast.Data.Id, cell.Q, cell.R, Butchery.Quarters(beast.Data.CarcassKilos), PlaySeconds));
        }
    }

    /// <summary>Montre les bêtes mortes autour du héros, et oublie les vieilles.</summary>
    private void RefreshCarcasses()
    {
        _carcasses.RemoveAll(c => c.Quarters <= 0 || c.At + CarcassSeconds <= PlaySeconds);
        foreach (Carcass gone in _carcassViews.Keys.Where(c => !_carcasses.Contains(c)).ToList())
        {
            _carcassViews[gone].QueueFree();
            _carcassViews.Remove(gone);
        }

        foreach (Carcass carcass in _carcasses)
        {
            var cell = new HexCoord(carcass.Q, carcass.R);
            if (!_carcassViews.TryGetValue(carcass, out UnitView? view))
            {
                if (!_map.Contains(cell) || Species.FirstOrDefault(m => m.Id == carcass.Species)?.Visual is not { } look)
                {
                    continue;
                }

                view = UnitView.Create(look, $"Carcass_{carcass.Species}");
                AddChild(view);
                // Un peu à côté du centre : le héros s'y tient déjà.
                view.GlobalPosition = Grid.SetDown(Grid.CellToWorld(cell) + new Vector3(1.9f, 0f, 1.2f), footprint: 1.2f, reach: 2.5f);
                view.LieDead();
                _carcassViews[carcass] = view;
            }

            view.Visible = _combat is null && !InDen && _fog.IsVisible(cell);
        }
    }

    private Offer? CarcassOffer(Vector3 hero)
        => _carcassViews.Where(c => c.Value.Visible && Flat2(c.Value.GlobalPosition - hero).Length() <= TalkReach).OrderBy(c => Flat2(c.Value.GlobalPosition - hero).Length()).FirstOrDefault() is { Key: { } carcass, Value: { } view }
            ? new Offer($"débiter : {MonsterDisplayName(carcass.Species).ToLowerInvariant()}", () => OpenCarcass(carcass), ContourKind.Collect, view) { Hold = 0f }
            : null;

    private void OpenCarcass(Carcass carcass)
    {
        StopWalking();
        _heroView.FaceTowards(_carcassViews[carcass].GlobalPosition);
        double each = _itemsById[Butchery.QuarterOf(carcass.Species)].Weight;
        Carcass Now() => _carcasses.FirstOrDefault(c => c.Q == carcass.Q && c.R == carcass.R) ?? carcass with { Quarters = 0 };
        _choiceMenu.Open(MonsterDisplayName(carcass.Species), $"{carcass.Quarters} quartier(s) de {each:0.#} kg. {BurdenText}", () =>
        {
            Carcass now = Now();
            string After(int n) => $"Le sac serait : {Burden.Describe((SackKilos + (n * each)) / SackCapacity)}.";
            double alone = Butchery.YieldAlone(_crafts.Level(Profession.Butcher));
            return new List<MenuChoice>
            {
                new("PRENDRE UN QUARTIER", () => TakeQuarters(Now(), 1), now.Quarters > 0, After(1)),
                new($"TOUT PRENDRE  ·  {now.Quarters * each:0} KG", () => TakeQuarters(Now(), Now().Quarters), now.Quarters > 1, After(now.Quarters)),
                new("DÉMANTELER SUR PLACE", () => DismantleHere(Now()), now.Quarters > 0 && alone > 0, alone > 0 ? $"Tu en tires {alone * 100:0} % de ce qu'en ferait la guilde, et rien à porter." : $"Il faut être boucher de niveau {Butchery.AloneLevel}."),
            };
        });
    }

    private void Butcher(Carcass carcass, int quarters)
    {
        _carcasses.Remove(carcass);
        _carcassViews.Remove(carcass, out UnitView? view);
        Carcass left = carcass with { Quarters = carcass.Quarters - quarters };
        if (left.Quarters > 0)
        {
            _carcasses.Add(left);
            _carcassViews[left] = view!;
        }
        else
        {
            view?.QueueFree();
        }

        _ = _heroView.PlayAction("Gather");
        Game.Instance.Audio.Play(Sfx.HitDagger, -3f);
        _marks.Soil(0.12, PlaySeconds);
    }

    private string TakeQuarters(Carcass carcass, int count)
    {
        if (count <= 0)
        {
            return "Il n'en reste rien.";
        }

        Butcher(carcass, count);
        _inventory.Add(Butchery.QuarterOf(carcass.Species), count);
        LearnTrade(Profession.Butcher, CutXp * count);
        SaveNow();
        return $"{count} quartier(s) sur le dos. {BurdenText}";
    }

    private string DismantleHere(Carcass carcass)
    {
        if (carcass.Quarters <= 0)
        {
            return "Il n'en reste rien.";
        }

        Butcher(carcass, carcass.Quarters);
        return Dismantled(carcass.Species, carcass.Quarters, Butchery.YieldAlone(_crafts.Level(Profession.Butcher)));
    }

    /// <summary>Ce que le héros tire de ses propres mains.</summary>
    private string Dismantled(string species, int quarters, double yield)
    {
        SortedDictionary<string, int> parts = Butchery.Dismantle(LootTable(species), quarters, yield, new SeededRandom(_talkRandom.Next(0, int.MaxValue)));
        foreach ((string id, int count) in parts)
        {
            _inventory.Add(id, count);
        }

        LearnTrade(Profession.Butcher, DismantleXp * quarters);
        SaveNow();
        return parts.Count == 0 ? "Tout est gâché. Ça arrive, au début." : $"Tu en tires : {PartsText(parts)}.";
    }

    private IEnumerable<LootDrop> LootTable(string species) => _lootDrops.Where(d => d.MonsterId == species);

    private string PartsText(IEnumerable<KeyValuePair<string, int>> parts) => string.Join(", ", parts.Select(p => $"{ItemName(p.Key)} ×{p.Value}"));

    private void LearnTrade(Profession profession, int xp)
    {
        bool up = _crafts.Gain(profession, xp);
        AnnounceXp(profession, xp);
        AnnounceTrade(profession, up);
    }

    /// <summary>Un quartier dans le sac, démantelé loin de la bête (depuis la fenêtre du sac).</summary>
    string? IBagHost.Dismantle(string itemId)
        => Butchery.SpeciesOf(itemId) is { } species && Butchery.YieldAlone(_crafts.Level(Profession.Butcher)) is > 0 and var yield && _inventory.TryRemove(itemId, 1)
            ? Dismantled(species, 1, yield)
            : null;

    bool IBagHost.CanDismantle => Butchery.YieldAlone(_crafts.Level(Profession.Butcher)) > 0;

    // ───────────────────────────── Au comptoir ─────────────────────────────

    private List<(string Species, int Count)> Quarters()
        => _inventory.Items.Select(i => (Species: Butchery.SpeciesOf(i.Key), i.Value)).Where(q => q.Species is not null).Select(q => (q.Species!, q.Value)).ToList();

    private IEnumerable<MenuChoice> ButcherChoices()
    {
        int count = Quarters().Sum(q => q.Count);
        if (count == 0)
        {
            yield break;
        }

        yield return new MenuChoice($"FAIRE DÉMANTELER {count} QUARTIER(S)", () => GuildDismantles(sell: false), true, "La guilde travaille finement, et garde un morceau sur cinq.");
        yield return new MenuChoice($"LEUR VENDRE {count} QUARTIER(S)", () => GuildDismantles(sell: true), true, "Payé tout de suite au prix du marché, moins un cinquième. Rien à porter.");
    }

    private string GuildDismantles(bool sell)
    {
        var random = new SeededRandom(_talkRandom.Next(0, int.MaxValue));
        var parts = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        int quarters = 0;
        foreach ((string species, int count) in Quarters())
        {
            _inventory.TryRemove(Butchery.QuarterOf(species), count);
            quarters += count;
            foreach ((string id, int n) in Butchery.Dismantle(LootTable(species), count, 1, random))
            {
                parts[id] = parts.GetValueOrDefault(id) + n;
            }
        }

        LearnTrade(Profession.Butcher, quarters);
        Game.Instance.Audio.Play(Sfx.Chop, -4f);
        string text;
        if (sell)
        {
            int value = 0;
            foreach ((string id, int n) in parts)
            {
                value += Market.SaleValue(id, _itemsById[id].Price, n);
                Market.Flow(id, n);
            }

            int paid = System.Math.Max(1, Butchery.AfterCommission(value));
            _purse.Earn(paid);
            Game.Instance.Audio.Play(Sfx.Coins);
            text = $"« Ils en ont tiré : {PartsText(parts)}. Commission déduite, voilà {Coins.Text(paid)}. »";
        }
        else
        {
            SortedDictionary<string, int> share = Butchery.TakeShare(parts, random);
            foreach ((string id, int n) in parts)
            {
                _inventory.Add(id, n);
            }

            foreach ((string id, int n) in share)
            {
                Market.Flow(id, n);
            }

            text = $"« C'est du beau travail. Pour vous : {PartsText(parts)}. Pour la maison : {(share.Count == 0 ? "rien, cette fois" : PartsText(share))}. »";
        }

        AfterCounter();
        return text;
    }

    // ───────────────────────────── Les noyaux ─────────────────────────────

    private readonly List<CoreShipment> _cores = new();

    /// <summary>Une bête de mana, pas un homme.</summary>
    private bool HasCore(MonsterResource data) => data != Catalog.Living?.Thug && data != Catalog.Living?.Archer && data != Catalog.Living?.Chief;

    /// <summary>
    /// Un chef, un alpha ou une très grande bête laisse un noyau qui vaut le voyage. On emporte le bloc entier : personne
    /// ici ne saurait l'ouvrir.
    /// </summary>
    private void TakeCores(CombatSession session, Combatant hero, IReadOnlyDictionary<Combatant, WorldMonster> foes)
    {
        if (session.Outcome == CombatOutcome.Defeat || _sparring)
        {
            return;
        }

        foreach (WorldMonster beast in foes.Where(f => !f.Key.IsAlive && !f.Key.HasFled).Select(f => f.Value).Where(m => HasCore(m.Data) && (m.Data.IsBoss || m.Data.GreatCore || m.LevelBonus > 1)))
        {
            // Un noyau ne tombe pas à chaque fois : il se mérite, et les plus gros monstres le laissent plus souvent.
            if (_random.Next(0, 100) >= ManaCores.DropPercent(beast.Data.IsBoss, beast.Data.GreatCore, beast.LevelBonus))
            {
                Log.Info(LogCategory, $"Pas de noyau sur {beast.Data.Id}.");
                continue;
            }

            // Comme le reste du butin : tiré entre tous ceux qui se sont battus.
            List<Combatant> sharers = Sharers(session, hero);
            if (sharers[_random.Next(0, sharers.Count)] is var lucky && lucky != hero)
            {
                _toasts.Show(_itemsById["mana_heart"].Icon, $"Noyau captif : pour {lucky.Name}", Inks.Faded);
                Log.Info(LogCategory, $"Noyau de {beast.Data.Id} : pour {lucky.Name}.");
                if (lucky.DefinitionId == GuestId)
                {
                    TellGuest(new SpoilsMessage("NOYAU CAPTIF", new Dictionary<string, int> { [ManaCores.BlockOf(beast.Data.Id)] = 1 }, 0));
                }

                continue;
            }

            _inventory.Add(ManaCores.BlockOf(beast.Data.Id), 1);
            _toasts.Show(_itemsById["mana_heart"].Icon, $"Noyau captif : {beast.Data.Name.ToLowerInvariant()}", Inks.Ember);
            Log.Info(LogCategory, $"Noyau captif emporté : {beast.Data.Id}.");
        }
    }

    private List<(string Species, int Count)> Blocks()
        => _inventory.Items.Select(i => (Species: ManaCores.SpeciesOf(i.Key), i.Value)).Where(b => b.Species is not null).Select(b => (b.Species!, b.Value)).ToList();

    /// <summary>À la capitale, les dépeceurs travaillent derrière le comptoir : rien à envoyer, rien à attendre.</summary>
    private bool KnackersHere => Village?.HasKnackers == true;

    /// <summary>Date d'envoi d'un noyau confié ici : sur place, le travail est déjà rendu (un rien de marge : un arrondi ferait attendre).</summary>
    private double CoreSentAt => KnackersHere ? PlaySeconds - ((ManaCores.Days + 0.01) * DayClock.DayLengthSeconds) : PlaySeconds;

    /// <summary>Au comptoir : envoyer les noyaux, et apprendre ce qu'on en a tiré.</summary>
    private IEnumerable<MenuChoice> CoreChoices()
    {
        if (ManaCores.Back(_cores, PlaySeconds, DayClock.DayLengthSeconds).Count > 0)
        {
            yield return new MenuChoice(KnackersHere ? "REPRENDRE CE QUI EST PRÊT" : "DES NOUVELLES DE LA CAPITALE ?", ReceiveCores);
        }

        if (Blocks().Sum(b => b.Count) is > 0 and var count)
        {
            yield return new MenuChoice(KnackersHere ? $"CONFIER {count} NOYAU(X) AUX DÉPECEURS" : $"ENVOYER {count} NOYAU(X) À LA CAPITALE", SendCores, true,
                KnackersHere ? "Ils travaillent juste derrière. Ils gardent un quart du prix, et c'est fait le temps d'un verre." : $"Personne ici ne sait les extraire. Les dépeceurs de la capitale gardent un quart du prix. Compte {ManaCores.Days:0} jours.");
        }

        if (Blocks().Count > 0 && Engravable().Any())
        {
            yield return new MenuChoice("FAIRE GRAVER UNE CARTE", () =>
            {
                ChooseCore();
                return null;
            }, true, "La capitale sait coucher un noyau dans une carte. Le noyau disparaît, la carte garde un trait de la bête. Une seule fois par carte.");
        }

        if (Blocks().Count == 0 && _cores.Count > 0 && ManaCores.Back(_cores, PlaySeconds, DayClock.DayLengthSeconds).Count == 0)
        {
            int days = _cores.Min(c => ManaCores.DaysLeft(c, PlaySeconds, DayClock.DayLengthSeconds));
            yield return new MenuChoice("OÙ EN SONT MES NOYAUX ?", () => $"« Toujours à la capitale. On n'ouvre pas ces choses-là en vitesse. Revenez dans {(days <= 1 ? "la journée" : $"{days} jours")}. »");
        }
    }

    private string SendCores()
    {
        int sent = 0;
        foreach ((string species, int count) in Blocks())
        {
            int level = Species.FirstOrDefault(s => s.Id == species)?.Level ?? 1;
            _inventory.TryRemove(ManaCores.BlockOf(species), count);
            _cores.AddRange(Enumerable.Repeat(new CoreShipment(species, level, CoreSentAt), count));
            sent += count;
        }

        if (sent > 0 && KnackersHere)
        {
            return ReceiveCores();
        }

        AfterCounter();
        return sent == 0 ? "Tu n'as rien à envoyer."
            : $"« Emballé, scellé, et surtout pas secoué. J'ai vu un boucher d'ici essayer, une fois. On retrouve encore des éclats dans le plafond. Revenez dans {ManaCores.Days:0} jours. »";
    }

    private string ReceiveCores()
    {
        List<CoreShipment> back = ManaCores.Back(_cores, PlaySeconds, DayClock.DayLengthSeconds);
        int copper = 0;
        int whole = 0;
        var news = new List<string>();
        foreach (CoreShipment core in back)
        {
            _cores.Remove(core);
            if (core.CardId is { } cardId)
            {
                news.Add(ReceiveEngraving(core, cardId));
                continue;
            }

            if (Species.FirstOrDefault(s => s.Id == core.Species) is { GreatCore: true })
            {
                // Un noyau pareil ne se paie pas au comptoir d'un village : la capitale le rend, taillé et entier.
                _inventory.Add("mana_heart", 1);
                whole++;
            }
            else
            {
                copper += ManaCores.Payment(core.Level);
            }
        }

        if (copper > 0)
        {
            _purse.Earn(copper);
            Game.Instance.Audio.Play(Sfx.Coins);
        }

        AfterCounter();
        if (copper > 0)
        {
            news.Add(KnackersHere ? $"Ouverts devant vous, pas une fêlure. Leur part déduite, voilà {Coins.Text(copper)}." : $"Extraits sans une fêlure, et vendus là-bas. Leur part déduite, voilà {Coins.Text(copper)}.");
        }

        if (whole > 0)
        {
            news.Add(KnackersHere ? "Celui-là, ils vous le rendent. Même nous, nous n'avons pas de quoi le payer. Ils l'ont porté à deux mains." : "Celui-là, ils vous le rendent. Aucune guilde de village n'a de quoi le payer, et j'aimerais autant qu'il ne dorme pas ici.");
        }

        return $"« {string.Join(" ", news)} »";
    }

    // ───────────────────────────── Graver une carte ─────────────────────────────

    /// <summary>Le trait gravé dans une carte du héros.</summary>
    private CardTraitResource? TraitOf(string cardId) => _progress.Card(cardId).Trait is { } id ? Catalog.CardTraits.FirstOrDefault(t => t.Id == id) : null;

    /// <summary>Le trait que porte le noyau d'une espèce.</summary>
    private CardTraitResource? TraitIn(string species) => Catalog.CardTraits.FirstOrDefault(t => t.Species.Contains(species));

    /// <summary>Les cartes du deck qu'on peut encore graver, et qui ne sont pas déjà parties pour la capitale.</summary>
    private IEnumerable<CardResource> Engravable()
        => _progress.Deck.Where(id => _progress.Card(id).Trait is null && _cores.All(c => c.CardId != id))
            .Select(id => _cardsById.GetValueOrDefault(id)).OfType<CardResource>()
            .Where(c => Simulation.Cards.CardTrait.CanHold(c.ToDefinition()));

    private int SpeciesLevel(string species) => Species.FirstOrDefault(s => s.Id == species)?.Level ?? 1;

    /// <summary>Au comptoir : quel noyau coucher dans une carte ? On voit le trait et le prix avant de choisir.</summary>
    private void ChooseCore()
        => _choiceMenu.Open("Faire graver une carte", "« Choisissez le noyau. Je vous préviens, c'est comme un tatouage : on ne revient pas en arrière, et ce n'est pas moi qui tiens l'aiguille. »", () =>
        {
            var choices = new List<MenuChoice>();
            foreach ((string species, int _) in Blocks())
            {
                if (TraitIn(species) is not { } trait)
                {
                    continue;
                }

                int fee = ManaCores.EngravingFee(SpeciesLevel(species));
                string beast = Species.First(s => s.Id == species).Name;
                choices.Add(new MenuChoice($"{beast.ToUpperInvariant()}  ·  {trait.Name.ToUpperInvariant()}  ·  {Coins.Text(fee).ToUpperInvariant()}", () =>
                {
                    ChooseCard(species, trait, fee);
                    return null;
                }, _purse.Copper >= fee, trait.Text));
            }

            choices.Add(new MenuChoice("PAS AUJOURD'HUI", () =>
            {
                _choiceMenu.Close();
                return null;
            }));
            return choices;
        }, "banner_village", aside: true);

    private void ChooseCard(string species, CardTraitResource trait, int fee)
        => _choiceMenu.Open(trait.Name, $"{trait.Text}\nDans quelle carte de ton deck ? Elle reste jouable en attendant : {(KnackersHere ? "les graveurs travaillent sur un double, juste derrière" : $"la capitale travaille sur un double. Compte {ManaCores.Days:0} jours")}.", () =>
        {
            var choices = Engravable().Select(card => new MenuChoice(card.Name.ToUpperInvariant(), () => Engrave(species, card.Id, fee), true, card.Describe(_progress.Card(card.Id).Level).Replace('\n', ' '))).ToList();
            choices.Add(new MenuChoice("CHOISIR UN AUTRE NOYAU", () =>
            {
                ChooseCore();
                return null;
            }));
            return choices;
        }, "banner_village", aside: true);

    private string? Engrave(string species, string cardId, int fee)
    {
        if (_inventory.Count(ManaCores.BlockOf(species)) == 0 || Engravable().All(c => c.Id != cardId) || !_purse.TrySpend(fee))
        {
            return null;
        }

        _inventory.TryRemove(ManaCores.BlockOf(species), 1);
        _cores.Add(new CoreShipment(species, SpeciesLevel(species), CoreSentAt, cardId));
        Game.Instance.Audio.Play(Sfx.PaperTouch, 4f);
        if (KnackersHere)
        {
            return ReceiveCores();
        }

        AfterCounter();
        return $"« {CardName(cardId)}. C'est noté. J'écris bien lisiblement, une fois ils ont gravé la mauvaise. Revenez dans {ManaCores.Days:0} jours. »";
    }

    /// <summary>La carte revient gravée. Si elle a évolué entre-temps, c'est sa nouvelle forme qui reçoit le trait.</summary>
    private string ReceiveEngraving(CoreShipment core, string cardId)
    {
        string? target = _cardsById.GetValueOrDefault(cardId)?.WithEvolutions().Select(c => c.Id).FirstOrDefault(_progress.Collection.Contains);
        if (target is null || TraitIn(core.Species) is not { } trait || !_progress.TryEngrave(target, trait.Id))
        {
            // Rien à graver : le noyau et l'argent reviennent.
            _inventory.Add(ManaCores.BlockOf(core.Species), 1);
            _purse.Earn(ManaCores.EngravingFee(core.Level));
            return "Ils vous rendent un noyau : ils n'ont pas trouvé la carte. L'argent est avec.";
        }

        Game.Instance.Audio.PlayUi(UiSound.Victory);
        return $"Votre carte est revenue. {CardName(target)} : {trait.Name.ToLowerInvariant()}. Posez la main dessus. C'est tiède, n'est-ce pas ?";
    }

    // ───────────────────────────── Le cheval ─────────────────────────────

    /// <summary>L'écurie du village.</summary>
    private void OpenStable()
    {
        int price = Catalog.Living?.HorsePrice ?? 0;
        double saddle = Catalog.Living?.SaddleKilos ?? 0;
        _heroView.PlayIdle();
        _choiceMenu.Open("L'écurie", _ownsHorse ? "Ton cheval mâche quelque chose qui n'était pas à lui. Il a l'air content." : "Une jument te regarde comme si elle avait déjà décidé pour vous deux.", () => _ownsHorse
            ? new List<MenuChoice>
            {
                new("LUI FLATTER L'ENCOLURE", () => "Il souffle dans ton cou. C'est chaud, et un peu humide."),
            }
            : new List<MenuChoice>
            {
                new($"ACHETER LE CHEVAL  ·  {Coins.Text(price).ToUpperInvariant()}", BuyHorse, _purse.Copper >= price, $"Plus rapide, plus endurant à la course, et {saddle:0} kg de sacoches. Il t'attend à la sortie du village."),
            }, "banner_village");
    }

    private string? BuyHorse()
    {
        if (_ownsHorse || !_purse.TrySpend(Catalog.Living?.HorsePrice ?? 0))
        {
            return null;
        }

        _ownsHorse = true;
        Game.Instance.Audio.Play(Sfx.Coins);
        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, "Cheval acheté.");
        return $"Il est à toi. Ou l'inverse. Dehors, {InputActions.KeyOf(InputActions.Mount)} pour monter ou descendre.";
    }

    private bool CanRide => _ownsHorse && _combat is null && !InHamlet && !Indoors && !InDen && !InCart;

    private void ToggleMount()
    {
        if (!_ownsHorse)
        {
            return;
        }

        if (_riding)
        {
            Dismount();
        }
        else if (CanRide)
        {
            MountUp();
        }
    }

    private void MountUp()
    {
        if (_riding || Catalog.Living?.Horse is not { } look)
        {
            return;
        }

        _riding = true;
        _wasRiding = false;
        _horse = UnitView.Create(look, "Horse");
        AddChild(_horse);
        _horse.GlobalPosition = _heroView.GlobalPosition - (_heroView.Forward * 0.2f);
        _horse.FaceNow(_heroView.GlobalPosition + _heroView.Forward);
        _heroView.Ride(SaddleHeight, mount: _horse);
        Game.Instance.Audio.Play(Sfx.Rustle, -4f);
    }

    /// <summary>De combien le cavalier est soulevé pour que son bassin touche la selle.</summary>
    private const float SaddleHeight = 0.93f;

    private void Dismount()
    {
        if (!_riding)
        {
            return;
        }

        _riding = false;
        _horse?.QueueFree();
        _horse = null;
        _heroView.Ride(null);
    }

    /// <summary>Descendu pour entrer quelque part ou se battre : on remonte tout seul en sortant.</summary>
    private bool _wasRiding;

    private void LeaveHorse()
    {
        if (_riding)
        {
            Dismount();
            _wasRiding = true;
        }
    }

    private void TickHorse()
    {
        if (_wasRiding && CanRide)
        {
            MountUp();
        }

        if (_riding && !CanRide)
        {
            LeaveHorse();
        }

        CarryHero();
    }

    /// <summary>Le cheval est sous le héros : c'est lui qui marche, et son allure vient de ce déplacement.</summary>
    private void CarryHero()
    {
        if (_horse is { } horse)
        {
            horse.GlobalPosition = _heroView.GlobalPosition - (_heroView.Forward * 0.2f);
            horse.FaceTowards(_heroView.GlobalPosition + _heroView.Forward);
        }
    }
}
