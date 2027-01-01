using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Coordonnées d'un chunk : un losange de <c>Size × Size</c> dalles en coordonnées axiales.</summary>
public readonly record struct ChunkCoord(int X, int Y)
{
    /// <summary>Chunk qui contient la dalle.</summary>
    public static ChunkCoord Of(HexCoord cell, int size) => new(FloorDiv(cell.Q, size), FloorDiv(cell.R, size));

    /// <summary>Les dalles du chunk.</summary>
    public IEnumerable<HexCoord> Cells(int size)
    {
        for (int q = 0; q < size; q++)
        {
            for (int r = 0; r < size; r++)
            {
                yield return new HexCoord(X * size + q, Y * size + r);
            }
        }
    }

    /// <summary>Les chunks à <paramref name="radius"/> pas ou moins (carré en coordonnées de chunk).</summary>
    public IEnumerable<ChunkCoord> Around(int radius)
    {
        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                yield return new ChunkCoord(X + dx, Y + dy);
            }
        }
    }

    private static int FloorDiv(int a, int b) => (int)Math.Floor(a / (double)b);
}

/// <summary>Un repaire généré dans un chunk : une espèce (indice dans la liste des espèces) et sa dalle.</summary>
public readonly record struct GeneratedLair(HexCoord Cell, int Species, int LevelBonus);

/// <summary>
/// Une zone périlleuse sur la route de la capitale (demande de l'auteur du 25/12/2026) : son propre paysage, plus de
/// repaires qu'ailleurs, et des bêtes plus fortes.
/// </summary>
/// <param name="Name">Son nom, tel qu'on le lit sur la carte.</param>
/// <param name="Center">Dalle centrale.</param>
/// <param name="Radius">Rayon, en dalles.</param>
/// <param name="Feature">Ce qui couvre le sol (forêt, rochers, collines).</param>
/// <param name="ExtraLevels">Niveaux en plus de ses bêtes, au-delà de ce que vaut déjà la distance.</param>
public sealed record PerilZone(string Name, HexCoord Center, int Radius, HexFeature Feature, int ExtraLevels)
{
    public bool Holds(HexCoord cell) => cell.DistanceTo(Center) <= Radius;
}

/// <summary>
/// Monde en chunks (notes de conception §5) : infini, généré à la demande autour du héros, et
/// identique à chaque lancement pour une même graine.
/// </summary>
/// <remarks>
/// <para>
/// Le cœur du monde (rayon <see cref="CoreRadius"/> autour de l'origine) est la zone faite « à la
/// main » (<see cref="SandboxWorldGenerator"/>) : villages, repaires réglés dans l'éditeur, ruines.
/// Au-delà, chaque dalle est calculée par <see cref="ProceduralTerrain.CellAt"/>, une fonction pure
/// de ses coordonnées : deux chunks voisins se raccordent donc sans couture, et un chunk déchargé
/// puis rechargé redevient le même.
/// </para>
/// <para>
/// Seuls les chunks proches du héros sont en mémoire (<see cref="Refresh(HexCoord)"/>) : la carte
/// <see cref="Map"/> grandit et rétrécit au fil de la marche. L'affichage suit les listes
/// « ajoutés / retirés » rendues par <see cref="Refresh(HexCoord)"/>.
/// </para>
/// </remarks>
public sealed class ChunkedWorld
{
    private readonly HexMap _core;
    private readonly HashSet<ChunkCoord> _loaded = new();
    private readonly HashSet<HexCoord> _clearings;
    private readonly HashSet<HexCoord> _causeways;
    private readonly IReadOnlyList<PerilZone> _perils;
    private readonly HashSet<HexCoord> _mounds = new();

    /// <param name="seed">Graine du monde.</param>
    /// <param name="coreRadius">Rayon de la zone faite à la main.</param>
    /// <param name="chunkSize">Côté d'un chunk, en dalles.</param>
    /// <param name="loadRadius">Chunks chargés autour de celui du héros (1 : bloc de 3 × 3).</param>
    /// <param name="clearings">Dalles gardées en prairie, avec leurs voisines (villages, départ, camp).</param>
    /// <param name="causeways">Dalles d'une grande route : ni eau, ni obstacle, ni repaire.</param>
    /// <param name="perils">Zones périlleuses, hors du cœur.</param>
    public ChunkedWorld(int seed, int coreRadius, int chunkSize, int loadRadius, IEnumerable<HexCoord> clearings, IEnumerable<HexCoord>? causeways = null, IReadOnlyList<PerilZone>? perils = null)
    {
        Seed = seed;
        CoreRadius = coreRadius;
        ChunkSize = chunkSize;
        LoadRadius = loadRadius;
        _clearings = clearings.SelectMany(c => HexCoord.Range(c, 1)).ToHashSet();
        _causeways = causeways?.ToHashSet() ?? new HashSet<HexCoord>();
        _perils = perils ?? Array.Empty<PerilZone>();
        _core = SandboxWorldGenerator.Generate(coreRadius, seed, _clearings.ToArray());
    }

