using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Living;

/// <summary>Un morceau de souterrain posé au bout du précédent.</summary>
/// <param name="Model">Nom du modèle (<c>den_room_a</c>…).</param>
/// <param name="At">Position au sol : le centre d'une salle, l'entrée d'un couloir.</param>
/// <param name="Yaw">Orientation (rad) ; à 0, on s'enfonce vers −Z.</param>
public sealed record DenPiece(string Model, Vector2 At, float Yaw);

/// <summary>Un objet posé dans le souterrain.</summary>
/// <param name="Model">Nom du modèle.</param>
/// <param name="At">Position au sol.</param>
/// <param name="Yaw">Orientation (rad).</param>
/// <param name="Radius">Place qu'il prend ; 0 : on marche dessus.</param>
public sealed record DenProp(string Model, Vector2 At, float Yaw, float Radius);

/// <summary>Ce que fait un bandit quand il croit que personne ne vient.</summary>
public enum DenTask
{
    /// <summary>Il joue aux dés, assis.</summary>
    Dice,

    /// <summary>Il boit, assis.</summary>
    Drink,

    /// <summary>Il fouille un sac ou une caisse, penché dessus.</summary>
    Rummage,

    /// <summary>Il se tient là, l'esprit ailleurs.</summary>
    Idle,

    /// <summary>Il fait le guet : il regarde tantôt d'un côté, tantôt de l'autre.</summary>
    Watch,

    /// <summary>Il dort sur son siège.</summary>
    Doze,
}

/// <summary>Le poste d'un bandit : où il est, ce qu'il y fait, et ce qu'il regarde.</summary>
/// <param name="At">Position au sol.</param>
/// <param name="Yaw">Vers où il regarde (rad).</param>
/// <param name="Task">Ce qu'il fait.</param>
/// <param name="Other">L'autre côté que surveille un guetteur (rad).</param>
public sealed record DenPost(Vector2 At, float Yaw, DenTask Task, float Other = 0)
{
    /// <summary>Un guetteur regarde ailleurs pendant tout ce temps…</summary>
    public const double AwaySeconds = 7;

    /// <summary>… puis vers l'entrée pendant celui-ci.</summary>
    public const double WatchSeconds = 4;

    /// <summary>Où il regarde à cet instant.</summary>
    /// <param name="time">Horloge du monde, en secondes.</param>
    public float LooksAt(double time) => Task == DenTask.Watch && time % (AwaySeconds + WatchSeconds) >= AwaySeconds ? Other : Yaw;
}

/// <summary>Qui occupe un souterrain : ses murs et son mobilier en dépendent.</summary>
/// <remarks>Le numéro est écrit dans les données et part chez l'autre joueur : une valeur nouvelle s'ajoute à la fin.</remarks>
public enum DenStyle
{
    /// <summary>Un repaire de bandits.</summary>
    Bandits,

    /// <summary>Des grottes où des créatures ont fait leur camp.</summary>
    Camp,

    /// <summary>Un nid : des cocons, rien d'humain.</summary>
    Nest,

    /// <summary>Des salles bâties, avec des statues et des lampes froides.</summary>
    Garrison,

    /// <summary>Une citerne : des salles bâties où l'eau stagne, et monte quand on s'y bat.</summary>
    Cistern,

    /// <summary>Une carrière dont on a éteint toutes les lampes.</summary>
    Quarry,
}

/// <summary>Une salle gardée.</summary>
/// <param name="Center">Centre.</param>
/// <param name="Radius">Rayon praticable.</param>
/// <param name="Guards">Les postes de ses bandits ; dans l'antre, le premier est le chef.</param>
/// <param name="Lair">C'est l'antre du chef.</param>
public sealed record DenRoom(Vector2 Center, float Radius, IReadOnlyList<DenPost> Guards, bool Lair);

/// <summary>Ce qu'on trouve au bout d'un passage de côté.</summary>
/// <remarks>Le numéro part chez l'autre joueur : une valeur nouvelle s'ajoute à la fin.</remarks>
public enum DenSideKind
{
    /// <summary>Un coffre, et de quoi le garder.</summary>
    Cache,

    /// <summary>Quelqu'un de blessé, qui n'a pas pu remonter.</summary>
    Wounded,

    /// <summary>Un feu encore tiède : on peut y souffler.</summary>
    Rest,

    /// <summary>Une fissure qui contourne la salle suivante.</summary>
    Crawl,
}

