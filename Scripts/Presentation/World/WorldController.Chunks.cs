using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Data;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Monde en chunks (§5) et monstres vétérans : chargement des chunks autour du héros, repaires
/// générés au-delà de la zone faite à la main, niveaux et titres gagnés en tuant.
/// </summary>
public partial class WorldController
{
    /// <summary>Côté d'un chunk, en dalles.</summary>
    [ExportGroup("Monde")]
    [Export(PropertyHint.Range, "4,32")]
    public int ChunkSize { get; set; } = 10;

    /// <summary>Chunks chargés autour de celui du héros (1 : bloc de 3 × 3).</summary>
    [Export(PropertyHint.Range, "1,3")]
    public int ChunkLoadRadius { get; set; } = 1;

    private ChunkedWorld _world = null!;
    private ChunkCoord? _heroChunk;
    private string _chunkKey = string.Empty;
    private readonly List<MonsterResource> _wildSpecies = new();

    /// <summary>Niveaux en plus des repaires générés (éloignement), par repaire.</summary>
    private readonly Dictionary<HexCoord, int> _lairBonus = new();

    private Veterans _veterans = new();

    private void SetUpChunks()
    {
        _world = new ChunkedWorld(Seed, WorldRadius, ChunkSize, ChunkLoadRadius, VillageClearings().Append(HexCoord.Zero).Append(_camp));
        _map = _world.Map;
        Grid.BuildStreaming(_map, (ChunkLoadRadius * 2 + 1) * ChunkSize);
        _wildSpecies.AddRange(Spawns.Select(s => s.Monster).OfType<MonsterResource>().Where(m => m.Visual is not null).Distinct().OrderBy(m => m.Id, System.StringComparer.Ordinal));
    }

    /// <summary>Vrai si la dalle est de la terre ferme, même hors des chunks chargés.</summary>
    private bool IsLand(HexCoord cell) => _world.CellAt(cell).Terrain != HexTerrain.Water;

    /// <summary>
    /// Charge les chunks autour du héros et décharge les autres, avec leurs repaires générés. Ne
    /// fait rien tant que le héros reste dans le même chunk.
    /// </summary>
    /// <returns>Vrai si des chunks ont changé (le brouillard est alors à redessiner).</returns>
    private bool RefreshChunks(bool force = false)
    {
        var chunk = ChunkCoord.Of(_heroCell, ChunkSize);
        // Partie à deux : l'hôte garde aussi chargés les chunks autour du héros de l'invité.
        List<HexCoord> centers = _parties.Where(p => p.RemotePeer is not null).Select(p => p.Cell).Prepend(_heroCell).ToList();
        string key = string.Join(";", centers.Select(c => ChunkCoord.Of(c, ChunkSize)));
        if (!force && _chunkKey == key)
        {
            return false;
        }

        bool heroMoved = _heroChunk != chunk;
        _heroChunk = chunk;
        _chunkKey = key;
        var (added, removed) = _world.Refresh(centers);
        foreach (ChunkCoord gone in removed)
        {
            Grid.RemoveChunk(ChunkName(gone));
            foreach (HexCoord lair in _activeLairs.Keys.Where(l => _lairBonus.ContainsKey(l) && ChunkCoord.Of(l, ChunkSize) == gone).ToList())
            {
                _activeLairs.Remove(lair);
            }

            // Les monstres des repaires générés partent avec leur chunk (ils reviendront au rechargement).
            foreach (WorldMonster monster in _monsters.Where(m => !m.Busy && _lairBonus.ContainsKey(m.Home) && ChunkCoord.Of(m.Home, ChunkSize) == gone).ToList())
            {
                _monsters.Remove(monster);
                monster.View.QueueFree();
            }
        }

        foreach (ChunkCoord fresh in added)
        {
            Grid.AddChunk(ChunkName(fresh), fresh.Cells(ChunkSize));
            foreach (GeneratedLair lair in _world.LairsIn(fresh, _wildSpecies.Count))
            {
                _lairBonus[lair.Cell] = lair.LevelBonus;
                MonsterResource data = _wildSpecies[lair.Species];
                _activeLairs[lair.Cell] = data;
                bool present = _monsters.Any(m => m.Home == lair.Cell) || _monsterRespawns.Any(r => r.Home == lair.Cell);
                if (present || lair.Cell == _heroCell)
                {
                    continue;
                }

                // Repaire vidé par le héros (avant une sauvegarde) : il se repeuplera plus tard.
                if (_defeatedSpawns.Contains(Isekai.Simulation.Saves.SaveCodec.SpawnKey(data.Id, lair.Cell)))
                {
                    _monsterRespawns.Add((data, lair.Cell, _time + System.Math.Max(0, HeroKillRespawnDelay - _catchUpSeconds)));
                }
                else
                {
                    SpawnMonster(data, lair.Cell);
                }
            }
        }

        Core.Log.Info(LogCategory, $"Chunks : +{added.Count} −{removed.Count} autour du chunk ({chunk.X}, {chunk.Y}), {_monsters.Count} monstres.");
        if (!heroMoved && !force)
        {
            return added.Count > 0;
        }

        Grid.MoveFogWindow(new HexCoord((chunk.X - ChunkLoadRadius) * ChunkSize, (chunk.Y - ChunkLoadRadius) * ChunkSize));
        return true;
    }

