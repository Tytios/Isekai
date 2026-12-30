using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Main où se porte un équipement.</summary>
public enum EquipSlot
{
    /// <summary>Arme principale (épée, arc…).</summary>
    MainHand,

    /// <summary>Main secondaire : bouclier, dague de main gauche, grimoire…</summary>
    OffHand,
}

/// <summary>
/// Une arme ou un bouclier (données). Les cartes sont <b>génériques</b> : elles appartiennent à
/// une famille (« sword », « bow », « shield »), pas à l'objet, et gardent leur XP d'une épée à
/// l'autre (§7.1).
/// </summary>
/// <param name="Id">Identifiant stable (sauvegarde).</param>
/// <param name="Name">Nom affiché.</param>
/// <param name="Family">Famille de cartes donnée par l'arme.</param>
/// <param name="Slot">Main où elle se porte.</param>
/// <param name="TwoHanded">Arme à deux mains : pas de main secondaire avec elle (arc).</param>
/// <param name="CardIds">Cartes données par l'arme (6 pour une arme, 3 pour un bouclier).</param>
public sealed record WeaponDefinition(string Id, string Name, string Family, EquipSlot Slot, bool TwoHanded, IReadOnlyList<string> CardIds);

/// <summary>
/// L'équipement du héros (§7.1) : armes possédées, arme principale et main secondaire.
/// </summary>
/// <remarks>
/// <para>
/// Règles du prototype (questions ouvertes §7.7, tranchées ici) :
/// </para>
/// <list type="bullet">
/// <item>Avec un objet en main secondaire (bouclier), le deck ne garde que
/// <see cref="MainHandCardsWithOffHand"/> cartes de l'arme principale, <b>au choix du joueur</b> :
/// les 3 autres places reviennent aux cartes du bouclier.</item>
/// <item>Changer d'arme est permis partout : chaque arme retrouve le deck qu'on lui a composé
/// (<see cref="DeckFor"/>). Composer un deck, lui, demande toujours un lieu sûr. Une carte d'une famille qu'on ne porte
/// plus serait « morte » : elle encombrerait la main sans pouvoir être jouée.</item>
/// <item>L'arme qu'on quitte passe dans le dos (<see cref="BackMain"/>) : on y revient d'un geste, même en combat.</item>
/// <item>Les cartes sans famille (compétences rares, cartes de statut) ne dépendent d'aucune arme.</item>
/// </list>
/// </remarks>
public sealed class Loadout
{
    /// <summary>
    /// La magie s'apprend et ne dépend d'aucun objet : un épéiste peut lancer un sort. Le bâton ou le
    /// grimoire la <b>canalisent</b> (<see cref="Combat.Combatant.SpellPower"/>) : ils la rendent plus forte.
    /// </summary>
    public const string MagicFamily = "magic";

    /// <summary>Cartes de l'arme principale gardées dans le deck quand on porte un bouclier.</summary>
    public const int MainHandCardsWithOffHand = 3;

    private readonly Dictionary<string, WeaponDefinition> _known;
    private readonly HashSet<string> _owned = new(StringComparer.Ordinal);

    /// <param name="known">Toutes les armes du jeu.</param>
    /// <param name="owned">Armes possédées.</param>
    /// <param name="mainHand">Arme principale portée.</param>
    /// <param name="offHand">Objet en main secondaire (facultatif).</param>
    /// <param name="ambidextrous">Il sait tenir une arme dans chaque main.</param>
    public Loadout(IEnumerable<WeaponDefinition> known, IEnumerable<string> owned, string? mainHand, string? offHand = null, bool ambidextrous = false)
    {
        Ambidextrous = ambidextrous;
        _known = known.ToDictionary(w => w.Id, StringComparer.Ordinal);
        foreach (string id in owned.Where(_known.ContainsKey))
        {
            _owned.Add(id);
        }

        if (mainHand is not null)
        {
            Equip(mainHand);
        }

        if (offHand is not null && !EquipLeft(offHand))
        {
            Equip(offHand);
        }
    }

    /// <summary>Il sait tenir une arme dans chaque main (compétence « Ambidextre »).</summary>
    public bool Ambidextrous { get; private set; }

    /// <summary>Une lame dans chaque main : épée, dague ou hache courte, mais ni bouclier ni grimoire.</summary>
    public bool HasTwoBlades => OffHand is { Family: not ("shield" or "grimoire") } && MainHand is not null;