/// <summary>Un embranchement voulu dans un donjon.</summary>
/// <param name="Before">Il part du couloir qui mène à cette salle.</param>
/// <param name="Kind">Ce qu'il y a au bout.</param>
/// <param name="Guards">Combien le gardent.</param>
public sealed record DenSide(int Before, DenSideKind Kind, int Guards = 0);

/// <summary>Un recoin creusé : une petite salle sans issue, à l'écart du chemin.</summary>
/// <param name="Index">Son rang parmi les passages de côté du donjon.</param>
/// <param name="Side">Ce qu'on y trouve.</param>
/// <param name="Room">Sa salle et ceux qui la gardent ; elle ne compte pas parmi celles du donjon.</param>
/// <param name="Yaw">Orientation (rad).</param>
/// <param name="Spot">Ce qu'on vient y chercher : le coffre, le blessé, le feu, la fissure.</param>
/// <param name="FarHole">L'autre bout de la fissure, dans la paroi du couloir d'après.</param>
/// <param name="FarSpot">Où l'on se relève en en sortant.</param>
public sealed record DenNook(int Index, DenSide Side, DenRoom Room, float Yaw, Vector2 Spot, Vector2 FarHole = default, Vector2 FarSpot = default);

/// <summary>De quoi creuser le même souterrain sur une autre machine, avec la graine du monde.</summary>
/// <param name="Dungeon">Identifiant du donjon ; <c>null</c> : un repaire de bandits.</param>
/// <param name="Style">Ses murs et ses occupants.</param>
/// <param name="Number">Numéro du repaire.</param>
/// <param name="Strength">Bandits qui vivent dans le repaire.</param>
/// <param name="Crowds">Occupants de chaque salle du donjon.</param>
/// <param name="Sides">Ses passages de côté.</param>
/// <param name="Hatch">Une trappe s'ouvre dans la dernière salle.</param>
public sealed record DenAddress(string? Dungeon, DenStyle Style, int Number = 0, int Strength = 0, List<int>? Crowds = null, List<DenSide>? Sides = null, bool Hatch = false);

/// <summary>
/// Le plan d'un repaire de bandits : une entrée, deux salles, l'antre du chef, et des couloirs qui tournent.
/// Il vient de la graine et du numéro du repaire : deux joueurs y trouvent les mêmes salles, et le même
/// repaire ne change pas quand on y retourne.
/// </summary>
/// <remarks>
/// Repère : (x, z) en mètres, l'entrée au centre, comme dans Godot. Les cotes sont celles des modèles de
/// <c>Tools/blender/generer_route.py</c>.
/// </remarks>
public sealed class DenPlan
{
    /// <summary>Demi-largeur d'un couloir où l'on peut marcher.</summary>
    private const float HallHalf = 1.05f;

    /// <summary>Ce qu'un corps garde de distance avec un mur.</summary>
    private const float Skin = 0.75f;

    private static readonly float Turn = MathF.PI * 38 / 180;

    private readonly List<(Vector2 A, Vector2 B)> _halls = new();
    private readonly List<(Vector2 At, float Radius)> _floors = new();
    private readonly List<DenPiece> _pieces = new();
    private readonly List<DenProp> _props = new();
    private readonly List<DenRoom> _rooms = new();
    private readonly List<DenNook> _nooks = new();
    private IReadOnlyList<DenSide> _sides = Array.Empty<DenSide>();

    /// <summary>Jeu de modèles : grotte ou murs bâtis.</summary>
    private string _set = "den_";

    /// <summary>De quel côté partent les passages : tirage à part, pour ne pas déranger celui du tracé.</summary>
    private IRandom? _leans;

    private DenPlan()
    {
    }

    public IReadOnlyList<DenPiece> Pieces => _pieces;

    public IReadOnlyList<DenProp> Props => _props;

    /// <summary>Les salles gardées, de l'entrée vers le fond ; la dernière est l'antre.</summary>
    public IReadOnlyList<DenRoom> Rooms => _rooms;

    /// <summary>Les recoins au bout des passages de côté.</summary>
    public IReadOnlyList<DenNook> Nooks => _nooks;

    /// <summary>Où l'on arrive, et d'où l'on repart.</summary>
    public Vector2 Entrance => new(0, 2.6f);

    /// <summary>La porte par où l'on remonte, en haut des marches : on l'a en face de soi en revenant des salles.</summary>
    public Vector2 WayOut => new(0, 6.43f);

