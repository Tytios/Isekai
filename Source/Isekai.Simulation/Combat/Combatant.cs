using System.Collections.Generic;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Un participant au combat : héros, monstre, et plus tard allié PNJ. Tous suivent les mêmes
/// règles (cartes, PD, moral, fuite), seul le pilote change (joueur ou <see cref="AiProfile"/>).
/// </summary>
public sealed class Combatant
{
    private int? _mana;
    private int _weaponPower;
    private int _spellPower;
    private int _critChance;

    public Combatant(int id, string name, string definitionId, Team team, int level, int maxHp, int decisionPoints, HexCoord position, IEnumerable<CardDefinition> deck, IRandom random, AiProfile? ai = null, int? currentHp = null)
    {
        Id = id;
        Name = name;
        DefinitionId = definitionId;
        Team = team;
        Level = level;
        MaxHp = maxHp;
        // Les PV se conservent d'un combat à l'autre : on peut entrer en combat déjà blessé.
        Hp = System.Math.Clamp(currentHp ?? maxHp, 1, maxHp);
        BaseDecisionPoints = decisionPoints;
        Position = position;
        Cards = new CardPiles(deck, random);
        Ai = ai;
    }

    // Copie pour un aperçu (§7.10). Le coup préparé est recopié à part (sa cible doit être la copie).
    private Combatant(Combatant source)
    {
        Id = source.Id;
        Name = source.Name;
        DefinitionId = source.DefinitionId;
        Team = source.Team;
        Level = source.Level;
        MaxHp = source.MaxHp;
        Hp = source.Hp;
        HasFled = source.HasFled;
        BaseDecisionPoints = source.BaseDecisionPoints;
        DecisionPoints = source.DecisionPoints;
        Power = source.Power;
        Mastery = source.Mastery;
        WeaponPower = source.WeaponPower;
        Edge = source.Edge;
        SpellPower = source.SpellPower;
        Mana = source.Mana;
        CritChance = source.CritChance;
        FromShadow = source.FromShadow;
        Armor = source.Armor;
        Pace = source.Pace;
        StepsLeft = source.StepsLeft;
        MovesThisTurn = source.MovesThisTurn;
        KeptDecisionPoints = source.KeptDecisionPoints;
        CarriedDecisionPoints = source.CarriedDecisionPoints;
        Block = source.Block;
        Position = source.Position;
        StepsMoved = source.StepsMoved;
        Cards = new CardPiles(source.Cards);
        IsFleeing = source.IsFleeing;
        IsLeader = source.IsLeader;
        IsHeavy = source.IsHeavy;
        IsFireproof = source.IsFireproof;
        WalksWebs = source.WalksWebs;
        LostDecisionPoints = source.LostDecisionPoints;
        GuardedRound = source.GuardedRound;
        MoraleShift = source.MoraleShift;
        IsShaken = source.IsShaken;
        Ai = source.Ai;
        FollowsCaptain = source.FollowsCaptain;
        HasTwoBlades = source.HasTwoBlades;
        Combos = source.Combos;
        HeldName = source.HeldName;
        ComboChainList.AddRange(source.ComboChainList);
        Reserve = source.Reserve?.Copy();
        UsesReserve = source.UsesReserve;
        SwappedThisTurn = source.SwappedThisTurn;
        HeldFlourish = source.HeldFlourish;
        HasFlourished = source.HasFlourished;
        FellToOthers = source.FellToOthers;
        HasMomentum = source.HasMomentum;
        Perks = source.Perks;
        TookHeart = source.TookHeart;
        StatusWards = source.StatusWards;
        LastChances = source.LastChances;
        Whiffs = source.Whiffs;
        TurnSteps = source.TurnSteps;
        HasAttacked = source.HasAttacked;
        AttacksMade = source.AttacksMade;
        HasPlayed = source.HasPlayed;
        HasPressed = source.HasPressed;
        HasParried = source.HasParried;
        OnGuard = source.OnGuard;
        HasOpening = source.HasOpening;
        IsPatient = source.IsPatient;
        // Le journal des cartes du vrai combat ne doit pas être touché par l'aperçu.
        Brace = source.Brace is { } brace ? brace with { Use = null } : null;
        Riposte = source.Riposte;
    }