    private static string ChunkName(ChunkCoord chunk) => $"Chunk_{chunk.X}_{chunk.Y}".Replace('-', 'm');

    /// <summary>Espèce du repaire : celle d'origine, ou celle vers laquelle son vétéran a évolué.</summary>
    private MonsterResource LairSpecies(MonsterResource data, HexCoord home)
    {
        string? evolved = _veterans.Of(LairKey(home))?.EvolvedInto;
        return evolved is null ? data : _wildSpecies.Concat(Spawns.Select(s => s.Monster).OfType<MonsterResource>()).FirstOrDefault(m => m.Id == evolved) ?? data;
    }

    private static string LairKey(HexCoord home) => $"{home.Q},{home.R}";

    /// <summary>Niveaux et nom d'un monstre qui (ré)apparaît à son repaire.</summary>
    private (int Bonus, string Name) LairIdentity(MonsterResource data, HexCoord home)
    {
        VeteranRecord? record = _veterans.Of(LairKey(home));
        int bonus = _lairBonus.GetValueOrDefault(home) + (record?.Levels ?? 0);
        string title = Veterans.Title(record);
        return (bonus, title.Length == 0 ? data.Name : $"{data.Name} {title}");
    }

    /// <summary>
    /// Le monstre a gagné contre le héros ou un groupe : il gagne des niveaux et un titre. S'il
    /// évolue, il retourne à son repaire et en revient transformé peu après.
    /// </summary>
    private void PromoteVeteran(WorldMonster monster, string victim, bool victimIsHero)
    {
        (VeteranRecord record, bool evolved) = _veterans.RecordVictory(monster.LairKey, victim, victimIsHero, monster.Data.EvolvesInto?.Id);
        (int bonus, string name) = LairIdentity(monster.Data, monster.Home);
        string before = monster.DisplayName;
        if (evolved)
        {
            _monsters.Remove(monster);
            BuryView(monster.View);
            _monsterRespawns.Add((monster.Data, monster.Home, _time + 20));
            string next = monster.Data.EvolvesInto?.Name ?? "?";
            Core.Log.Info(LogCategory, $"{before} évolue en {next} ({record.Victories} victoires).");
            Hud.Flash("UN MONSTRE ÉVOLUE", $"{before} a vaincu {victim}… et se transforme en {next}.", 3.0);
            return;
        }

        int gained = bonus - monster.LevelBonus;
        monster.LevelBonus = bonus;
        monster.Hp = System.Math.Min(monster.MaxHp, monster.Hp + gained * 3);
        monster.DisplayName = name;
        Core.Log.Info(LogCategory, $"{before} devient {name} (niveau {monster.Level}).");
        if (!victimIsHero)
        {
            Hud.Flash("RUMEUR", $"{victim} est tombé face à {name}. Il a pris du niveau (niv. {monster.Level}).", 2.6);
        }
    }

    /// <summary>Le monstre est mort sous les coups du héros ou d'aventuriers : sa lignée s'éteint.</summary>
    /// <returns>Le message à afficher si c'était un vétéran, sinon une chaîne vide.</returns>
    private string SlayVeteran(WorldMonster monster)
        => _veterans.Slain(monster.LairKey) is { } record ? $"{monster.DisplayName} est tombé ({record.Victories} victoire(s) à son actif)." : string.Empty;
}