    /// <summary>Le modèle de ces marches ; il se pose à l'origine.</summary>
    public string WayOutModel => _set + "exit";

    /// <summary>Le coffre du chef.</summary>
    public Vector2 Chest { get; private set; }

    /// <summary>Où s'ouvre une trappe, dans la dernière salle : de l'autre côté du fauteuil, face au coffre.</summary>
    public Vector2 Hatch { get; private set; }

    /// <summary>Le souterrain de cette adresse.</summary>
    public static DenPlan At(int seed, DenAddress den) => den.Dungeon is { } id ? Dungeon(seed, id, den.Style, den.Crowds ?? new List<int>(), den.Sides) : For(seed, den.Number, den.Strength);

    /// <param name="seed">Graine du monde.</param>
    /// <param name="number">Numéro du repaire.</param>
    /// <param name="strength">Bandits qui y vivent, chef compris.</param>
    public static DenPlan For(int seed, int number, int strength)
    {
        SeededRandom random = Draw.For(seed, "den", number);
        var plan = new DenPlan();
        plan.Open();

        int men = Math.Max(2, strength - 1);
        int inLair = men >= 6 ? 2 : men >= 4 ? 1 : 0;
        int first = (men - inLair + 1) / 2;
        int[] guards = { first, men - inLair - first, inLair + 1 };
        string[] rooms = random.Next(0, 2) == 0 ? new[] { "room_a", "room_b", "lair" } : new[] { "room_b", "room_a", "lair" };
        plan.Dig(rooms, guards, DenStyle.Bandits, random);
        return plan;
    }

    /// <summary>Le plan d'un donjon : plus long, et meublé pour ceux qui l'occupent.</summary>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="id">Le donjon.</param>
    /// <param name="style">Ses murs et ses occupants.</param>
    /// <param name="dwellers">Occupants de chaque salle, de l'entrée vers le fond.</param>
    /// <param name="sides">Ses passages de côté, dans l'ordre où on les croise.</param>
    public static DenPlan Dungeon(int seed, string id, DenStyle style, IReadOnlyList<int> dwellers, IReadOnlyList<DenSide>? sides = null)
    {
        SeededRandom random = Draw.For(seed, "dungeon-plan-" + id);
        var plan = new DenPlan { _set = style is DenStyle.Garrison or DenStyle.Cistern ? "vault_" : "den_", _sides = sides ?? Array.Empty<DenSide>(), _leans = Draw.For(seed, "dungeon-side-" + id) };
        plan.Open();
        int first = random.Next(0, 2);
        string[] rooms = Enumerable.Range(0, dwellers.Count).Select(i => i == dwellers.Count - 1 ? "lair" : (i + first) % 2 == 0 ? "room_a" : "room_b").ToArray();
        plan.Dig(rooms, dwellers, style, random, room => Draw.For(seed, "dungeon-room-" + id, room));
        return plan;
    }

    private void Open()
    {
        _pieces.Add(new DenPiece(_set + "entry", Vector2.Zero, 0));
        _floors.Add((Vector2.Zero, 4.5f - Skin));
    }

