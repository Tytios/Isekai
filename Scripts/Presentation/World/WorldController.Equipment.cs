using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;

namespace Isekai.Presentation.World;

/// <summary>
/// L'équipement du héros (notes de conception §7.1) : armes possédées, arme portée, bouclier,
/// arme dans le dos, deck de chaque équipement, et cartes hybrides (§6). Les règles sont dans
/// <see cref="Loadout"/> et <see cref="Hybrids"/>.
/// </summary>
public partial class WorldController
{
    private readonly Dictionary<string, WeaponResource> _weaponsById = new();
    private readonly List<HybridCard> _hybrids = new();
    private Loadout _loadout = null!;

    /// <summary>Armes connues (celles du héros et celles du marchand), leurs cartes et les hybrides.</summary>
    private void SetUpEquipment()
    {
        IEnumerable<WeaponResource> known = Hero.Weapons.Concat(Catalog.Weapons).Concat(_settlements.SelectMany(s => s.Data.WeaponStock));
        // Les poings ne sont pas une arme : on n'en possède pas, mais leurs cartes se jouent.
        foreach (CardResource card in Catalog.Fists?.Cards ?? new())
        {
            _cardsById[card.Id] = card;
        }

        foreach (WeaponResource weapon in known)
        {
            _weaponsById[weapon.Id] = weapon;
            foreach (CardResource card in weapon.Cards.SelectMany(c => c.WithEvolutions()))
            {
                _cardsById[card.Id] = card;
            }
        }

        foreach (HybridCardResource hybrid in Hero.Hybrids)
        {
            if (hybrid.Card is { } card)
            {
                _cardsById[card.Id] = card;
                _hybrids.Add(hybrid.ToHybrid());
            }
        }

        _loadout = NewLoadout(Hero.Weapons.Select(w => w.Id), Hero.MainHand?.Id, Hero.OffHand?.Id);
    }

    private Loadout NewLoadout(IEnumerable<string> owned, string? mainHand, string? offHand)
        => new(_weaponsById.Values.Select(w => w.ToDefinition()), owned, mainHand, offHand, IsAmbidextrous);

    /// <summary>Il a appris à tenir une arme dans chaque main.</summary>
    private bool IsAmbidextrous => _skillTree is not null && Skilled(SkillEffect.Ambidexterity) > 0;

    /// <summary>La compétence vient d'être apprise, ou oubliée.</summary>
    private void ApplyAmbidexterity()
    {
        if (_loadout.Ambidextrous != IsAmbidextrous)
        {
            Rearm(l =>
            {
                l.SetAmbidextrous(IsAmbidextrous);
                return true;
            });
        }
    }

    /// <summary>Force des armes tenues : une seconde lame apporte ses coups, pas sa force (elle frappe à son tour, pas en plus).</summary>
    private int PowerOfHands(IEnumerable<WeaponResource> held) => Leading(held).Sum(PowerOf) + (_outing?.Temper ?? 0);

    private static IEnumerable<WeaponResource> Leading(IEnumerable<WeaponResource> held) => held.Where((w, i) => i == 0 || w.Slot == EquipSlot.OffHand);

    /// <summary>L'arme telle qu'elle se tient dans cette main.</summary>
    private static IEnumerable<HeldItemResource> LooksOf(IEnumerable<WeaponResource> held) => held.Select((w, i) => i == 1 ? w.Look?.ForLeftHand() : w.Look).OfType<HeldItemResource>();

