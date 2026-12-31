using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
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
/// position dix fois par seconde (<see cref="WalkerMessage"/>). L'hôte simule monstres, groupes,
/// directeur et combats, et diffuse dix fois par seconde un instantané (<see cref="SnapshotMessage"/>).
/// </para>
/// <para>
/// Les messages voyagent en JSON (petits, lisibles dans les journaux, versionnés par
/// <see cref="Version"/>). Un message inconnu ou abîmé est ignoré, jamais fatal.
/// </para>
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "k")]
[JsonDerivedType(typeof(KnockMessage), "knock")]
[JsonDerivedType(typeof(WorldMessage), "world")]
[JsonDerivedType(typeof(TraceMessage), "trace")]
[JsonDerivedType(typeof(HelloMessage), "hello")]
[JsonDerivedType(typeof(WelcomeMessage), "welcome")]
[JsonDerivedType(typeof(OutfitMessage), "outfit")]
[JsonDerivedType(typeof(SnapshotMessage), "snap")]
[JsonDerivedType(typeof(WalkerMessage), "walk")]
[JsonDerivedType(typeof(CreditMessage), "credit")]
[JsonDerivedType(typeof(NoticesMessage), "notices")]
[JsonDerivedType(typeof(FarewellMessage), "farewell")]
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
    public const int Version = 22;

    /// <summary>Port UDP par défaut.</summary>
    public const int DefaultPort = 24680;
}

/// <summary>Invité → hôte, avant de charger quoi que ce soit : il demande à voir le monde.</summary>
/// <param name="ProtocolVersion">Sa version.</param>
/// <param name="HeroId">Son personnage, que ce monde connaît peut-être déjà.</param>
public sealed record KnockMessage(int ProtocolVersion, string HeroId) : NetMessage;

/// <summary>Hôte → invité : son monde, tel qu'il est maintenant (<see cref="WorldVisit.Show"/>).</summary>
/// <param name="World">Le monde.</param>
/// <param name="Memory">Ce que ce monde se rappelle de l'invité ; <c>null</c> : première visite.</param>
/// <param name="Q">Où il arrive (q).</param>
/// <param name="R">Où il arrive (r).</param>
public sealed record WorldMessage(SaveGame World, VisitorSave? Memory, int Q, int R) : NetMessage;

/// <summary>Invité → hôte, à chaque sauvegarde : ce que le monde de l'hôte doit retenir de lui.</summary>
public sealed record TraceMessage(VisitorSave Trace) : NetMessage;

/// <summary>Invité → hôte, une fois dans le monde : qui il est, et ce qu'il emporte au combat.</summary>
public sealed record HelloMessage(int ProtocolVersion, string Name, int Level, int MaxHp, int Hp, int DecisionPoints, List<string> Deck, int Mana = 0, int SpellPower = 0, HeroLook? Look = null, string HeroId = "") : NetMessage;

/// <summary>Hôte → invité : la graine du monde (vérification), l'identifiant réseau de son héros, sa dalle de départ.</summary>
public sealed record WelcomeMessage(int Seed, int HeroNetId, int Q, int R, bool Accepted, string Reason = "", HeroLook? Look = null) : NetMessage;

/// <summary>Dans les deux sens : je viens de changer de tenue.</summary>
public sealed record OutfitMessage(HeroLook Look) : NetMessage;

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
/// <param name="X">Position exacte (x).</param>
/// <param name="Y">Hauteur.</param>
/// <param name="Z">Position exacte (z).</param>
/// <param name="Yaw">Vers où il regarde (rad).</param>
/// <param name="Wary">Vigilance d'un monstre, de 0 à 1.</param>
/// <param name="Alerted">Il a repéré quelqu'un.</param>
/// <param name="Sneaking">Il est accroupi.</param>
/// <param name="Room">La salle où il se tient ; vide : dehors.</param>
public sealed record NetEntity(int Id, NetEntityKind Kind, string Type, string Name, int Q, int R, int Hp, int Level, bool Busy, float X = 0, float Y = 0, float Z = 0, float Yaw = 0, float Wary = 0, bool Alerted = false, bool Sneaking = false, string Room = "");

/// <summary>Hôte → invité, dix fois par seconde : l'état du monde autour, et son horloge (elle saute quand l'hôte dort).</summary>
public sealed record SnapshotMessage(double PlaySeconds, List<NetEntity> Entities) : NetMessage;

