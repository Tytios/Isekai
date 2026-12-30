using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Isekai.Simulation.Town;

/// <summary>
/// Un obstacle au sol du hameau (§11.1) : un rectangle aligné sur les axes (bâtiment, étal) ou
/// un disque (arbre, puits). Coordonnées au sol : X et Z du monde, ici X et Y.
/// </summary>
public readonly record struct TownObstacle(Vector2 Center, Vector2 HalfSize, float Radius)
{
    public static TownObstacle Box(Vector2 min, Vector2 max) => new((min + max) / 2, (max - min) / 2, 0f);

    public static TownObstacle Circle(Vector2 center, float radius) => new(center, Vector2.Zero, radius);

    /// <summary>Distance du point au bord de l'obstacle (négative à l'intérieur).</summary>
    public float Distance(Vector2 point)
    {
        if (Radius > 0f)
        {
            return Vector2.Distance(point, Center) - Radius;
        }

        // Rectangle : distance signée classique (écart à chaque axe, puis extérieur / intérieur).
        Vector2 d = Vector2.Abs(point - Center) - HalfSize;
        float outside = Vector2.Max(d, Vector2.Zero).Length();
        float inside = MathF.Min(MathF.Max(d.X, d.Y), 0f);
        return outside + inside;
    }
}

/// <summary>
/// Déplacement libre dans un hameau, sans dalles (§11.1) : marche au clavier qui glisse le long
/// des murs, et chemin le plus court pour un clic au sol ou pour les habitants.
/// </summary>
/// <remarks>
/// <para>
/// Pourquoi une grille et pas un maillage de navigation Godot ? Le hameau est petit (une
/// cinquantaine de mètres) : une grille de 25 cm suffit, se calcule en un instant, reste
/// déterministe et se teste sans moteur. Le chemin trouvé (A*, 8 voisins) est ensuite lissé :
/// on saute les points intermédiaires tant que la ligne droite est dégagée, ce qui évite la
/// démarche « en escalier ».
/// </para>
/// <para>
/// Le marcheur est un disque de rayon <see cref="AgentRadius"/> : une case est libre si son
/// centre est à plus de ce rayon de tout obstacle.
/// </para>
/// </remarks>
public sealed class TownNavigator
{
    /// <summary>Côté d'un carreau du répertoire d'obstacles, en mètres.</summary>
    private const float BucketSize = 6f;

    private readonly List<TownObstacle> _obstacles;

    /// <summary>
    /// Obstacles par carreau : dans une ville, un pas ne regarde que les murs voisins, pas les centaines d'autres.
    /// </summary>
    private readonly Dictionary<(int X, int Y), List<TownObstacle>> _near = new();
    private readonly bool[,] _blocked;
    private readonly Vector2 _min;
    private readonly int _width;
    private readonly int _height;

