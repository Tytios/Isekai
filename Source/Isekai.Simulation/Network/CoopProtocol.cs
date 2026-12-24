using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Isekai.Simulation.Heroes;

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
public abstract record NetMessage
{
    /// <summary>Version du protocole : l'hôte refuse un invité d'une autre version.</summary>
    public const int Version = 3;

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
public sealed record CombatReportMessage(string Text, bool Won, int Hp, int Xp, bool Fell, int Mana = 0, int Casts = 0) : NetMessage;

/// <summary>Hôte → invité : une nouvelle à afficher (rumeur, annonce de la guilde…).</summary>
public sealed record NoticeMessage(string Title, string Text) : NetMessage;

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

    /// <summary>Vrai si l'hôte accepte cet invité (même version, une seule place).</summary>
    public static (bool Accepted, string Reason) Admit(HelloMessage hello, int guests)
        => hello.ProtocolVersion != NetMessage.Version ? (false, $"Version différente (hôte {NetMessage.Version}, invité {hello.ProtocolVersion}).")
            : guests >= 1 ? (false, "La partie est pleine (deux joueurs au plus).")
            : hello.Deck.Count == 0 ? (false, "Héros sans cartes.")
            : (true, string.Empty);
}