    public int Seed { get; }

    public int CoreRadius { get; }

    public int ChunkSize { get; }

    public int LoadRadius { get; }

    /// <summary>Les dalles chargées (celle que lisent pathfinding, brouillard et affichage).</summary>
    public HexMap Map { get; } = new() { FeaturesBlockMovement = false };

    public IReadOnlySet<ChunkCoord> Loaded => _loaded;

    /// <summary>La zone faite à la main, entière (placement des ruines, indépendant du chargement).</summary>
    public HexMap Core => _core;

    /// <summary>Cette dalle devient une colline : une butte s'y lève (voir <see cref="Wayside"/>).</summary>
    public void RaiseHill(HexCoord cell)
    {
        _mounds.Add(cell);
        if (Map.Contains(cell))
        {
            Map[cell] = CellAt(cell);
        }
    }

    /// <summary>Contenu d'une dalle, chargée ou non (fonction pure de la graine).</summary>
    public HexCell CellAt(HexCoord cell)
    {
        if (_mounds.Contains(cell))
        {
            return new HexCell(HexTerrain.Grass, HexFeature.Hill);
        }

        if (cell.DistanceTo(HexCoord.Zero) <= CoreRadius)
        {
            return _core[cell];
        }

        if (_clearings.Contains(cell))
        {
            return new HexCell(HexTerrain.Grass);
        }

        // La route reste dégagée d'un bout à l'autre.
        if (_causeways.Contains(cell))
        {
            return new HexCell(HexTerrain.Grass);
        }

        // Plus d'une dalle sur deux prend le paysage de la zone : on la reconnaît, mais on peut encore quitter la route.
        HexCell wild = ProceduralTerrain.CellAt(cell, Seed);
        return wild.Terrain != HexTerrain.Water && PerilAt(cell) is { } peril && ProceduralTerrain.Hash(cell.Q, cell.R, Seed ^ 0x3D17) % 5 < 3 ? new HexCell(HexTerrain.Grass, peril.Feature) : wild;
    }

    /// <summary>La zone périlleuse où se trouve cette dalle.</summary>
    public PerilZone? PerilAt(HexCoord cell) => _perils.FirstOrDefault(p => p.Holds(cell));

    /// <summary>
    /// Charge les chunks autour de <paramref name="center"/> et décharge les autres.
    /// </summary>
    /// <returns>Les chunks ajoutés et retirés (l'affichage et les monstres suivent).</returns>
    public (IReadOnlyList<ChunkCoord> Added, IReadOnlyList<ChunkCoord> Removed) Refresh(HexCoord center) => Refresh(new[] { center });

    /// <summary>Charge les chunks autour de plusieurs points (partie à deux : les deux héros).</summary>
    public (IReadOnlyList<ChunkCoord> Added, IReadOnlyList<ChunkCoord> Removed) Refresh(IReadOnlyCollection<HexCoord> centers)
    {
        var wanted = centers.SelectMany(c => ChunkCoord.Of(c, ChunkSize).Around(LoadRadius)).ToHashSet();
        List<ChunkCoord> removed = _loaded.Where(c => !wanted.Contains(c)).ToList();
        List<ChunkCoord> added = wanted.Where(c => !_loaded.Contains(c)).OrderBy(c => c.X).ThenBy(c => c.Y).ToList();

        foreach (ChunkCoord chunk in removed)
        {
            _loaded.Remove(chunk);
            foreach (HexCoord cell in chunk.Cells(ChunkSize))
            {
                Map.Remove(cell);
            }
        }

        foreach (ChunkCoord chunk in added)
        {
            _loaded.Add(chunk);
            foreach (HexCoord cell in chunk.Cells(ChunkSize))
            {
                Map[cell] = CellAt(cell);
            }
        }

        return (added, removed);
    }

