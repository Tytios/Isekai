using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Network;

/// <summary>
/// Protocole du multijoueur à deux (notes de conception §12) : messages échangés entre l'hôte, qui
/// fait tourner le monde, et l'invité. Indépendant du transport (ENet aujourd'hui, Steam plus tard).
/// </summary>
/// <remarks>
/// <para>
/// Modèle « hôte autoritaire, invité maître de sa marche » : l'invité génère le même terrain que
/// l'hôte (même graine, monde en chunks déterministe) et déplace son héros lui-même ; il envoie sa
/// position à chaque pas (<see cref="PositionMessage"/>). L'hôte simule monstres, groupes,
/// directeur et combats, et diffuse dix fois par seconde un instantané (<see cref="SnapshotMessage"/>).
/// </para>
/// <para>
/// Les messages voyagent en JSON (petits, lisibles dans les journaux, versionnés par
/// <see cref="Version"/>). Un message inconnu ou abîmé est ignoré, jamais fatal.
/// </para>
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "k")]
[JsonDerivedType(typeof(HelloMessage), "hello")]
[JsonDerivedType(typeof(WelcomeMessage), "welcome")]
[JsonDerivedType(typeof(SnapshotMessage), "snap")]
[JsonDerivedType(typeof(PositionMessage), "pos")]
[JsonDerivedType(typeof(CombatReportMessage), "report")]
[JsonDerivedType(typeof(NoticeMessage), "notice")]
[JsonDerivedType(typeof(DescentMessage), "descent")]
[JsonDerivedType(typeof(FollowMessage), "follow")]
[JsonDerivedType(typeof(DelverMessage), "delver")]
[JsonDerivedType(typeof(DenSnapshotMessage), "den")]
[JsonDerivedType(typeof(StrikeMessage), "strike")]
[JsonDerivedType(typeof(SpoilsMessage), "spoils")]
[JsonDerivedType(typeof(FightOpenMessage), "fight")]
[JsonDerivedType(typeof(FightJoinMessage), "fjoin")]
[JsonDerivedType(typeof(FightStepMessage), "fstep")]
[JsonDerivedType(typeof(FightAskMessage), "fask")]
[JsonDerivedType(typeof(FightPlanMessage), "fplan")]
[JsonDerivedType(typeof(FightReadyMessage), "fready")]
[JsonDerivedType(typeof(FightThreatMessage), "fthreat")]
[JsonDerivedType(typeof(FightLeaveMessage), "fleave")]
[JsonDerivedType(typeof(FighterMessage), "fighter")]
[JsonDerivedType(typeof(LoneFightMessage), "lone")]
[JsonDerivedType(typeof(LoneFightOverMessage), "lonend")]
public abstract record NetMessage
{
    /// <summary>Version du protocole : l'hôte refuse un invité d'une autre version.</summary>
    public const int Version = 5;

    /// <summary>Port UDP par défaut.</summary>
    public const int DefaultPort = 24680;
}

/// <summary>Invité → hôte, à la connexion : qui il est, et ce qu'il emporte au combat.</summary>
public sealed record HelloMessage(int ProtocolVersion, string Name, int Level, int MaxHp, int Hp, int DecisionPoints, List<string> Deck, int Mana = 0, int SpellPower = 0, HeroLook? Look = null) : NetMessage;

/// <summary>Hôte → invité : la graine du monde (vérification), l'identifiant réseau de son héros, sa dalle de départ.</summary>
public sealed record WelcomeMessage(int Seed, int HeroNetId, int Q, int R, bool Accepted, string Reason = "", HeroLook? Look = null) : NetMessage;

/// <summary>Ce que montre l'instantané : le héros de l'hôte, un monstre, un groupe d'aventuriers.</summary>
public enum NetEntityKind
{
    Hero,
    Monster,
    Party,
}

/// <summary>Une créature du monde dans un instantané.</summary>
/// <param name="Id">Identifiant réseau (stable tant qu'elle vit).</param>
/// <param name="Kind">Héros, monstre ou groupe.</param>
/// <param name="Type">Espèce du monstre, ou modèles des membres du groupe séparés par des virgules.</param>
/// <param name="Name">Nom affiché (titre de vétéran compris).</param>
/// <param name="Q">Dalle (q).</param>
/// <param name="R">Dalle (r).</param>
/// <param name="Hp">Points de vie.</param>
/// <param name="Level">Niveau.</param>
/// <param name="Busy">Pris dans un combat.</param>
public sealed record NetEntity(int Id, NetEntityKind Kind, string Type, string Name, int Q, int R, int Hp, int Level, bool Busy);

/// <summary>Hôte → invité, dix fois par seconde : l'état du monde autour.</summary>
public sealed record SnapshotMessage(double Time, double Hour, List<NetEntity> Entities) : NetMessage;

/// <summary>Invité → hôte, à chaque pas : la dalle où se trouve son héros.</summary>
public sealed record PositionMessage(int Q, int R, int Hp) : NetMessage;