    /// <summary>La compétence s'apprend, ou s'oublie : l'arme de la main gauche retourne alors au sac.</summary>
    public void SetAmbidextrous(bool able)
    {
        Ambidextrous = able;
        if (!able)
        {
            OffHand = OffHand is { Slot: EquipSlot.MainHand } ? null : OffHand;
            BackOff = BackOff is { Slot: EquipSlot.MainHand } ? null : BackOff;
        }
    }

    /// <summary>Cette arme peut-elle aller dans la main gauche, à côté de celle qu'on tient ?</summary>
    public bool FitsLeft(string weaponId)
        => Ambidextrous && _owned.Contains(weaponId) && Find(weaponId) is { Slot: EquipSlot.MainHand, TwoHanded: false } weapon && MainHand is { TwoHanded: false } main && main != weapon;

    /// <summary>Prend une arme à une main dans la main gauche.</summary>
    public bool EquipLeft(string weaponId)
    {
        if (!FitsLeft(weaponId))
        {
            return false;
        }

        LeaveBack(weaponId);
        OffHand = Find(weaponId);
        return true;
    }

    public IReadOnlyCollection<string> Owned => _owned;

    public WeaponDefinition? MainHand { get; private set; }

    public WeaponDefinition? OffHand { get; private set; }

    /// <summary>L'arme dans le dos, prête à reprendre du service.</summary>
    public WeaponDefinition? BackMain { get; private set; }

    /// <summary>Ce qui allait dans la main gauche avec elle (bouclier…).</summary>
    public WeaponDefinition? BackOff { get; private set; }

    /// <summary>L'équipement tel qu'il serait en sortant l'arme du dos (<c>null</c> : rien dans le dos).</summary>
    public Loadout? Back => BackMain is null ? null : new Loadout(_known.Values, _owned, BackMain.Id, BackOff?.Id, Ambidextrous);

    /// <summary>Nom du deck de cet équipement : les familles tenues. Deux épées partagent le même.</summary>
    public string DeckKey => string.Join('+', new[] { MainHand?.Family, OffHand?.Family }.OfType<string>().Distinct());

    public IEnumerable<WeaponDefinition> OwnedWeapons => _known.Values.Where(w => _owned.Contains(w.Id)).OrderBy(w => w.Slot).ThenBy(w => w.Name, StringComparer.Ordinal);

    /// <summary>Familles de cartes actuellement portées.</summary>
    public IReadOnlySet<string> EquippedFamilies
        => new[] { MainHand?.Family, OffHand?.Family }.OfType<string>().ToHashSet(StringComparer.Ordinal);

    public WeaponDefinition? Find(string weaponId) => _known.GetValueOrDefault(weaponId);

    /// <summary>Ajoute une arme aux possessions ; renvoie faux si elle est inconnue ou déjà possédée.</summary>
    public bool Acquire(string weaponId) => _known.ContainsKey(weaponId) && _owned.Add(weaponId);

    /// <summary>Rend une arme (l'épée de bois de la formation) ; elle est rangée si elle était portée.</summary>
    public void Remove(string weaponId)
    {
        _owned.Remove(weaponId);
        MainHand = MainHand?.Id == weaponId ? null : MainHand;
        OffHand = OffHand?.Id == weaponId ? null : OffHand;
        LeaveBack(weaponId);
    }

    /// <summary>Une arme en devient une autre (améliorée) : la nouvelle prend sa place, en main, dans le dos ou au sac.</summary>
    public bool Transform(string from, string into)
    {
        if (!_owned.Contains(from) || _owned.Contains(into) || Find(into) is not { } next)
        {
            return false;
        }

        _owned.Remove(from);
        _owned.Add(into);
        MainHand = MainHand?.Id == from ? next : MainHand;
        OffHand = OffHand?.Id == from ? next : OffHand;
        BackMain = BackMain?.Id == from ? next : BackMain;
        BackOff = BackOff?.Id == from ? next : BackOff;
        return true;
    }

    /// <summary>Échange l'arme en main et celle du dos.</summary>
    public bool Swap()
    {
        if (BackMain is null)
        {
            return false;
        }

        (MainHand, BackMain) = (BackMain, MainHand);
        (OffHand, BackOff) = (BackOff, OffHand);
        return true;
    }