    /// <summary>Enfile couloirs et salles à partir de l'entrée.</summary>
    /// <param name="rooms">Forme de chaque salle.</param>
    /// <param name="guards">Occupants de chaque salle.</param>
    /// <param name="style">Ses murs et ses occupants.</param>
    /// <param name="random">Tirage du tracé.</param>
    /// <param name="inside">Tirage propre à chaque salle : les murs d'un donjon ne bougent pas quand ses occupants changent.</param>
    private void Dig(string[] rooms, IReadOnlyList<int> guards, DenStyle style, IRandom random, Func<int, IRandom>? inside = null)
    {
        // Le bout du souterrain : où l'on en est, et vers où l'on regarde.
        Vector2 at = Forward(0) * 4.243f;
        float yaw = 0;
        _halls.Add((Vector2.Zero, at));
        for (int i = 0; i < rooms.Length; i++)
        {
            // Un couloir qui tourne, sans jamais revenir sur ses pas : le souterrain ne se recoupe pas.
            int way = random.Next(0, 3) - 1;
            if (Math.Abs(yaw + (way * Turn)) > Turn * 1.1f)
            {
                way = 0;
            }

            int fork = -1;
            for (int s = 0; s < _sides.Count; s++)
            {
                fork = _sides[s].Before == i ? s : fork;
            }

            int lean = _leans?.Next(0, 2) == 0 ? 1 : -1;
            if (fork >= 0)
            {
                // Un embranchement est toujours droit : c'est son côté qui s'ouvre.
                way = 0;
            }

            if (_nooks.LastOrDefault() is { Side.Kind: DenSideKind.Crawl } crawl && crawl.Side.Before == i - 1)
            {
                PierceThrough(crawl, at, yaw, -lean);
            }

            if (fork >= 0)
            {
                _pieces.Add(new DenPiece(_set + (lean > 0 ? "fork_left" : "fork_right"), at, yaw));
                Hollow(fork, at, yaw, lean, style);
                Vector2 end = at + (Forward(yaw) * 6f);
                _halls.Add((at, end));
                at = end;
            }

            if (fork < 0)
            {
                _pieces.Add(new DenPiece(_set + (way switch { 1 => "bend_left", -1 => "bend_right", _ => "straight" }), at, yaw));
                if (way == 0)
                {
                    Vector2 end = at + (Forward(yaw) * 6f);
                    _halls.Add((at, end));
                    at = end;
                }
                else
                {
                    // La courbe, en trois segments.
                    Vector2 before = at;
                    for (int k = 1; k <= 3; k++)
                    {
                        float a = Turn * k / 3f;
                        float r = 5.5713f / MathF.Sin(Turn);
                        Vector2 point = at + Rotate(new Vector2(-way * r * (1 - MathF.Cos(a)), -r * MathF.Sin(a)), yaw);
                        _halls.Add((before, point));
                        before = point;
                    }

                    at = before;
                    yaw += way * Turn;
                }
            }

            (float radius, float door) = rooms[i] switch { "room_a" => (5.5f, 5.292f), "room_b" => (6.2f, 6.016f), _ => (7f, 6.837f) };
            Vector2 center = at + (Forward(yaw) * door);
            _pieces.Add(new DenPiece(_set + rooms[i], center, yaw));
            _floors.Add((center, radius - Skin));
            _halls.Add((at, center));
            Vector2 exit = center + (Forward(yaw) * door);
            bool lair = i == rooms.Length - 1;
            if (!lair)
            {
                _halls.Add((center, exit));
            }

            IRandom own = inside?.Invoke(i) ?? random;
            if (style == DenStyle.Bandits)
            {
                Furnish(rooms[i], center, radius, yaw, random);
            }
            else
            {
                Dress(rooms[i], style, center, radius, yaw, own);
            }

            var posts = new List<DenPost>();
            foreach (DenPost post in (style == DenStyle.Bandits ? Posts(rooms[i], radius, random) : Haunts(lair, radius, own)).Take(guards[i]))
            {
                Vector2 spot = center + Rotate(post.At, yaw);
                bool seated = post.Task is DenTask.Dice or DenTask.Drink or DenTask.Doze;
                posts.Add(post with { At = seated ? spot : Settle(spot, center), Yaw = post.Yaw + yaw, Other = post.Other + yaw });
            }

            Hatch = center + Rotate(new Vector2(-2.4f, -radius + 2.4f), yaw);
            _rooms.Add(new DenRoom(center, radius, posts, lair));
            at = exit;
        }
    }

    /// <summary>Rayon d'un recoin, et distance de son centre à son ouverture.</summary>
    private const float NookRadius = 3f, NookDoor = 2.598f;