/// <summary>Hôte → invité : l'issue d'un combat où son héros était engagé.</summary>
/// <param name="Text">Récit court.</param>
/// <param name="Won">Victoire.</param>
/// <param name="Hp">Points de vie restants (pleins s'il est tombé : il se réveille au village).</param>
/// <param name="Xp">XP de personnage gagnée.</param>
/// <param name="Fell">Le héros est tombé : il doit retourner au village.</param>
/// <param name="Mana">Mana restant (sans effet si son noyau dort).</param>
/// <param name="Casts">Sorts lancés : ils font grandir sa magie.</param>
/// <param name="Loot">Sa part du butin, tirée au sort comme celle des autres.</param>
/// <param name="Cards">Ce qu'ont gagné les cartes qu'il a jouées.</param>
/// <param name="Retreat">Le combat a été fui : sous terre, on se retrouve à l'entrée.</param>
public sealed record CombatReportMessage(string Text, bool Won, int Hp, int Xp, bool Fell, int Mana = 0, int Casts = 0, Dictionary<string, int>? Loot = null, Dictionary<string, CardReward>? Cards = null, bool Retreat = false) : NetMessage;

/// <summary>Hôte → invité : une nouvelle à afficher (rumeur, annonce de la guilde…).</summary>
public sealed record NoticeMessage(string Title, string Text) : NetMessage;

/// <summary>
/// Hôte → invité : il est descendu sous terre, ou il en est remonté. L'adresse suffit : l'invité creuse les mêmes salles
/// de son côté, à partir de la même graine.
/// </summary>
/// <param name="Den">Le souterrain ; <c>null</c> : l'hôte est remonté, l'entrée ne mène plus nulle part.</param>
/// <param name="Place">Nom du lieu.</param>
/// <param name="Host">Nom du héros qui s'y trouve.</param>
/// <param name="Q">Dalle de l'entrée (q).</param>
/// <param name="R">Dalle de l'entrée (r).</param>
public sealed record DescentMessage(DenAddress? Den, string Place = "", string Host = "", int Q = 0, int R = 0) : NetMessage;

/// <summary>
/// Invité → hôte : il demande à descendre le rejoindre, ou il remonte seul. L'hôte répond par le même message quand la
/// voie est libre.
/// </summary>
/// <param name="Below">Il descend.</param>
/// <param name="Q">Sa dalle (q).</param>
/// <param name="R">Sa dalle (r).</param>
public sealed record FollowMessage(bool Below, int Q = 0, int R = 0) : NetMessage;

/// <summary>Invité → hôte, dix fois par seconde sous terre : où il est, et le bruit qu'il fait.</summary>
/// <param name="X">Position sur le plan (x).</param>
/// <param name="Y">Position sur le plan (z).</param>
/// <param name="Yaw">Vers où il regarde (rad).</param>
/// <param name="Pace">Son allure : les gardes le voient et l'entendent comme l'autre.</param>
/// <param name="Hp">Points de vie.</param>
public sealed record DelverMessage(float X, float Y, float Yaw, HeroPace Pace, int Hp) : NetMessage;

/// <summary>Quelqu'un, dans le souterrain.</summary>
/// <param name="Id">Identifiant réseau.</param>
/// <param name="Kind">Le héros de l'hôte, un garde, ou un membre du groupe rencontré en bas.</param>
/// <param name="Type">Espèce, ou modèle de l'aventurier.</param>
/// <param name="Name">Nom affiché.</param>
/// <param name="X">Position sur le plan (x).</param>
/// <param name="Y">Position sur le plan (z).</param>
/// <param name="Yaw">Vers où il regarde (rad).</param>
/// <param name="Level">Niveau.</param>
/// <param name="Posture">Ce qu'il fait (assis, penché…) ; <c>null</c> : debout.</param>
/// <param name="Wary">Vigilance d'un garde, de 0 à 1.</param>
/// <param name="Alerted">Il a donné l'alarme.</param>
/// <param name="Asleep">Il dort : ses sens sont émoussés.</param>
/// <param name="Sneaking">Il est accroupi.</param>
public sealed record DenFigure(int Id, NetEntityKind Kind, string Type, string Name, float X, float Y, float Yaw, int Level, string? Posture = null, float Wary = 0, bool Alerted = false, bool Asleep = false, bool Sneaking = false);

/// <summary>Hôte → invité, dix fois par seconde tant qu'il est en bas.</summary>
/// <param name="Figures">Tous ceux qui s'y trouvent, sauf lui.</param>
/// <param name="Fighting">Un combat est en cours : les deux héros y sont, personne ne marche.</param>
public sealed record DenSnapshotMessage(List<DenFigure> Figures, bool Fighting) : NetMessage;

/// <summary>Invité → hôte : il frappe ce garde.</summary>
public sealed record StrikeMessage(int Target) : NetMessage;

/// <summary>Hôte → invité : sa part d'un coffre ouvert à deux, ou un noyau que le sort lui a donné.</summary>
public sealed record SpoilsMessage(string Title, Dictionary<string, int> Items, int Copper) : NetMessage;

// ───────────────────────────── Un combat sur deux écrans ─────────────────────────────

