using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>
/// Une carte, éditable dans l'inspecteur de Godot (fichiers <c>Data/Cards/*.tres</c>).
/// Ajouter une carte = créer une ressource et y empiler des effets, sans programmer.
/// </summary>
[GlobalClass]
public partial class CardResource : Resource
{
    // Une définition par niveau, créée à la demande et partagée (voir ToDefinition).
    private readonly Dictionary<(int Level, bool Dead, string? Trait), CardDefinition> _definitions = new();

    [ExportGroup("Identité")]
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Texte de la carte. <c>{dmg}</c> et <c>{block}</c> sont remplacés par les valeurs du niveau.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    [Export]
    public CardKind Kind { get; set; } = CardKind.Attack;

    /// <summary>
    /// Famille de l'arme qui donne la carte (« sword », « bow », « shield »… ; §7.1). Vide : carte
    /// sans arme (compétence, statut). Une hybride nomme ses deux familles : « sword+shield ».
    /// </summary>
    [Export]
    public string Family { get; set; } = string.Empty;

    /// <summary>Objet du sac consommé en la jouant (carte de consommable, à la ceinture).</summary>
    [Export]
    public string ItemId { get; set; } = string.Empty;

    [ExportGroup("Règles")]
    [Export]
    public CardTargeting Targeting { get; set; } = CardTargeting.Enemy;

    [Export(PropertyHint.Range, "0,20")]
    public int Cost { get; set; } = 4;

    /// <summary>Mana consommé par le héros (les mages nés avec le don ne le comptent pas).</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int ManaCost { get; set; }

    [Export(PropertyHint.Range, "0,12")]
    public int MinRange { get; set; } = 1;

    [Export(PropertyHint.Range, "0,12")]
    public int MaxRange { get; set; } = 1;

    [Export]
    public bool RequiresLineOfSight { get; set; } = true;

    [Export]
    public bool EndsTurn { get; set; }

    [Export]
    public bool ExhaustOnPlay { get; set; }

    [Export]
    public Godot.Collections.Array<CardEffectResource> Effects { get; set; } = new();

    /// <summary>Garde ou coup préparé de l'arme : jamais dans le deck ni dans la pioche, à choisir à chaque tour (§7.11 bis).</summary>
    [Export]
    public bool IsStance { get; set; }

    /// <summary>Chance de coup critique en plus, sur 100 (coup dans le dos).</summary>
    [Export(PropertyHint.Range, "0,100")]
    public int CritBonus { get; set; }

    [ExportGroup("Statut en main")]
    [Export(PropertyHint.Range, "1,4")]
    public int InHandMoveCostMultiplier { get; set; } = 1;

    [Export(PropertyHint.Range, "0,5")]
    public int InHandAttackCostBonus { get; set; }

    [Export(PropertyHint.Range, "0,20")]
    public int InHandDamagePerTurn { get; set; }

    /// <summary>Animation du lanceur quand la carte est jouée (vide = aucune).</summary>
    [ExportGroup("Affichage")]
    [Export]
    public string AnimationName { get; set; } = string.Empty;

    /// <summary>Bruit du coup ; « Auto » : d'après la famille d'arme.</summary>
    [Export]
    public Isekai.Core.StrikeSound Strike { get; set; }

    /// <summary>Bruit du coup, famille d'arme comprise.</summary>
    public Isekai.Core.StrikeSound StrikeOrFamily => Strike != Isekai.Core.StrikeSound.Auto ? Strike : Family.Split('+')[0] switch
    {
        "sword" => Isekai.Core.StrikeSound.Blade,
        "dagger" => Isekai.Core.StrikeSound.Dagger,
        "axe" => Isekai.Core.StrikeSound.Axe,
        "lance" => Isekai.Core.StrikeSound.Dagger,
        "staff" => Isekai.Core.StrikeSound.Staff,
        "bow" => Isekai.Core.StrikeSound.Arrow,
        "magic" => Isekai.Core.StrikeSound.Arcane,
        _ => Isekai.Core.StrikeSound.Fist,
    };

    /// <summary>Illustration de la carte (portrait 2:3, <c>Assets/CardArt/</c>) ; vide = carte sans image.</summary>
    [Export]
    public Texture2D? Illustration { get; set; }

    /// <summary>Animation quand l'effet différé se déclenche (coup préparé).</summary>
    [Export]
    public string DelayedAnimationName { get; set; } = string.Empty;

    /// <summary>Niveau de carte à partir duquel elle peut évoluer (0 = jamais).</summary>
    [ExportGroup("Évolution")]
    [Export(PropertyHint.Range, "0,10")]
    public int EvolutionLevel { get; set; }

    /// <summary>
    /// Branche conditionnelle (§7.2) : pour obtenir CETTE carte par évolution, la carte d'origine
    /// doit avoir été jouée autant de fois depuis une hauteur, sur une cible en contrebas.
    /// </summary>
    [Export(PropertyHint.Range, "0,50")]
    public int RequiredHighUses { get; set; }

    /// <summary>Les branches d'évolution proposées au feu de camp (§7.2) : des CardResource.</summary>
    /// <remarks>
    /// Typé <c>Resource</c> et non <c>CardResource</c> exprès : en C#, une ressource qui contient un
    /// tableau typé de sa propre classe garde son script chargé à la fermeture du jeu
    /// (« resources still in use at exit »). Utiliser <see cref="EvolutionCards"/>.
    /// </remarks>
    [Export]
    public Godot.Collections.Array<Resource> Evolutions { get; set; } = new();