    /// <summary>Reprend l'équipement sauvegardé (les anciennes sauvegardes gardent celui de départ).</summary>
    private void LoadEquipment(HeroSave save)
    {
        if (save.Tutorial is not (null or TutorialStep.Done))
        {
            // En pleine formation, le héros peut ne posséder encore aucune arme.
            _loadout = NewLoadout(save.Weapons ?? new List<string>(), save.MainHand, save.OffHand);
        }
        else if (save.Weapons is { Count: > 0 } owned)
        {
            _loadout = NewLoadout(owned, save.MainHand ?? Hero.MainHand?.Id, save.OffHand);
        }

        foreach (string id in new[] { save.BackMain, save.BackOff }.OfType<string>())
        {
            if (id != save.BackOff || !_loadout.PairOnBack(id))
            {
                _loadout.PutOnBack(id);
            }
        }

        _upkeep = new Upkeep(save.Wear, save.Handled, save.Perfect, save.Fine);
        foreach (string id in _loadout.Owned)
        {
            LearnStances(_weaponsById[id]);
        }

        // Une ancienne partie pouvait garder les cartes d'une arme rangée, ou une garde dans son deck : elle a libéré la place.
        if (!save.IsNew && _progress.Deck.Any(id => IsStance(id) || _loadout.IsDead(FamilyOf(id))))
        {
            _progress.KeepDeck(_loadout.DeckKey);
            DrawDeck();
        }
    }

    // ───────────────────────────── Garde et coup préparé (§7.11 bis) ─────────────────────────────

    private bool IsStance(string cardId) => _cardsById.TryGetValue(cardId, out CardResource? card) && card.IsStance;

    /// <summary>Ce qu'on sait faire d'une arme qu'on n'a jamais tenue : un coup, une garde, un coup préparé.</summary>
    private static IEnumerable<string> FirstCards(WeaponResource weapon)
        => WeaponLessons.Basics(weapon.Cards.Where(c => !c.IsMagic && !c.IsStance).Select(c => c.Id).ToList(), id => weapon.Cards.First(c => c.Id == id).Kind == CardKind.Attack)
            .Concat(weapon.Cards.Where(c => c.IsStance).Select(c => c.Id));

    /// <summary>Ils viennent avec l'arme : rien à apprendre, rien à placer dans le deck.</summary>
    private void LearnStances(WeaponResource weapon)
    {
        foreach (CardResource stance in weapon.Cards.Where(c => c.IsStance && !Masters(c.Id)))
        {
            _progress.TryAddToCollection(stance.Id);
        }
    }

    /// <summary>
    /// Les postures de cet équipement, chacune dans la version que le héros a choisie. Ce qu'on tient de la main gauche pour
    /// se protéger (bouclier, dague de parade) prend la garde ; le coup préparé reste au choix entre les deux mains.
    /// </summary>
    private IEnumerable<string> StancesOf(Loadout loadout)
    {
        List<CardResource> right = HeldBy(loadout).Take(1).SelectMany(w => w.Cards).Where(c => c.IsStance).ToList();
        List<CardResource> left = HeldBy(loadout).Skip(1).Where(w => w.Slot == EquipSlot.OffHand).SelectMany(w => w.Cards).Where(c => c.IsStance).ToList();
        bool covered = left.Any(c => c.Kind != CardKind.Attack);
        return left.Where(c => c.Kind != CardKind.Attack).Concat(right.Where(c => !covered || c.Kind == CardKind.Attack)).Concat(left.Where(c => c.Kind == CardKind.Attack))
            .DistinctBy(c => c.Id)
            .Select(c => c.WithEvolutions().FirstOrDefault(v => _progress.Collection.Contains(v.Id), c).Id);
    }

    // ───────────────────────────── Un deck par équipement ─────────────────────────────

    private bool IsAttack(string cardId) => _cardsById.TryGetValue(cardId, out CardResource? card) && card.Kind == CardKind.Attack;

    /// <summary>
    /// Le deck de cet équipement : celui qu'on lui a composé. La première fois, un deck de départ, avec les
    /// compétences et la magie du deck actuel, qui ne dépendent d'aucune arme.
    /// </summary>
    private IReadOnlyList<string> DeckOf(Loadout loadout)
    {
        IEnumerable<string> remembered = _progress.Decks.TryGetValue(loadout.DeckKey, out List<string>? kept)
            ? kept
            : _progress.Deck.Where(id => FamilyOf(id) is "" or Loadout.MagicFamily);
        return loadout.DeckFor(remembered, _progress.Collection.Where(id => !IsStance(id)).ToList(), _progress.DeckSlots, FamilyOf, IsAttack);
    }

