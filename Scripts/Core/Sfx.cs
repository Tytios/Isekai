namespace Isekai.Core;

/// <summary>Bruitages enregistrés du monde et du combat (<c>Assets/Sfx/Field</c>).</summary>
/// <remarks>
/// Les ressources <c>.tres</c> gardent le numéro du bruitage : une nouvelle valeur s'ajoute à la fin,
/// jamais au milieu, sinon une herbe cueillie se met à sonner comme un coup critique.
/// </remarks>
public enum Sfx
{
    StepGrass,
    StepStone,
    StepWood,

    // Gestes : l'arme fend l'air, le sort se prépare.
    Swing,
    SwingLight,
    SwingHeavy,
    BowShot,
    CastFire,
    CastFrost,
    CastArcane,

    // Impacts : ce qui frappe. Le corps touché ajoute sa propre couche (Body…).
    Hit,
    Heavy,
    Crit,
    HitBlade,
    HitDagger,
    HitAxe,
    HitStaff,
    HitArrow,
    HitBite,
    HitFire,
    HitFrost,
    HitArcane,
    HitVenom,
    BodySlime,
    BodyBone,
    BodyStone,
    BodyGhost,
    Block,

    /// <summary>Le héros encaisse un coup (voix).</summary>
    Hurt,
    Death,
    Fall,
    Chop,
    Mine,
    Pluck,
    Coins,
    Equip,
    Drink,
    Eat,
    Bandage,
    Page,
    Glass,
    Craft,
    LevelUp,
    Gong,
    PaperRip,
    PaperTouch,

    // Cueillette : les feuilles qu'on écarte, la tige qui cède (Pluck), la sacoche qu'on referme.
    Rustle,
    Stow,

    /// <summary>Une chope se pose sur le bois.</summary>
    MugDown,
    Laugh,
    Applause,
    DiceShake,
    DiceThrow,

    // L'eau : ce qui y tombe, le bouchon qui s'y pose, le poisson qui tire, le fil qu'on ramène.
    Splash,
    Plop,
    FishPull,
    Reel,
}

/// <summary>Ce qui frappe : décide du bruit du geste et de celui de l'impact.</summary>
public enum StrikeSound
{
    /// <summary>D'après la famille de la carte.</summary>
    Auto,
    Fist,
    Blade,
    Dagger,
    Axe,
    Staff,
    Arrow,
    Bite,
    Fire,
    Frost,
    Arcane,
    Venom,
}

/// <summary>De quoi est faite une créature : ce qu'on entend sous l'arme qui la touche.</summary>
public enum BodySound
{
    Flesh,
    Slime,
    Bone,
    Stone,
    Ghost,
}

/// <summary>Occasions où une créature donne de la voix (<c>Assets/Sfx/Voices/espèce_occasion_1.ogg</c>).</summary>
public enum VoiceCue
{
    Attack,
    Hurt,
    Death,
    Alert,
}