    /// <summary>Copie indépendante de l'état (sans le coup préparé).</summary>
    internal Combatant CloneForPreview() => new(this);

    public int Id { get; }

    public string Name { get; }

    /// <summary>Identifiant des données d'origine (« slime », « hero »…), pour l'affichage.</summary>
    public string DefinitionId { get; }

    public Team Team { get; }

    public int Level { get; }

    public int MaxHp { get; }

    public int Hp { get; internal set; }

    public bool IsAlive => Hp > 0;

    /// <summary>A quitté le combat par la fuite.</summary>
    public bool HasFled { get; internal set; }

    /// <summary>Encore sur le terrain : vivant et pas enfui.</summary>
    public bool IsActive => IsAlive && !HasFled;

    /// <summary>PD reçus au début de chaque tour, avant le moral.</summary>
    public int BaseDecisionPoints { get; }

    /// <summary>Dégâts ajoutés à chaque attaque, magie comprise (tenue).</summary>
    public int Power { get; init; }

    /// <summary>Dégâts en plus, en pour cent de ce que vaut la carte seule (expérience du héros).</summary>
    public int Mastery { get; init; }

    /// <summary>Ce que vaut une attaque de base une fois la maîtrise comptée.</summary>
    public int Mastered(int amount) => (int)System.MathF.Round(amount * (1f + (Mastery / 100f)));

    /// <summary>Dégâts ajoutés aux attaques d'arme (négatif pour une mauvaise lame).</summary>
    public int WeaponPower { get => _weaponPower; init => _weaponPower = value; }

    /// <summary>Dégâts d'arme gagnés à la pierre à aiguiser, le temps du combat.</summary>
    public int Edge { get; internal set; }

    /// <summary>Dégâts ajoutés à la magie : le bâton la canalise ; sans lui, elle reste possible mais plus faible.</summary>
    public int SpellPower { get => _spellPower; init => _spellPower = value; }

    /// <summary>
    /// Mana restant. <c>null</c> : on ne le compte pas (monstres, et aventuriers nés avec le don). Pour le
    /// héros, chaque sort en consomme, et rien n'en rend pendant le combat.
    /// </summary>
    public int? Mana { get => _mana; init => _mana = value; }

    internal void SpendMana(int amount) => _mana -= amount;

    /// <summary>Chance de coup critique, sur 100 (elle dépend de l'arme : élevée à la dague).</summary>
    public int CritChance { get => _critChance; init => _critChance = value; }

    /// <summary>Il a engagé le combat sans être vu : ses coups portent plus pendant le premier tour.</summary>
    public bool FromShadow { get; init; }

    /// <summary>Dégâts retirés à chaque coup reçu (tenue).</summary>
    public int Armor { get; init; }

    /// <summary>PD restants pour ce tour.</summary>
    public int DecisionPoints { get; internal set; }

    /// <summary>Pas qu'il peut faire à chaque tour, sans rien enlever à ses PD (§7.4).</summary>
    public int Pace { get; init; } = 3;

    /// <summary>Pas qu'il lui reste ce tour.</summary>
    public int StepsLeft { get; internal set; }

    /// <summary>Déplacements déjà faits ce tour : l'IA évite de danser d'une case à l'autre.</summary>
    public int MovesThisTurn { get; internal set; }

    /// <summary>PD non dépensés que le combattant peut garder pour son prochain tour (entraînement « Réserve »).</summary>
    public int KeptDecisionPoints { get; init; }

    /// <summary>PD gardés du tour précédent, ajoutés au début du prochain.</summary>
    public int CarriedDecisionPoints { get; internal set; }

    /// <summary>Parade active : dégâts absorbés avant de toucher les PV.</summary>
    public int Block { get; internal set; }

    public HexCoord Position { get; internal set; }

    /// <summary>Nombre total de pas faits pendant le combat (pour la fatigue, §7.8).</summary>
    public int StepsMoved { get; internal set; }

    public CardPiles Cards { get; }

    /// <summary>Coup préparé qui partira au début de son prochain tour.</summary>
    public PreparedStrike? Prepared { get; internal set; }

    /// <summary>Lance en arrêt, prête pour le premier qui approche.</summary>
    public Brace? Brace { get; internal set; }