    /// <summary>
    /// Repaires d'un chunk hors du cœur : 0 à 2, sur des dalles praticables, d'une espèce tirée au
    /// hasard (la graine et le chunk fixent le tirage). Plus on s'éloigne de l'origine, plus les
    /// monstres sont forts (<see cref="GeneratedLair.LevelBonus"/>, +1 tous les 12 dalles).
    /// </summary>
    /// <param name="chunk">Le chunk.</param>
    /// <param name="speciesCount">Nombre d'espèces possibles (indices 0 à n−1).</param>
    public IReadOnlyList<GeneratedLair> LairsIn(ChunkCoord chunk, int speciesCount)
    {
        var lairs = new List<GeneratedLair>();
        if (speciesCount <= 0)
        {
            return lairs;
        }

        uint state = ProceduralTerrain.Hash(chunk.X, chunk.Y, Seed ^ 0x51A7);
        int count = (int)(state % 3);
        if (chunk.Cells(ChunkSize).Any(c => PerilAt(c) is not null))
        {
            count += 2;
        }

        List<HexCoord> cells = chunk.Cells(ChunkSize)
            .Where(c => c.DistanceTo(HexCoord.Zero) > CoreRadius + 2 && !_clearings.Contains(c) && !_causeways.Contains(c) && CellAt(c).Terrain != HexTerrain.Water)
            .ToList();

        for (int i = 0; i < count && cells.Count > 0; i++)
        {
            state = ProceduralTerrain.Hash((int)state, i, Seed);
            HexCoord cell = cells[(int)(state % (uint)cells.Count)];
            if (lairs.Any(l => l.Cell.DistanceTo(cell) < 3))
            {
                continue;
            }

            int species = (int)((state >> 8) % (uint)speciesCount);
            lairs.Add(new GeneratedLair(cell, species, Math.Max(0, (cell.DistanceTo(HexCoord.Zero) - CoreRadius) / 12) + (PerilAt(cell)?.ExtraLevels ?? 0)));
        }

        return lairs;
    }
}

/// <summary>
/// Terrain procédural : bruit de valeur (hachage des coordonnées, interpolé) pour des massifs de
/// forêt et des lacs qui s'étendent sur plusieurs dalles, plus un tirage par dalle pour les
/// rochers et collines isolés. Aucun état : la même dalle donne toujours le même terrain.
/// </summary>
public static class ProceduralTerrain
{
    public static HexCell CellAt(HexCoord cell, int seed)
    {
        // Coordonnées « à plat » (axial → cartésien) pour que le bruit ne soit pas étiré.
        double x = cell.Q + cell.R * 0.5;
        double y = cell.R * 0.866;

        if (Noise(x / 7.0, y / 7.0, seed ^ 0x1A4E) < 0.2)
        {
            return new HexCell(HexTerrain.Water);
        }

        uint roll = Hash(cell.Q, cell.R, seed) % 100;
        if (Noise(x / 4.5, y / 4.5, seed ^ 0x0F02) > 0.62)
        {
            return new HexCell(HexTerrain.Grass, roll < 80 ? HexFeature.Trees : HexFeature.None);
        }

        HexFeature feature = roll switch
        {
            < 6 => HexFeature.Trees,
            < 12 => HexFeature.Rock,
            < 16 => HexFeature.Hill,
            _ => HexFeature.None,
        };
        return new HexCell(HexTerrain.Grass, feature);
    }

    /// <summary>Hachage entier rapide (dispersion type « squirrel noise »).</summary>
    public static uint Hash(int a, int b, int seed)
    {
        unchecked
        {
            uint h = (uint)a * 0xB5297A4Du;
            h ^= (uint)b * 0x68E31DA4u;
            h ^= (uint)seed * 0x1B56C4E9u;
            h ^= h >> 8;
            h *= 0x9E3779B1u;
            h ^= h << 8;
            h ^= h >> 13;
            return h;
        }
    }

    /// <summary>Bruit de valeur lissé, entre 0 et 1.</summary>
    public static double Noise(double x, double y, int seed)
    {
        int x0 = (int)Math.Floor(x);
        int y0 = (int)Math.Floor(y);
        double fx = Smooth(x - x0);
        double fy = Smooth(y - y0);

        double Corner(int cx, int cy) => (Hash(cx, cy, seed) & 0xFFFF) / 65535.0;
        double top = Lerp(Corner(x0, y0), Corner(x0 + 1, y0), fx);
        double bottom = Lerp(Corner(x0, y0 + 1), Corner(x0 + 1, y0 + 1), fx);
        return Lerp(top, bottom, fy);
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