    /// <summary>Creuse le recoin au bout d'un passage de côté.</summary>
    /// <param name="index">Rang du passage.</param>
    /// <param name="at">Entrée du couloir.</param>
    /// <param name="yaw">Direction du couloir.</param>
    /// <param name="lean">1 : à gauche ; −1 : à droite.</param>
    /// <param name="style">Les occupants du donjon.</param>
    private void Hollow(int index, Vector2 at, float yaw, int lean, DenStyle style)
    {
        DenSide side = _sides[index];
        float turned = yaw + (lean * MathF.PI / 2);
        Vector2 mouth = at + (Forward(yaw) * 3f);
        Vector2 center = mouth + (Forward(turned) * (2f + NookDoor));
        _pieces.Add(new DenPiece(_set + "nook", center, turned));
        _floors.Add((center, NookRadius - Skin));
        _halls.Add((mouth, center));

        Vector2 On(float x, float z) => center + Rotate(new Vector2(x, z), turned);
        void Put(string model, float x, float z, float turn, float size) => _props.Add(new DenProp(model, On(x, z), turned + turn, size));
        Vector2 spot = side.Kind switch { DenSideKind.Cache => On(0, -1.8f), DenSideKind.Wounded => On(-0.3f, -1.5f), DenSideKind.Rest => On(0, -0.6f), _ => On(0, -2.4f) };
        string litter = Litter(style);
        switch (side.Kind)
        {
            case DenSideKind.Cache:
                Put("den_chest", 0, -1.8f, MathF.PI, 0.6f);
                Put(litter, 1.9f, -1.2f, 0.5f, 0.6f);
                break;
            case DenSideKind.Wounded:
                Put("den_bedroll", 1.1f, -1.1f, 0.4f, 0);
                Put("sack", -1.5f, -1.4f, 1.2f, 0.4f);
                break;
            case DenSideKind.Rest:
                Put("den_embers", 0, -0.6f, 0, 0.55f);
                Put("den_bedroll", 1.7f, 0.1f, 1.3f, 0);
                break;
            default:
                Put("den_crawl", 0, -2.4f, 0, 0);
                break;
        }

        DenPost[] posts =
        {
            new(On(0.1f, -0.3f), turned + 0.5f, DenTask.Watch, turned + MathF.PI),
            new(On(-1.4f, -0.7f), turned + 1.2f, DenTask.Idle),
        };
        _nooks.Add(new DenNook(index, side, new DenRoom(center, NookRadius, posts.Take(side.Guards).ToList(), false), turned, spot));
    }

    /// <summary>L'autre bout d'une fissure : dans la paroi du couloir, passé la salle qu'elle contourne.</summary>
    private void PierceThrough(DenNook crawl, Vector2 at, float yaw, int lean)
    {
        float turned = yaw + (lean * MathF.PI / 2);
        Vector2 axis = at + (Forward(yaw) * 1.3f);
        Vector2 hole = axis + (Forward(turned) * 1.42f);
        _props.Add(new DenProp("den_crawl", hole, turned, 0));
        _nooks[^1] = crawl with { FarHole = hole, FarSpot = axis + (Forward(turned) * 0.4f) };
    }

    /// <summary>Vers où l'on avance avec cette orientation.</summary>
    public static Vector2 Forward(float yaw) => new(-MathF.Sin(yaw), -MathF.Cos(yaw));

    private static Vector2 Rotate(Vector2 v, float yaw)
    {
        // Même sens que la rotation autour de Y dans Godot.
        (float sin, float cos) = MathF.SinCos(yaw);
        return new Vector2((v.X * cos) + (v.Y * sin), (-v.X * sin) + (v.Y * cos));
    }

    /// <summary>
    /// Qui fait quoi dans une salle, dans l'ordre où elle se remplit. Ils sont chez eux et n'attendent personne : ils jouent,
    /// fouillent, dorment, le plus souvent dos ou de profil à l'entrée. Un seul guette, et pas tout le temps.
    /// </summary>
    /// <remarks>Repère de la salle : on entre par +Z, et l'orientation 0 regarde vers le fond.</remarks>
    private static IEnumerable<DenPost> Posts(string room, float radius, IRandom random)
    {
        const float right = -MathF.PI / 2, left = MathF.PI / 2, door = MathF.PI;
        Vector2 At(float x, float z) => new(x, z);
        return room switch
        {
            "room_a" => new DenPost[]
            {
                new(TableAt + At(0.84f, 0), left, DenTask.Dice),
                new(TableAt + At(-0.84f, 0), right, DenTask.Dice),
                new(At(-2.5f, -1.7f), 1.2f, DenTask.Rummage),
                new(TableAt + At(0, 0.84f), 0, DenTask.Drink),
                new(At(-1.4f, -3.4f), 0.3f, DenTask.Watch, door + 0.4f),
            },
            "room_b" => new DenPost[]
            {
                new(At(3.3f, -1.5f), right - 0.2f, DenTask.Rummage),
                new(At(-0.7f, -3.4f), 0.4f, DenTask.Watch, door - 0.1f),
                new(At(2.4f, -2.9f), right, DenTask.Rummage),
                new(At(-3.4f, -2.5f), 1.1f, DenTask.Idle),
                new(At(0.8f, -4.3f), -0.2f, DenTask.Idle),
            },
            _ => new DenPost[]
            {
                // Le chef compte son or, ou bien il cuve sur son fauteuil.
                random.Next(0, 2) == 0 ? new(At(2.0f, -radius + 3.7f), -0.35f, DenTask.Rummage) : new(At(0, -radius + 1.78f), door, DenTask.Doze),
                new(At(-3.2f, -1.6f), 1.1f, DenTask.Rummage),
                new(At(1.9f, -0.9f), -0.7f, DenTask.Watch, door + 0.3f),
                new(At(4.4f, 0.2f), right, DenTask.Idle),
                new(At(-3.6f, 1.2f), left, DenTask.Idle),
            },
        };
    }