    /// <summary>
    /// Met une arme possédée dans le dos, sans toucher à celle qu'on tient. Un objet de main gauche y rejoint une arme à
    /// une main.
    /// </summary>
    public bool PutOnBack(string weaponId)
    {
        if (!_owned.Contains(weaponId) || Find(weaponId) is not { } weapon || MainHand is null || MainHand == weapon || OffHand == weapon)
        {
            return false;
        }

        if (weapon.Slot == EquipSlot.MainHand)
        {
            BackMain = weapon;
            BackOff = weapon.TwoHanded ? null : BackOff;
            return true;
        }

        if (BackMain is null or { TwoHanded: true })
        {
            return false;
        }

        BackOff = weapon;
        return true;
    }

    /// <summary>Remet une seconde arme à côté de celle du dos (partie reprise).</summary>
    public bool PairOnBack(string weaponId)
    {
        if (!Ambidextrous || BackMain is null or { TwoHanded: true } || !_owned.Contains(weaponId) || BackMain.Id == weaponId || Find(weaponId) is not { Slot: EquipSlot.MainHand, TwoHanded: false } weapon)
        {
            return false;
        }

        BackOff = weapon;
        return true;
    }

    /// <summary>Range au sac ce qui est dans le dos (l'arme emmène son bouclier).</summary>
    public void LeaveBack(string weaponId)
    {
        if (BackMain?.Id == weaponId)
        {
            BackMain = null;
            BackOff = null;
        }
        else if (BackOff?.Id == weaponId)
        {
            BackOff = null;
        }
    }

    /// <summary>
    /// Porte une arme possédée ; celle qu'elle remplace passe dans le dos. Une arme à deux mains libère la main secondaire ; un objet de
    /// main secondaire est refusé tant qu'une arme à deux mains est portée.
    /// </summary>
    public bool Equip(string weaponId)
    {
        if (!_owned.Contains(weaponId) || Find(weaponId) is not { } weapon)
        {
            return false;
        }

        if (weapon.Slot == EquipSlot.MainHand)
        {
            if (MainHand == weapon)
            {
                return true;
            }

            if (BackMain == weapon)
            {
                return Swap();
            }

            if (MainHand is not null)
            {
                // Le bouclier suit l'ancienne arme si la nouvelle prend les deux mains ; sinon il reste au bras.
                BackMain = MainHand;
                BackOff = weapon.TwoHanded ? OffHand : null;
            }

            MainHand = weapon;
            // Elle passe de la main gauche à la droite.
            OffHand = OffHand == weapon ? null : OffHand;
            if (weapon.TwoHanded)
            {
                OffHand = null;
            }

            return true;
        }

        if (MainHand is { TwoHanded: true })
        {
            return false;
        }

        LeaveBack(weaponId);
        OffHand = weapon;
        return true;
    }