    private void DrawDeck()
    {
        if (DeckOf(_loadout) is { Count: > 0 } deck && _progress.TrySetDeck(deck.ToList()))
        {
            Log.Info(LogCategory, $"Deck de l'équipement « {_loadout.DeckKey} » : {string.Join(", ", deck)}.");
        }
    }

    /// <summary>Change ce que tient le héros : le deck qu'on pose est noté, celui de la nouvelle arme revient.</summary>
    private bool Rearm(System.Func<Loadout, bool> change)
    {
        string before = _loadout.DeckKey;
        _progress.KeepDeck(before);
        if (!change(_loadout))
        {
            return false;
        }

        if (_loadout.DeckKey != before)
        {
            DrawDeck();
        }

        ShowHeldItems();
        return true;
    }

    /// <summary>Échange l'arme en main et celle du dos (touche dédiée, partout et sans menu).</summary>
    private void SwapWeapons()
    {
        if (_ownLoadout is not null || _combat is not null)
        {
            return;
        }

        if (!Rearm(l => l.Swap()))
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            _toasts.Show(null, $"Rien dans ton dos : choisis une seconde arme dans le sac ({InputActions.KeyOf(InputActions.Bag)})");
            return;
        }

        Game.Instance.Audio.Play(Sfx.Equip);
        _toasts.Show(Held.FirstOrDefault()?.Icon, HeldName(_loadout));
        RefreshExplorationHud();
        SaveIfDue();
    }

    /// <summary>« Arc de chasse », « Épée courte et Bouclier rond ».</summary>
    private static string HeldName(Loadout loadout) => string.Join(HeldJoin, new[] { loadout.MainHand?.Name, loadout.OffHand?.Name }.OfType<string>());

    private const string HeldJoin = " et ";

    /// <summary>L'arme du dos et ses cartes, prêtes pour un combat ; aucune aux poings.</summary>
    private WeaponSet? BackSet(Dictionary<CardDefinition, CardResource> cardData, IRandom shuffle)
    {
        if (_loadout.Back is not { } back || DeckOf(back) is not { Count: > 0 } deck)
        {
            return null;
        }

        List<WeaponResource> held = HeldBy(back).ToList();
        return new WeaponSet(HeldName(back), new CardPiles(CardsOf(deck.Concat(StancesOf(back)), back, cardData), shuffle))
        {
            Power = PowerOfHands(held),
            HasTwoBlades = IsAmbidextrous && back.HasTwoBlades,
            SpellPower = held.Sum(w => w.SpellPower) + _magic.Power,
            CritChance = Leading(held).Sum(w => w.CritChance),
            Flourish = Flourishes.Of(back.MainHand?.Family ?? string.Empty),
            Combos = HeroCombos(back).Select(c => c.ToDefinition()).ToArray(),
        };
    }

    /// <summary>Met dans les mains d'un combattant l'arme qu'il vient de sortir ; l'autre passe dans son dos.</summary>
    private void ShowSwap(UnitView view, Combatant fighter)
        => view.SetHeldItems(LooksNamed(fighter.HeldName), LooksNamed(fighter.Reserve?.Name ?? string.Empty));

    private List<HeldItemResource> LooksNamed(string held)
        => LooksOf(held.Split(HeldJoin).Select(name => _weaponsById.Values.FirstOrDefault(w => w.Name == name)).OfType<WeaponResource>()).ToList();

    private string FamilyOf(string cardId) => _cardsById.TryGetValue(cardId, out CardResource? card) ? card.Family : string.Empty;

    /// <summary>Le feu de camp accepte-t-il cette carte dans le deck ? (Renvoie le motif du refus.)</summary>
    private string? CanAddToDeck(string cardId)
    {
        string family = FamilyOf(cardId);
        if (IsStance(cardId))
        {
            return "Toujours prête avec son arme : elle ne prend pas de place dans le deck.";
        }

        if (_loadout.IsDead(family))
        {
            return "Cette carte vient d'une arme que tu ne portes pas.";
        }

        return _loadout.CanAddToDeck(family, _progress.Deck.Select(FamilyOf))
            ? null
            : $"Avec un objet en main gauche, ton arme ne fournit que {Loadout.MainHandCardsWithOffHand} cartes au deck.";
    }

    /// <summary>En lieu sûr, le deck se recompose : les cartes mortes (ou en trop avec un bouclier) en sortent.</summary>
    private void PruneDeck()
    {
        IReadOnlyList<string> pruned = _loadout.Prune(_progress.Deck.ToList(), FamilyOf);
        if (pruned.Count != _progress.Deck.Count && _progress.TrySetDeck(pruned.ToList()))
        {
            Log.Info(LogCategory, $"Deck recomposé pour l'équipement : {string.Join(", ", pruned)}.");
        }
    }

    /// <summary>Une arme trop forte pour lui reste au sac.</summary>
    private string? TooStrong(string weaponId) => !_levelFree && LevelOf(weaponId) > _progress.Level ? $"Il faut être au niveau {LevelOf(weaponId)}." : null;

    /// <summary>Porte une arme possédée ; renvoie le message à afficher.</summary>
    private string EquipWeapon(string weaponId)
    {
        if (TooStrong(weaponId) is { } no)
        {
            return no;
        }

        if (_combat is not null || !Rearm(l => l.Equip(weaponId)))
        {
            return "Impossible de porter cela maintenant (l'arme portée se tient à deux mains).";
        }

        SaveNow();
        return $"Tu portes : {_weaponsById[weaponId].Name}. Ses cartes sont prêtes{(_loadout.BackMain is { } back ? $", et « {back.Name} » passe dans ton dos" : string.Empty)}.";
    }

    /// <summary>Prend une seconde arme dans la main gauche.</summary>
    private string EquipLeft(string weaponId)
    {
        if (TooStrong(weaponId) is { } no)
        {
            return no;
        }

        if (_combat is not null || !Rearm(l => l.EquipLeft(weaponId)))
        {
            return "Il faut une arme à une main dans chaque main.";
        }

        SaveNow();
        return $"{_weaponsById[weaponId].Name} : dans ta main gauche.";
    }

    /// <summary>Met une arme dans le dos, ou l'en retire si elle y est.</summary>
    private string StowWeapon(string weaponId)
    {
        WeaponResource weapon = _weaponsById[weaponId];
        bool there = _loadout.BackMain?.Id == weaponId || _loadout.BackOff?.Id == weaponId;
        if (there)
        {
            _loadout.LeaveBack(weaponId);
        }
        else if (TooStrong(weaponId) is { } no)
        {
            return no;
        }
        else if (_combat is not null || !_loadout.PutOnBack(weaponId))
        {
            return "Il faut d'abord une arme à une main dans le dos pour y joindre cela.";
        }

        ShowHeldItems();
        SaveNow();
        return there ? $"{weapon.Name} : au fond du sac." : $"{weapon.Name} : dans ton dos. {InputActions.KeyOf(InputActions.SwapWeapon)} pour en changer, même en plein combat.";
    }

    /// <summary>Range l'objet de la main gauche.</summary>
    private string UnequipOffHand()
    {
        if (!Rearm(l => l.Unequip(EquipSlot.OffHand)))
        {
            return "Rien à ranger.";
        }

        SaveNow();
        return "Main gauche libérée.";
    }

    /// <summary>Achète une arme au marchand : ses cartes rejoignent la collection.</summary>
    private string? BuyWeapon(string weaponId)
    {
        if (!_weaponsById.TryGetValue(weaponId, out WeaponResource? weapon) || _loadout.Owned.Contains(weaponId)
            || Market.Stock(WeaponGood(weaponId)) < 1 || !_purse.TrySpend(Market.Price(WeaponGood(weaponId), weapon.BuyPrice)))
        {
            return null;
        }

        Market.Bought(WeaponGood(weaponId), 1);
        GainWeapon(weapon);
        Log.Info(LogCategory, $"Arme achetée : {weaponId}.");
        SaveNow();
        return $"{weapon.Name} : c'est à toi. {ReadyText(weapon.Id)}{(weapon.Cards.Any(c => !c.IsMagic && !Masters(c.Id)) ? " Ses autres coups viendront en t'en servant." : string.Empty)}";
    }

    /// <summary>L'arme et ses cartes rejoignent ce que possède le héros.</summary>
    private void GainWeapon(WeaponResource weapon)
    {
        _loadout.Acquire(weapon.Id);
        // Une arme n'apprend pas la magie : elle porte seulement plus loin celle qu'on a déjà.
        List<string> cards = weapon.Cards.Where(c => !c.IsMagic && !c.IsStance).Select(c => c.Id).ToList();
        LearnStances(weapon);
        foreach (string id in weapon.Slot == EquipSlot.MainHand ? WeaponLessons.Basics(cards, IsAttack) : cards)
        {
            if (!Masters(id))
            {
                _progress.TryAddToCollection(id);
            }
        }

        // Le dos est libre : elle y va, prête à servir. Sinon, on ne touche pas à ce que le joueur a choisi.
        if (_loadout.BackMain is null && weapon.Slot == EquipSlot.MainHand && TooStrong(weapon.Id) is null && _loadout.PutOnBack(weapon.Id) && _combat is null)
        {
            ShowHeldItems();
        }
    }

    /// <summary>Le héros connaît cette carte, ou l'une de ses évolutions.</summary>
    private bool Masters(string cardId) => _cardsById.TryGetValue(cardId, out CardResource? card) && card.IsAmong(_progress.Collection);

    /// <summary>À force de se servir d'une arme, on trouve ses autres coups : un par combat, au plus.</summary>
    private IEnumerable<string> LearnWeaponCards()
    {
        foreach (WeaponResource weapon in new[] { _loadout.MainHand, _loadout.BackMain }.OfType<WeaponDefinition>().Select(w => _weaponsById.GetValueOrDefault(w.Id)).OfType<WeaponResource>())
        {
            int played = _progress.Collection.Where(id => FamilyOf(id) == weapon.Family).Sum(id => _progress.Card(id).Uses);
            if (WeaponLessons.Next(weapon.Cards.Where(c => !c.IsMagic && !c.IsStance).Select(c => c.Id).ToList(), Masters, played) is not { } id || !_progress.TryAddToCollection(id))
            {
                continue;
            }

            // De la place dans le deck : elle y entre, sans passer par le feu de camp.
            bool ready = weapon.Id == _loadout.MainHand?.Id ? _progress.TrySetDeck(_progress.Deck.Append(id).ToList()) : FitsOnBack(id);
            Log.Info(LogCategory, $"Coup appris : {id} ({played} cartes de {weapon.Family} jouées).");
            yield return $"NOUVEAU COUP : {CardName(id)}. {(ready ? "À force, c'est venu tout seul." : "Place-le dans ton deck au feu de camp.")}";
            yield break;
        }
    }

    private bool FitsOnBack(string cardId)
    {
        if (_loadout.Back is not { } back || !_progress.Decks.TryGetValue(back.DeckKey, out List<string>? kept))
        {
            // Pas encore de deck à soi pour cette arme : il se complète tout seul.
            return true;
        }

        if (kept.Count < _progress.DeckSlots && back.CanAddToDeck(FamilyOf(cardId), kept.Select(FamilyOf)))
        {
            kept.Add(cardId);
            return true;
        }

        return false;
    }

    private string ReadyText(string weaponId) => TooStrong(weaponId) ?? (_loadout.BackMain?.Id == weaponId
        ? $"Dans ton dos, prêt à servir : {InputActions.KeyOf(InputActions.SwapWeapon)} pour changer d'arme, même en plein combat."
        : $"À prendre en main ou à mettre dans ton dos depuis le sac ({InputActions.KeyOf(InputActions.Bag)}).");

    /// <summary>Ce que le héros tient : puissance, magie et critiques des deux mains s'ajoutent.</summary>
    private IEnumerable<WeaponResource> Held => HeldBy(_loadout);

    private IEnumerable<WeaponResource> HeldBy(Loadout loadout) => new[] { loadout.MainHand, loadout.OffHand }
        .OfType<WeaponDefinition>()
        .Where(w => _weaponsById.ContainsKey(w.Id))
        .Select(w => _weaponsById[w.Id]);

    /// <summary>Cartes hybrides débloquées par ce combat (§6) ; elles rejoignent la collection.</summary>
    private IEnumerable<string> UnlockHybrids()
    {
        foreach (string id in Hybrids.Unlocked(_hybrids, _progress, FamilyOf))
        {
            if (_progress.TryAddToCollection(id))
            {
                yield return $"NOUVELLE CARTE HYBRIDE : {CardName(id)}. Place-la dans ton deck au feu de camp.";
            }
        }
    }

    /// <summary>Enchaînements connus en combat : ceux des armes tenues, débloqués (§7.11).</summary>
    private List<ComboResource> HeroCombos(Loadout loadout) => HeldBy(loadout)
        .SelectMany(w => w.Combos)
        .Where(c => c.ToDefinition().IsUnlocked(_progress.CardLevel))
        .Distinct()
        .ToList();

    /// <summary>Tous les enchaînements des armes en main, y compris ceux qui demandent encore quelque chose.</summary>
    private IReadOnlyList<ComboLine> ComboLines() => ComboLines(_loadout, _progress.Deck);

    private IReadOnlyList<ComboLine> ComboLines(Loadout loadout, IReadOnlyList<string> deck)
    {
        var lines = new List<ComboLine>();
        List<string> ready = deck.Concat(StancesOf(loadout)).ToList();
        foreach (ComboResource combo in HeldBy(loadout).SelectMany(w => w.Combos).Distinct())
        {
            List<string> absent = combo.Sequence.Where(c => !c.IsAmong(ready)).Select(c => c.Name).Distinct().ToList();
            string? missing = !combo.ToDefinition().IsUnlocked(_progress.CardLevel)
                ? $"Se débloque avec « {combo.UnlockCard?.Name} » au niveau {System.Math.Max(1, combo.UnlockLevel)}."
                : absent.Count > 0 ? $"Pas dans ton deck : {string.Join(", ", absent)}." : null;
            lines.Add(new ComboLine(combo.Name, combo.Description, combo.Sequence.Select(c => (c.Name, (Texture2D?)c.Illustration)).ToList(), combo.Damage, combo.PerfectDamage, missing, combo.Hidden && !_progress.DiscoveredCombos.Contains(combo.Id)));
        }

        return lines;
    }

    /// <summary>Accroche aux mains du héros les modèles de l'équipement porté.</summary>
    private void ShowHeldItems()
    {
        _heroView.SetHeldItems(WornItems(), StowedItems());
        ShowOutfit();
        _ = TakePortrait();
    }

    private IEnumerable<HeldItemResource> WornItems() => LooksOf(Held);

    /// <summary>Ce qui se porte dans le dos, en plus de ce qu'on tient.</summary>
    private IEnumerable<HeldItemResource> StowedItems() => _loadout.Back is { } back ? LooksOf(HeldBy(back)) : Enumerable.Empty<HeldItemResource>();
}