    /// <param name="min">Coin bas du terrain praticable.</param>
    /// <param name="max">Coin haut du terrain praticable.</param>
    /// <param name="obstacles">Bâtiments, arbres, étals…</param>
    /// <param name="agentRadius">Rayon du marcheur (épaules).</param>
    /// <param name="cellSize">Côté d'une case de la grille de recherche.</param>
    public TownNavigator(Vector2 min, Vector2 max, IEnumerable<TownObstacle> obstacles, float agentRadius = 0.35f, float cellSize = 0.25f)
    {
        if (max.X <= min.X || max.Y <= min.Y || cellSize <= 0f)
        {
            throw new ArgumentException("Terrain du hameau vide ou case de taille nulle.");
        }

        _obstacles = obstacles.ToList();
        Min = min;
        Max = max;
        AgentRadius = agentRadius;
        CellSize = cellSize;
        _min = min;
        _width = (int)MathF.Ceiling((max.X - min.X) / cellSize);
        _height = (int)MathF.Ceiling((max.Y - min.Y) / cellSize);
        foreach (TownObstacle obstacle in _obstacles)
        {
            Vector2 half = (obstacle.Radius > 0f ? new Vector2(obstacle.Radius) : obstacle.HalfSize) + new Vector2(agentRadius);
            (int x0, int y0) = BucketOf(obstacle.Center - half);
            (int x1, int y1) = BucketOf(obstacle.Center + half);
            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    if (!_near.TryGetValue((x, y), out List<TownObstacle>? list))
                    {
                        _near[(x, y)] = list = new List<TownObstacle>();
                    }

                    list.Add(obstacle);
                }
            }
        }

        _blocked = new bool[_width, _height];
        for (int x = 0; x < _width; x++)
        {
            for (int y = 0; y < _height; y++)
            {
                _blocked[x, y] = !IsFree(CellCenter(x, y));
            }
        }
    }

    public Vector2 Min { get; }

    public Vector2 Max { get; }

    public float AgentRadius { get; }

    public float CellSize { get; }

    public IReadOnlyList<TownObstacle> Obstacles => _obstacles;

    /// <summary>Le marcheur peut-il se tenir ici (dans le terrain, loin de tout obstacle) ?</summary>
    public bool IsFree(Vector2 point)
        => point.X >= Min.X + AgentRadius && point.X <= Max.X - AgentRadius
            && point.Y >= Min.Y + AgentRadius && point.Y <= Max.Y - AgentRadius
            && (!_near.TryGetValue(BucketOf(point), out List<TownObstacle>? near) || near.All(o => o.Distance(point) >= AgentRadius));

    private static (int X, int Y) BucketOf(Vector2 point) => ((int)MathF.Floor(point.X / BucketSize), (int)MathF.Floor(point.Y / BucketSize));

    /// <summary>
    /// Un pas au clavier : direct si possible, sinon on glisse le long de l'obstacle (un seul
    /// axe), sinon on reste sur place.
    /// </summary>
    public Vector2 Slide(Vector2 from, Vector2 step)
    {
        foreach (Vector2 to in new[] { from + step, from + new Vector2(step.X, 0f), from + new Vector2(0f, step.Y) })
        {
            if (to != from && IsFree(to))
            {
                return to;
            }
        }

        return from;
    }

    /// <summary>Le point libre le plus proche (clic sur un mur : on vise juste devant).</summary>
    public Vector2? NearestFree(Vector2 point, float searchRadius = 6f)
    {
        if (IsFree(point))
        {
            return point;
        }

        // Anneaux de plus en plus larges autour du point, 24 directions chacun.
        for (float r = CellSize; r <= searchRadius; r += CellSize)
        {
            Vector2? best = null;
            for (int k = 0; k < 24; k++)
            {
                float angle = k * MathF.Tau / 24;
                Vector2 candidate = point + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r;
                if (IsFree(candidate) && (best is null || Vector2.Distance(candidate, point) < Vector2.Distance(best.Value, point)))
                {
                    best = candidate;
                }
            }

            if (best is not null)
            {
                return best;
            }
        }

        return null;
    }

    /// <summary>
    /// Chemin le plus court de <paramref name="from"/> à <paramref name="to"/> (points à suivre,
    /// départ exclu, arrivée incluse), ou <c>null</c> si l'arrivée est inaccessible.
    /// </summary>
    public IReadOnlyList<Vector2>? FindPath(Vector2 from, Vector2 to)
    {
        if (NearestFree(to) is not { } goal)
        {
            return null;
        }

        if (HasLineOfSight(from, goal))
        {
            return new[] { goal };
        }

        (int X, int Y) start = NearestOpenCell(from);
        (int X, int Y) end = NearestOpenCell(goal);
        if (start.X < 0 || end.X < 0)
        {
            return null;
        }

        List<(int X, int Y)>? cells = AStar(start, end);
        if (cells is null)
        {
            return null;
        }

        var raw = cells.Select(c => CellCenter(c.X, c.Y)).ToList();
        raw[^1] = goal;
        return Smooth(from, raw);
    }

    /// <summary>La ligne droite entre deux points est-elle praticable (échantillonnée finement) ?</summary>
    public bool HasLineOfSight(Vector2 a, Vector2 b)
    {
        float length = Vector2.Distance(a, b);
        int samples = Math.Max(1, (int)MathF.Ceiling(length / (CellSize * 0.5f)));
        for (int i = 1; i <= samples; i++)
        {
            if (!IsFree(Vector2.Lerp(a, b, i / (float)samples)))
            {
                return false;
            }
        }

        return true;
    }

    private Vector2 CellCenter(int x, int y) => _min + new Vector2((x + 0.5f) * CellSize, (y + 0.5f) * CellSize);

    private (int X, int Y) NearestOpenCell(Vector2 point)
    {
        int cx = Math.Clamp((int)((point.X - _min.X) / CellSize), 0, _width - 1);
        int cy = Math.Clamp((int)((point.Y - _min.Y) / CellSize), 0, _height - 1);
        if (!_blocked[cx, cy])
        {
            return (cx, cy);
        }

        // Le marcheur frôle un mur : la case libre voisine la plus proche fera l'affaire.
        for (int r = 1; r < 8; r++)
        {
            (int X, int Y)? best = null;
            float bestDistance = float.MaxValue;
            for (int x = cx - r; x <= cx + r; x++)
            {
                for (int y = cy - r; y <= cy + r; y++)
                {
                    if (x < 0 || y < 0 || x >= _width || y >= _height || _blocked[x, y])
                    {
                        continue;
                    }

                    float distance = Vector2.Distance(CellCenter(x, y), point);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = (x, y);
                    }
                }
            }

            if (best is { } found)
            {
                return found;
            }
        }

        return (-1, -1);
    }

    private List<(int X, int Y)>? AStar((int X, int Y) start, (int X, int Y) end)
    {
        var open = new PriorityQueue<(int X, int Y), float>();
        // Des tableaux plutôt que des dictionnaires : une ville compte plus de cent mille cases.
        var cost = new float[_width, _height];
        var from = new (int X, int Y)[_width, _height];
        for (int x = 0; x < _width; x++)
        {
            for (int y = 0; y < _height; y++)
            {
                cost[x, y] = float.MaxValue;
            }
        }

        cost[start.X, start.Y] = 0f;
        from[start.X, start.Y] = (-1, -1);
        open.Enqueue(start, 0f);
        while (open.TryDequeue(out (int X, int Y) current, out _))
        {
            if (current == end)
            {
                var path = new List<(int X, int Y)> { current };
                while (from[current.X, current.Y] is { X: >= 0 } previous)
                {
                    current = previous;
                    path.Add(current);
                }

                path.Reverse();
                path.RemoveAt(0);
                if (path.Count == 0)
                {
                    path.Add(end);
                }

                return path;
            }

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    (int X, int Y) next = (current.X + dx, current.Y + dy);
                    if ((dx == 0 && dy == 0) || next.X < 0 || next.Y < 0 || next.X >= _width || next.Y >= _height || _blocked[next.X, next.Y])
                    {
                        continue;
                    }

                    // En diagonale, on ne coupe pas l'angle d'un mur.
                    if (dx != 0 && dy != 0 && (_blocked[current.X + dx, current.Y] || _blocked[current.X, current.Y + dy]))
                    {
                        continue;
                    }

                    float step = dx != 0 && dy != 0 ? 1.4142f : 1f;
                    float newCost = cost[current.X, current.Y] + step;
                    if (newCost < cost[next.X, next.Y])
                    {
                        cost[next.X, next.Y] = newCost;
                        from[next.X, next.Y] = current;
                        float heuristic = MathF.Sqrt(((next.X - end.X) * (next.X - end.X)) + ((next.Y - end.Y) * (next.Y - end.Y)));
                        open.Enqueue(next, newCost + heuristic);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Lissage : depuis chaque point, on file droit vers le plus lointain encore visible.</summary>
    private List<Vector2> Smooth(Vector2 from, List<Vector2> points)
    {
        var result = new List<Vector2>();
        Vector2 anchor = from;
        int index = 0;
        while (index < points.Count)
        {
            int farthest = index;
            for (int j = points.Count - 1; j > index; j--)
            {
                if (HasLineOfSight(anchor, points[j]))
                {
                    farthest = j;
                    break;
                }
            }

            result.Add(points[farthest]);
            anchor = points[farthest];
            index = farthest + 1;
        }

        return result;
    }
}

/// <summary>Ce qu'on peut faire avec un objet ou un personnage du hameau (§11.1).</summary>
public enum TownInteractionKind
{
    /// <summary>Ouvrir un onglet de la fenêtre du village (guilde, marchand, auberge, entraînement).</summary>
    OpenMenu,

    /// <summary>Parler à un habitant.</summary>
    Talk,

    /// <summary>Quitter le lieu.</summary>
    Leave,

    /// <summary>Entrer dans un bâtiment (hall de la guilde).</summary>
    Enter,

    /// <summary>Lire le panneau des groupes.</summary>
    ReadGroups,

    /// <summary>Lire le tableau de quêtes.</summary>
    ReadBoard,

    /// <summary>S'asseoir à une table de la taverne.</summary>
    Table,

    /// <summary>Se mêler d'une bagarre.</summary>
    Brawl,

    /// <summary>Voir les chevaux.</summary>
    Stable,

    /// <summary>Se recueillir dans un sanctuaire.</summary>
    Shrine,

    /// <summary>Regarder un objet de près.</summary>
    Look,

    /// <summary>Dormir dans son lit.</summary>
    Bed,

    /// <summary>Ouvrir son coffre.</summary>
    Chest,

    /// <summary>La marmite de la maison : on se sert, même quand tout le monde dort.</summary>
    Supper,

    /// <summary>Un chantier du village (identifiant : le chantier).</summary>
    Work,

    /// <summary>Le jeu d'adresse d'une fête.</summary>
    Fair,

    /// <summary>La table du banquet, un jour de fête.</summary>
    Banquet,

    /// <summary>Monter dans la carriole des voyageurs.</summary>
    Coach,
}

/// <summary>Un point d'interaction : « E : lire le tableau de la guilde ».</summary>
/// <param name="Id">Identifiant (habitant, onglet…).</param>
/// <param name="Kind">Ce que fait l'interaction.</param>
/// <param name="Prompt">Texte affiché (« lire le tableau de la guilde »).</param>
/// <param name="Position">Position au sol.</param>
/// <param name="Reach">Distance à partir de laquelle on peut interagir.</param>
public sealed record TownInteraction(string Id, TownInteractionKind Kind, string Prompt, Vector2 Position, float Reach = 2f);

public static class TownInteractions
{
    /// <summary>
    /// L'interaction proposée au héros : la plus proche parmi celles à portée. À distance égale,
    /// un habitant passe avant un objet (on vient d'abord voir les gens).
    /// </summary>
    public static TownInteraction? Nearest(Vector2 hero, IEnumerable<TownInteraction> interactions)
        => interactions
            .Select(i => (Interaction: i, Distance: Vector2.Distance(hero, i.Position)))
            .Where(p => p.Distance <= p.Interaction.Reach)
            .OrderBy(p => p.Distance)
            .ThenBy(p => p.Interaction.Kind == TownInteractionKind.Talk ? 0 : 1)
            .Select(p => p.Interaction)
            .FirstOrDefault();
}