    /// <summary>Au plus tant d'occupants par salle de donjon.</summary>
    public const int MaxPosts = 5;

    /// <summary>
    /// Où se tiennent les occupants d'un donjon : dispersés dans le fond de la salle, presque tous tournés ailleurs. Ce ne
    /// sont pas des bandits qui jouent aux dés, mais eux non plus n'attendent personne.
    /// </summary>
    private static IEnumerable<DenPost> Haunts(bool lair, float radius, IRandom random)
    {
        float Any() => (random.Next(0, 200) - 100) / 100f;
        var posts = new List<DenPost>
        {
            // Le maître des lieux garde le coffre ; ailleurs, celui du fond fait le guet.
            new(new Vector2(0, -radius + (lair ? 3.4f : 2.1f)), Any(), DenTask.Watch, MathF.PI),
            new(new Vector2(3.0f, -1.9f), 0.6f + (Any() * 0.5f), DenTask.Idle),
            new(new Vector2(-3.4f, -2.4f), -0.5f + (Any() * 0.5f), DenTask.Idle),
            new(new Vector2(3.4f, 1.2f), -MathF.PI / 2, DenTask.Idle),
            new(new Vector2(-0.4f, -0.8f), Any(), DenTask.Watch, MathF.PI + 0.5f),
        };
        return posts;
    }

    /// <summary>Le mobilier d'un donjon. La mare et les piliers de la deuxième salle font partie de son modèle.</summary>
    private void Dress(string room, DenStyle style, Vector2 center, float radius, float yaw, IRandom random)
    {
        void Put(string model, float x, float z, float turn, float size) => _props.Add(new DenProp(model, center + Rotate(new Vector2(x, z), yaw), yaw + turn, size));
        string litter = Litter(style);
        switch (room)
        {
            case "room_a":
                Put(litter, -4.0f, 0.4f, 1.4f, 0.6f);
                Put(litter, 4.1f, -0.6f, -1.5f, 0.6f);
                if (style == DenStyle.Camp)
                {
                    Put("den_bedroll", -3.4f, -1.4f, 1.9f, 0);
                    Put("sack", 3.4f, 2.3f, random.Next(0, 6), 0.45f);
                }

                break;
            case "room_b":
                Put(string.Empty, -2.6f, 2.9f, 0, 1.5f);
                Put(string.Empty, -2.4f, -0.9f, 0, 0.75f);
                Put(string.Empty, 2.3f, 0.7f, 0, 0.75f);
                Put(litter, 4.6f, -1.6f, -1.3f, 0.6f);
                break;
            default:
                if (style is DenStyle.Camp or DenStyle.Garrison)
                {
                    Put(style == DenStyle.Garrison ? "vault_seat" : "den_throne", 0, -radius + 1.7f, MathF.PI, 0.8f);
                }

                Put("den_chest", 2.4f, -radius + 2.4f, MathF.PI + 0.5f, 0.6f);
                Chest = _props[^1].At;
                Put(litter, -4.9f, -1.2f, 1.2f, 0.6f);
                Put(litter, 5.0f, 0.4f, -1.4f, 0.6f);
                break;
        }

        if (style == DenStyle.Quarry)
        {
            // Près de l'ouverture, un peu à l'écart du chemin : on l'allume en entrant, et toute la salle apparaît.
            Put(Brazier, 2.4f, radius - 2.6f, 0, 0.5f);
        }
    }

    /// <summary>Le modèle des braseros : l'affichage les retrouve à ce nom.</summary>
    public const string Brazier = "den_brazier";

    /// <summary>Ce qui traîne contre les murs.</summary>
    private static string Litter(DenStyle style) => style switch
    {
        DenStyle.Nest => "den_cocoon",
        DenStyle.Garrison => "vault_statue",
        DenStyle.Cistern => "den_urns",
        DenStyle.Quarry => "ore_pile",
        _ => "crate",
    };