    /// <summary>Ce que sa garde rend à qui s'y heurte (jusqu'à son prochain tour).</summary>
    public Riposte? Riposte { get; internal set; }

    /// <summary>Coups préparés d'affilée partis dans le vide : l'IA finit par en tirer la leçon.</summary>
    public int Whiffs { get; internal set; }

    /// <summary>Réaction du joueur à l'attaque qui arrive (§7.11), consommée par le premier coup ennemi.</summary>
    public DefenseOutcome PendingDefense { get; internal set; }

    /// <summary>Enchaînements offensifs connus (§7.11) ; vide pour les monstres.</summary>
    public IReadOnlyList<ComboDefinition> Combos { get; set; } = System.Array.Empty<ComboDefinition>();

    /// <summary>Cartes jouées d'affilée ce tour sur <see cref="ComboTarget"/> (identifiants).</summary>
    public IReadOnlyList<string> ComboChain => ComboChainList;

    /// <summary>Cible de la suite de cartes en cours.</summary>
    public Combatant? ComboTarget { get; internal set; }

    /// <summary>Enchaînement déclenché par la dernière carte, en attente de son QTE.</summary>
    public PendingCombo? PendingCombo { get; internal set; }

    internal List<string> ComboChainList { get; } = new();

    /// <summary>A déclaré sa fuite et attend de voir s'il est touché.</summary>
    public bool IsFleeing { get; internal set; }

    /// <summary>Chef de meute : sa chute fait s.effondrer le moral de ses alliés (§9).</summary>
    public bool IsLeader { get; init; }

    /// <summary>Trop lourd ou trop bien planté pour être repoussé (golem, ogre, dragon…).</summary>
    public bool IsHeavy { get; init; }

    /// <summary>Le feu au sol ne lui fait rien.</summary>
    public bool IsFireproof { get; init; }

    /// <summary>Marche sur les toiles sans s'y prendre (araignées).</summary>
    public bool WalksWebs { get; init; }

    /// <summary>L'arme dans son dos, qu'il peut sortir pendant le combat (<c>null</c> : il n'en a qu'une).</summary>
    public WeaponSet? Reserve { get; set; }

    /// <summary>Il se bat avec l'arme qu'il avait dans le dos au début du combat.</summary>
    public bool UsesReserve { get; private set; }

    /// <summary>On ne change d'arme qu'une fois par tour.</summary>
    public bool SwappedThisTurn { get; internal set; }

    /// <summary>Il vient de changer d'arme : sa prochaine attaque surprend, et frappe plus fort.</summary>
    public bool HasMomentum { get; internal set; }

    /// <summary>Ce que ses compétences apprises changent.</summary>
    public Perks Perks { get; init; } = Perks.None;

    /// <summary>Un ennemi tombé lui a déjà rendu des PD ce tour-ci.</summary>
    public bool TookHeart { get; internal set; }

    /// <summary>Pas faits depuis le début de son tour.</summary>
    public int TurnSteps { get; internal set; }

    /// <summary>Dans une salle sans lumière : il a frappé, on sait où il est jusqu'à son prochain tour.</summary>
    public bool GaveItselfAway { get; internal set; }

    /// <summary>Il a déjà attaqué ce tour-ci.</summary>
    public bool HasAttacked { get; internal set; }

    /// <summary>Attaques jouées ce tour-ci.</summary>
    public int AttacksMade { get; internal set; }

    /// <summary>Il a déjà joué une carte de sa main ce tour-ci.</summary>
    public bool HasPlayed { get; internal set; }

    /// <summary>Il a déjà eu son coup appuyé ce tour-ci (§7.11 bis).</summary>
    public bool HasPressed { get; internal set; }

    /// <summary>Une parade parfaite lui a déjà rendu des PD depuis son dernier tour.</summary>
    public bool HasParried { get; internal set; }

    /// <summary>En garde jusqu'à son prochain tour : lui seul peut parer ou esquiver les coups qui arrivent (§7.11).</summary>
    public bool OnGuard { get; internal set; }

    /// <summary>Il vient de parer : l'adversaire est découvert, son prochain coup peut être appuyé (§7.11 bis).</summary>
    public bool HasOpening { get; internal set; }