/// <summary>Invité → hôte, dix fois par seconde en surface : où est son héros, et le bruit qu'il fait.</summary>
/// <param name="X">Position (x).</param>
/// <param name="Y">Hauteur.</param>
/// <param name="Z">Position (z).</param>
/// <param name="Yaw">Vers où il regarde (rad).</param>
/// <param name="Pace">Son allure : les monstres le voient et l'entendent comme l'autre.</param>
/// <param name="Hp">Points de vie.</param>
/// <param name="Room">La salle où il se tient ; vide : dehors.</param>
/// <param name="Away">Au village, dans un menu… : on ne l'attaque pas.</param>
/// <param name="Hushed">Le vent emporte son bruit et son odeur (bénédiction de la Siffleuse, la sienne).</param>
public sealed record WalkerMessage(float X, float Y, float Z, float Yaw, HeroPace Pace, int Hp, string Room = "", bool Away = false, bool Hushed = false) : NetMessage;

/// <summary>Hôte → invité : un exploit fait à deux avance aussi ses contrats.</summary>
/// <param name="Kind">Genre de contrat.</param>
/// <param name="Target">Sa cible.</param>
/// <param name="Times">Combien de fois.</param>
/// <param name="Spoil">L'arme reprise à un alpha que l'invité a tué seul.</param>
public sealed record CreditMessage(QuestKind Kind, string Target, int Times, Spoil? Spoil = null) : NetMessage;

/// <summary>Une annonce née du monde de l'hôte.</summary>
/// <param name="Quest">Le contrat.</param>
/// <param name="Goal">Ce qu'il demande, écrit par l'hôte : l'invité ne connaît pas ses populations.</param>
/// <param name="Q">Où aller (q), si on le sait.</param>
/// <param name="R">Où aller (r).</param>
public sealed record PostedQuest(QuestDefinition Quest, string Goal, int? Q = null, int? R = null);

/// <summary>Hôte → invité, quand elles changent : toutes les annonces nées du monde.</summary>
public sealed record NoticesMessage(List<PostedQuest> Posted) : NetMessage;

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

/// <summary>Hôte → invité : on le raccompagne. Il laisse sa trace et rentre chez lui.</summary>
public sealed record FarewellMessage : NetMessage;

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

/// <summary>Hôte → invité : sa part d'un coffre ouvert à deux, un noyau que le sort lui a donné, ou les cartes d'une expédition finie ensemble.</summary>
public sealed record SpoilsMessage(string Title, Dictionary<string, int> Items, int Copper, string Den = "", List<string>? Cards = null) : NetMessage;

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
public sealed record LoneFightMessage(List<LoneFoe> Foes, bool HeroFirst, bool Shadow = false) : NetMessage;

/// <summary>Ce qu'un monstre est devenu.</summary>
public sealed record LoneFate(int Id, int Hp, bool Gone);

/// <summary>Invité → hôte : son combat est fini. Sans aucun monstre : il n'a pas pu avoir lieu.</summary>
public sealed record LoneFightOverMessage(List<LoneFate> Fates, bool Fell) : NetMessage;

/// <summary>Encodage des messages pour le transport.</summary>
public static class NetCodec
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>
    /// Au-delà, on compresse : un paquet plus gros que 1 392 octets voyage en morceaux, et un seul morceau perdu perd tout.
    /// </summary>
    private const int CompressFrom = 900;

    /// <summary>Un message compressé commence par cet octet ; un message en clair, par une accolade.</summary>
    private const byte Compressed = 1;

    /// <summary>Taille maximale d'un message décompressé : au-delà, il ne vient pas de notre jeu.</summary>
    private const int MaxBytes = 16 * 1024 * 1024;

    public static byte[] Encode(NetMessage message)
    {
        byte[] json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, Options));
        if (json.Length < CompressFrom)
        {
            return json;
        }

        using var packed = new MemoryStream();
        packed.WriteByte(Compressed);
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(json);
        }

        return packed.ToArray();
    }

    private static byte[] Inflate(byte[] bytes)
    {
        using var deflate = new DeflateStream(new MemoryStream(bytes, 1, bytes.Length - 1), CompressionMode.Decompress);
        using var json = new MemoryStream();
        var buffer = new byte[8192];
        for (int read; (read = deflate.Read(buffer)) > 0;)
        {
            if (json.Length + read > MaxBytes)
            {
                throw new InvalidDataException("Message trop gros.");
            }

            json.Write(buffer, 0, read);
        }

        return json.ToArray();
    }

    /// <summary>Message décodé, ou <c>null</c> s'il est illisible.</summary>
    public static NetMessage? Decode(byte[] bytes)
    {
        try
        {
            return JsonSerializer.Deserialize<NetMessage>(bytes.Length > 0 && bytes[0] == Compressed ? Inflate(bytes) : bytes, Options);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException or InvalidDataException)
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
    public const int InterestRadius = 10;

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