    /// <summary>La table du dortoir, dans sa salle.</summary>
    private static readonly Vector2 TableAt = new(1.7f, -1.7f);

    private void Furnish(string room, Vector2 center, float radius, float yaw, IRandom random)
    {
        void Put(string model, float x, float z, float turn, float size) => _props.Add(new DenProp(model, center + Rotate(new Vector2(x, z), yaw), yaw + turn, size));
        switch (room)
        {
            case "room_a":
                // Le dortoir : des paillasses le long du mur, de quoi manger au milieu du désordre.
                Put("den_bedroll", -3.6f, 0.9f, 1.3f, 0);
                Put("den_bedroll", -3.7f, -1.5f, 1.8f, 0);
                Put("den_bedroll", 3.7f, -1.2f, -1.4f, 0);
                Put("crate", 3.5f, 1.7f, 0.3f, 0.55f);
                Put("sack", 2.9f, 2.6f, random.Next(0, 6), 0.45f);
                Put("hall_table_square", TableAt.X, TableAt.Y, 0, 0.45f);
                Put("sack", -3.2f, -2.2f, 2, 0.4f);
                break;
            case "room_b":
                // La réserve : la mare et les piliers font partie de la salle.
                Put(string.Empty, -2.6f, 2.9f, 0, 1.5f);
                Put(string.Empty, -2.4f, -0.9f, 0, 0.75f);
                Put(string.Empty, 2.3f, 0.7f, 0, 0.75f);
                Put("crate", 4.2f, -1.9f, 0.5f, 0.55f);
                Put("crate", 4.4f, -0.8f, 0.1f, 0.55f);
                Put("sack", 3.5f, -2.7f, random.Next(0, 6), 0.45f);
                break;
            default:
                Put("den_throne", 0, -radius + 1.7f, MathF.PI, 0.8f);
                Put("den_chest", 2.4f, -radius + 2.4f, MathF.PI + 0.5f, 0.6f);
                Chest = _props[^1].At;
                Put("crate", -4.4f, -2.2f, 0.4f, 0.55f);
                Put("sack", -3.7f, -3.1f, 1, 0.45f);
                Put("den_bedroll", -4.6f, 1.6f, 1.5f, 0);
                break;
        }
    }

    /// <summary>Peut-on se tenir là ?</summary>
    public bool IsWalkable(Vector2 at)
        => (_floors.Any(f => Vector2.Distance(at, f.At) <= f.Radius) || _halls.Any(h => Distance(at, h.A, h.B) <= HallHalf))
            && _props.All(p => p.Radius <= 0 || Vector2.Distance(at, p.At) >= p.Radius + 0.35f);

    /// <summary>
    /// Un pas dans le souterrain : tout droit si c'est libre, sinon le long de l'obstacle.
    /// </summary>
    public Vector2 Step(Vector2 from, Vector2 move)
    {
        // Un mur courbe ne se longe pas en suivant les axes : on essaie des directions de plus en plus écartées.
        foreach (float turn in new[] { 0f, 0.35f, -0.35f, 0.75f, -0.75f, 1.15f, -1.15f, 1.45f, -1.45f })
        {
            Vector2 to = from + (Rotate(move, turn) * MathF.Cos(turn));
            if (IsWalkable(to))
            {
                return to;
            }
        }

        return from;
    }

    /// <summary>D'un point, voit-on l'autre ? Les murs cachent, les meubles non.</summary>
    public bool Sees(Vector2 from, Vector2 to)
    {
        int steps = (int)MathF.Ceiling(Vector2.Distance(from, to) / 0.3f);
        return Enumerable.Range(0, steps + 1).Select(i => Vector2.Lerp(from, to, i / (float)Math.Max(1, steps)))
            .All(at => _floors.Any(f => Vector2.Distance(at, f.At) <= f.Radius + Skin) || _halls.Any(h => Distance(at, h.A, h.B) <= HallHalf + 0.4f));
    }

    /// <summary>La salle où se trouve ce point.</summary>
    public DenRoom? RoomAt(Vector2 at) => _rooms.FirstOrDefault(r => Vector2.Distance(at, r.Center) <= r.Radius);

    private Vector2 Settle(Vector2 wanted, Vector2 center)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector2 at = Vector2.Lerp(wanted, center, i / 10f);
            if (IsWalkable(at))
            {
                return at;
            }
        }

        return center;
    }

    private static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 way = b - a;
        float t = way.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, way) / way.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + (way * t));
    }
}