    /// <summary>Carte dont celle-ci est une version : les enchaînements la reconnaissent toujours.</summary>
    [Export]
    public string Origin { get; set; } = string.Empty;

    /// <summary>La voie choisie (0 : carte d'origine) : elle teinte l'illustration et la lueur du parchemin.</summary>
    [Export(PropertyHint.Range, "0,3")]
    public int Path { get; set; }

    /// <summary>Cette carte, ou une de ses versions, est-elle dans la liste ?</summary>
    public bool IsAmong(IReadOnlyCollection<string> ids) => WithEvolutions().Any(c => ids.Contains(c.Id));

    /// <summary>Un sort : il demande du mana, et un noyau éveillé.</summary>
    public bool IsMagic => Family.Split('+').Contains(Isekai.Simulation.Progression.Loadout.MagicFamily);

    /// <summary>Prix d'une carte à jouer : « 4 PD », ou « 4 PD · 1 MANA ».</summary>
    public string CostText(int cost) => ManaCost > 0 ? $"{cost} PD  ·  {ManaCost} MANA" : $"{cost} PD";

    /// <summary>Les évolutions valides de la carte.</summary>
    public IEnumerable<CardResource> EvolutionCards => Evolutions.OfType<CardResource>();

    /// <summary>La carte a atteint le niveau d'évolution.</summary>
    public bool CanEvolve(int level) => EvolutionLevel > 0 && EvolutionCards.Any() && level >= EvolutionLevel;

    /// <summary>
    /// Description au niveau donné, valeurs comprises. <paramref name="power"/> : ce qu'ajoutent le
    /// porteur et son arme aux dégâts ; <paramref name="mastered"/> : ce que son
    /// expérience fait d'un coup de base (en combat, la carte annonce ce qu'elle fera vraiment).
    /// </summary>
    public string Describe(int level = 1, int power = 0, System.Func<int, int>? mastered = null)
    {
        var values = new Dictionary<string, int>();
        foreach (CardEffectResource effect in Effects)
        {
            effect.AddDescriptionValues(level, values);
        }

        if (values.TryGetValue("dmg", out int damage))
        {
            values["dmg"] = (mastered?.Invoke(damage) ?? damage) + power;
        }

        string text = Description;
        foreach ((string key, int value) in values)
        {
            text = text.Replace("{" + key + "}", key == "dmg" ? DamageSpread.Text(value, DamageSpread.Of(Family)) : value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return text;
    }

    /// <summary>
    /// Définition pour la simulation, au niveau donné. Mise en cache : une ressource chargée est
    /// partagée, donc toutes les cartes « Coup droit » de niveau 2 pointent vers la même définition
    /// (l'affichage s'en sert pour retrouver la ressource d'une carte).
    /// </summary>
    /// <param name="level">Niveau de la carte.</param>
    /// <param name="dead">Carte « morte » : son arme n'est pas portée (§7.1).</param>
    /// <param name="trait">Trait gravé dans la carte.</param>
    public CardDefinition ToDefinition(int level = 1, bool dead = false, CardTrait? trait = null)
    {
        level = System.Math.Max(1, level);
        if (!_definitions.TryGetValue((level, dead, trait?.Id), out CardDefinition? definition))
        {
            definition = Build(level, dead, trait);
            _definitions[(level, dead, trait?.Id)] = definition;
        }

        return definition;
    }

    /// <summary>Cette carte et toutes ses évolutions, récursivement (pour retrouver une carte par son identifiant).</summary>
    public IEnumerable<CardResource> WithEvolutions()
        => EvolutionCards.SelectMany(e => e.WithEvolutions()).Prepend(this);

    /// <summary>La ligne qu'un trait ajoute au bas de la carte.</summary>
    public static string Engraving(CardTrait? trait) => trait is null ? string.Empty : $"\n◆ {trait.Text}";

    private CardDefinition Build(int level, bool dead, CardTrait? trait) => new()
    {
        Id = Id,
        Origin = Origin,
        Name = Name,
        Level = level,
        Description = (dead ? "ARME NON PORTÉE : injouable.\n" : string.Empty) + Describe(level) + Engraving(trait),
        IsDead = dead,
        ItemId = ItemId.Length > 0 ? ItemId : null,
        Kind = Kind,
        Targeting = Targeting,
        Cost = Cost,
        MinRange = MinRange,
        MaxRange = MaxRange,
        RequiresLineOfSight = RequiresLineOfSight,
        EndsTurn = EndsTurn,
        ExhaustOnPlay = ExhaustOnPlay,
        IsMagic = IsMagic,
        ManaCost = ManaCost,
        IsStance = IsStance,
        CritBonus = CritBonus + (trait?.CritBonus ?? 0),
        Trait = trait,
        Spread = DamageSpread.Of(Family),
        Effects = trait?.Engrave(Effects.Select(e => e.ToEffect(level)).ToArray()) ?? Effects.Select(e => e.ToEffect(level)).ToArray(),
        InHandMoveCostMultiplier = InHandMoveCostMultiplier,
        InHandAttackCostBonus = InHandAttackCostBonus,
        InHandDamagePerTurn = InHandDamagePerTurn,
    };
}