    /// <summary>Il a laissé passer un tour sans attaquer : le prochain coup s'en souvient.</summary>
    public bool IsPatient { get; internal set; }

    /// <summary>Cartes de statut qu'il peut encore écarter.</summary>
    public int StatusWards { get; internal set; }

    /// <summary>Coups mortels auxquels il peut encore survivre.</summary>
    public int LastChances { get; internal set; }

    /// <summary>
    /// Ce que l'arme tenue et son fil ajoutent à une carte. Rien pour ce qu'on sort de sa ceinture ou qu'on ramasse : une
    /// pierre se lance pareil, qu'on ait une épée ou un arc.
    /// </summary>
    public int ArmsPower(CardDefinition? card) => card?.ItemId is null ? WeaponPower + Edge : 0;

    /// <summary>Échange l'arme en main et celle du dos, avec leurs cartes et leurs enchaînements.</summary>
    internal void ExchangeWeapons(WeaponSet reserve)
    {
        Cards.ExchangeWith(reserve.Cards);
        Reserve = reserve with { Name = HeldName, Flourish = HeldFlourish, Power = _weaponPower, SpellPower = _spellPower, CritChance = _critChance, Combos = Combos, HasTwoBlades = HasTwoBlades };
        HeldName = reserve.Name;
        HeldFlourish = reserve.Flourish;
        _weaponPower = reserve.Power;
        _spellPower = reserve.SpellPower;
        _critChance = reserve.CritChance;
        Combos = reserve.Combos;
        HasTwoBlades = reserve.HasTwoBlades;
        UsesReserve = !UsesReserve;
        // Le fil donné à la pierre est resté sur l'autre lame.
        Edge = 0;
    }

    /// <summary>Dans une mêlée à trois camps : abattu par l'autre bande. Il ne rapporte alors rien aux joueurs.</summary>
    public bool FellToOthers { get; internal set; }

    /// <summary>Il est d'un groupe qui a son propre meneur : les consignes du héros ne le regardent pas.</summary>
    public bool FollowsCaptain { get; init; }

    /// <summary>Une arme dans chaque main, et le métier pour s'en servir : la seconde attaque du tour coûte moins.</summary>
    public bool HasTwoBlades { get; set; }

    /// <summary>Le geste de l'arme en main, quand on la sort.</summary>
    public Flourish HeldFlourish { get; set; }

    /// <summary>Il a déjà eu son geste : une fois par combat.</summary>
    public bool HasFlourished { get; internal set; }

    /// <summary>Nom de l'arme en main (vide : on ne le dit pas).</summary>
    public string HeldName { get; set; } = string.Empty;

    /// <summary>PD qui manqueront à son prochain tour (tombé à l'eau).</summary>
    public int LostDecisionPoints { get; internal set; }

    /// <summary>Dernier tour où il s'est interposé pour le héros (0 : jamais).</summary>
    public int GuardedRound { get; internal set; }

    /// <summary>Variation du moral pendant ce combat (alliés tombés, blessures, victimes), §7.9.</summary>
    public float MoraleShift { get; internal set; }

    /// <summary>A déjà perdu du moral pour ses PV bas (une seule fois par combat).</summary>
    public bool IsShaken { get; internal set; }

    /// <summary>Profil d'IA ; <c>null</c> pour un personnage contrôlé par un joueur.</summary>
    public AiProfile? Ai { get; internal set; }

    /// <summary>Multiplicateur du coût de déplacement imposé par les statuts en main (ex. Crachat).</summary>
    public int MoveCostMultiplier
    {
        get
        {
            int multiplier = 1;
            foreach (CardInstance card in Cards.Hand)
            {
                multiplier *= System.Math.Max(1, card.Definition.InHandMoveCostMultiplier);
            }

            return multiplier;
        }
    }

    /// <summary>Surcoût des attaques imposé par les statuts en main (ex. Peur).</summary>
    public int AttackCostBonus
    {
        get
        {
            int bonus = 0;
            foreach (CardInstance card in Cards.Hand)
            {
                bonus += card.Definition.InHandAttackCostBonus;
            }

            return bonus;
        }
    }

    public override string ToString() => $"{Name}#{Id}";
}