    /// <summary>Range l'objet de la main secondaire.</summary>
    public bool Unequip(EquipSlot slot)
    {
        if (slot == EquipSlot.OffHand && OffHand is not null)
        {
            OffHand = null;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Une carte de cette famille est-elle « morte » (arme non portée) ? Une carte hybride
    /// (« sword+shield ») demande toutes ses familles.
    /// </summary>
    public bool IsDead(string family)
    {
        if (string.IsNullOrEmpty(family))
        {
            return false;
        }

        IReadOnlySet<string> equipped = EquippedFamilies;
        return family.Split('+').Any(part => part != MagicFamily && !equipped.Contains(part));
    }

    /// <summary>
    /// Recompose le deck en lieu sûr (feu de camp, auberge) : retire les cartes mortes et, avec un
    /// bouclier, les cartes de l'arme principale en trop (les dernières ajoutées). Le deck n'est
    /// jamais vidé : s'il ne resterait rien, il est rendu tel quel.
    /// </summary>
    /// <param name="deck">Deck actuel, dans l'ordre.</param>
    /// <param name="familyOf">Famille de chaque carte.</param>
    public IReadOnlyList<string> Prune(IReadOnlyList<string> deck, Func<string, string> familyOf)
    {
        var kept = new List<string>();
        foreach (string id in deck)
        {
            if (CanAddToDeck(familyOf(id), kept.Select(familyOf)))
            {
                kept.Add(id);
            }
        }

        return kept.Count == 0 ? deck : kept;
    }

    /// <summary>
    /// Le deck de cet équipement : celui qu'on lui a composé, sinon un deck de départ équilibré. Les places encore vides
    /// (niveau gagné depuis, carte disparue) se remplissent avec ce que l'arme sait faire.
    /// </summary>
    /// <param name="remembered">Dernier deck joué avec cet équipement (vide : jamais porté).</param>
    /// <param name="collection">Cartes possédées.</param>
    /// <param name="slots">Places du deck.</param>
    /// <param name="familyOf">Famille de chaque carte.</param>
    /// <param name="isAttack">Est-ce une attaque ? Un deck de départ garde une place pour autre chose.</param>
    public IReadOnlyList<string> DeckFor(IEnumerable<string> remembered, IReadOnlyList<string> collection, int slots, Func<string, string> familyOf, Func<string, bool> isAttack)
    {
        var deck = new List<string>();
        void Add(string id)
        {
            if (deck.Count < slots && !deck.Contains(id) && collection.Contains(id) && CanAddToDeck(familyOf(id), deck.Select(familyOf)))
            {
                deck.Add(id);
            }
        }

        foreach (string id in remembered)
        {
            Add(id);
        }

        // Une carte de main gauche d'abord : sans elle, on porterait un bouclier pour rien.
        List<string> arms = collection.Where(id => familyOf(id).Length > 0 && !IsDead(familyOf(id)) && !familyOf(id).Contains(MagicFamily)).ToList();
        if (OffHand is { } off && MainHand is { } main && off.Family != main.Family && !deck.Any(id => familyOf(id) == off.Family) && arms.FirstOrDefault(id => familyOf(id) == off.Family) is { } guard)
        {
            Add(guard);
        }

        // Une arme dans chaque main : la droite garde sa place, sinon la gauche remplirait un petit deck à elle seule.
        if (HasTwoBlades && !deck.Any(id => familyOf(id) == MainHand!.Family) && arms.Where(id => familyOf(id) == MainHand!.Family).OrderByDescending(isAttack).FirstOrDefault() is { } strike)
        {
            Add(strike);
        }

        if (!deck.Any(isAttack))
        {
            arms.Where(isAttack).Take(2).ToList().ForEach(Add);
        }

        if (deck.All(isAttack) && arms.FirstOrDefault(id => !isAttack(id)) is { } other)
        {
            Add(other);
        }

        arms.ForEach(Add);
        return deck;
    }

    /// <summary>
    /// Peut-on ajouter cette carte au deck ? Elle doit venir d'une arme portée (ou n'avoir pas de
    /// famille), et, avec un bouclier, l'arme principale ne fournit que
    /// <see cref="MainHandCardsWithOffHand"/> cartes.
    /// </summary>
    /// <param name="family">Famille de la carte à ajouter.</param>
    /// <param name="deckFamilies">Familles des cartes déjà dans le deck.</param>
    public bool CanAddToDeck(string family, IEnumerable<string> deckFamilies)
    {
        if (IsDead(family))
        {
            return false;
        }

        // Deux objets de la même famille (une dague dans chaque main) : rien à partager.
        if (OffHand is null || MainHand is null || family != MainHand.Family || OffHand.Family == MainHand.Family)
        {
            return true;
        }

        return deckFamilies.Count(f => f == MainHand.Family) < MainHandCardsWithOffHand;
    }
}

/// <summary>
/// Cartes hybrides (§6 : synergies) : combiner deux familles de cartes débloque une carte qui
/// mêle les deux, quand une carte de chaque famille atteint le niveau demandé.
/// </summary>
/// <param name="CardId">La carte hybride.</param>
/// <param name="FamilyA">Première famille requise.</param>
/// <param name="FamilyB">Seconde famille requise.</param>
/// <param name="Level">Niveau de carte à atteindre dans chacune des deux familles.</param>
public sealed record HybridCard(string CardId, string FamilyA, string FamilyB, int Level);

public static class Hybrids
{
    /// <summary>Cartes hybrides nouvellement débloquées (absentes de la collection, conditions remplies).</summary>
    /// <param name="hybrids">Les hybrides du jeu.</param>
    /// <param name="progress">La progression du héros (collection et niveaux des cartes).</param>
    /// <param name="familyOf">Famille de chaque carte.</param>
    public static IReadOnlyList<string> Unlocked(IEnumerable<HybridCard> hybrids, HeroProgress progress, Func<string, string> familyOf)
    {
        int BestLevel(string family) => progress.Collection
            .Where(id => familyOf(id) == family)
            .Select(id => progress.Card(id).Level)
            .DefaultIfEmpty(0)
            .Max();

        return hybrids
            .Where(h => !progress.Collection.Contains(h.CardId))
            .Where(h => BestLevel(h.FamilyA) >= h.Level && BestLevel(h.FamilyB) >= h.Level)
            .Select(h => h.CardId)
            .ToList();
    }
}