/// <summary>
/// Hôte → invité : un combat s'ouvre, son héros y est. L'invité remonte le même combat chez lui ; ensuite, seuls les gestes
/// voyagent (<see cref="FightStepMessage"/>).
/// </summary>
/// <param name="Sheet">Le combat, avant la préparation.</param>
/// <param name="You">Identifiant de son héros.</param>
/// <param name="Preparation">Durée de la préparation (s) ; <c>null</c> : celle des règles.</param>
/// <param name="Starts">Cases de départ proposées à son héros (q, r, q, r…).</param>
public sealed record FightOpenMessage(FightSheet Sheet, int You, double? Preparation, List<int> Starts) : NetMessage;

/// <summary>Hôte → invité, pendant la préparation : un renfort arrive.</summary>
public sealed record FightJoinMessage(FighterSheet Fighter, int After) : NetMessage;

/// <summary>De celui qui mène le combat vers l'autre : un geste vient d'être accompli.</summary>
/// <param name="Step">Le geste.</param>
/// <param name="Digest">Empreinte du combat juste après : si l'autre n'a pas la même, les deux écrans ont divergé.</param>
public sealed record FightStepMessage(CombatStep Step, int Digest) : NetMessage;

/// <summary>Invité → hôte : ce que son joueur vient de décider (case de départ, consigne, parade, enchaînement).</summary>
public sealed record FightAskMessage(CombatStep Step) : NetMessage;

/// <summary>Dans les deux sens : la file d'actions que l'autre compose, à montrer. Validée, elle se jouera.</summary>
public sealed record FightPlanMessage(int Round, List<CombatStep> Steps, bool Ready) : NetMessage;

/// <summary>Dans les deux sens : prêt à commencer, sans attendre la fin de la préparation.</summary>
public sealed record FightReadyMessage : NetMessage;

/// <summary>Hôte → invité : cet ennemi va frapper son héros avec cette carte ; à lui de réagir (§7.11).</summary>
public sealed record FightThreatMessage(CardStep Blow) : NetMessage;

/// <summary>Dans les deux sens : son écran ne suit plus ce combat. Le jeu finit à la place de l'invité.</summary>
public sealed record FightLeaveMessage : NetMessage;

/// <summary>Invité → hôte : sa fiche de combat, renvoyée à chaque changement d'équipement, de deck ou de niveau.</summary>
public sealed record FighterMessage(FighterSheet Sheet) : NetMessage;

/// <summary>Un monstre que l'invité affronte sans l'hôte.</summary>
public sealed record LoneFoe(int Id, string Type, string Name, int Hp, int LevelBonus, float Toughness);

/// <summary>Hôte → invité : ces monstres sont sur lui, et l'hôte est loin. Il mène son combat seul, comme en solo.</summary>
public sealed record LoneFightMessage(List<LoneFoe> Foes, bool HeroFirst) : NetMessage;

/// <summary>Ce qu'un monstre est devenu.</summary>
public sealed record LoneFate(int Id, int Hp, bool Gone);

/// <summary>Invité → hôte : son combat est fini. Sans aucun monstre : il n'a pas pu avoir lieu.</summary>
public sealed record LoneFightOverMessage(List<LoneFate> Fates, bool Fell) : NetMessage;

/// <summary>Encodage des messages pour le transport.</summary>
public static class NetCodec
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static byte[] Encode(NetMessage message) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, Options));

    /// <summary>Message décodé, ou <c>null</c> s'il est illisible.</summary>
    public static NetMessage? Decode(byte[] bytes)
    {
        try
        {
            return JsonSerializer.Deserialize<NetMessage>(bytes, Options);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>Règles du jeu à deux.</summary>
public static class CoopRules
{
    /// <summary>Distance (dalles) à laquelle l'autre joueur se joint au combat de l'hôte.</summary>
    public const int JoinRange = 2;

    /// <summary>Intervalle (s) entre deux instantanés.</summary>
    public const double SnapshotInterval = 0.1;

    /// <summary>Rayon (dalles) autour de l'invité dans lequel l'hôte lui envoie les créatures.</summary>
    public const int InterestRadius = 14;

    /// <summary>
    /// Portée (m) d'un coup porté par l'invité sous terre. Un peu plus que la sienne : l'hôte le voit là où il était au
    /// dernier message.
    /// </summary>
    public const float StrikeReach = 4.2f;

    /// <summary>L'invité est-il assez près de l'entrée pour suivre l'hôte ?</summary>
    public static bool CanFollow(HexCoord guest, HexCoord entrance) => guest.DistanceTo(entrance) <= JoinRange;

    /// <summary>Vrai si l'hôte accepte cet invité (même version, une seule place).</summary>
    public static (bool Accepted, string Reason) Admit(HelloMessage hello, int guests)
        => hello.ProtocolVersion != NetMessage.Version ? (false, $"Version différente (hôte {NetMessage.Version}, invité {hello.ProtocolVersion}).")
            : guests >= 1 ? (false, "La partie est pleine (deux joueurs au plus).")
            : hello.Deck.Count == 0 ? (false, "Héros sans cartes.")
            : (true, string.Empty);
}
