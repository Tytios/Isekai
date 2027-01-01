using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les croyances du monde : la Spire d'Élumine, déesse de la lumière et seule à avoir un lieu de culte, et les petits autels
/// des dieux sans religion (la forêt, le lac, la pierre, les chemins, le vent). On s'y arrête une fois par jour, pour un
/// souffle ou un renseignement.
/// </summary>
public partial class WorldController
{
    private sealed record Shrine(ShrineResource Data, HexCoord Cell, Node3D View);

    private readonly List<Shrine> _shrines = new();

    /// <summary>Jour de la dernière visite, par dalle.</summary>
    private readonly Dictionary<HexCoord, int> _shrineDays = new();

    /// <summary>Bénédictions des petits dieux : une offrande par jour et par dieu, quel que soit l'autel.</summary>
    private readonly Blessings _blessings = new();

    private const float ShrineReach = 3f, SpireReach = 4.4f;

    /// <summary>À poser après tout le reste : aucun donjon, aucune ruine, aucun repère d'une partie commencée ne bouge.</summary>
    private void RaiseShrines(IReadOnlyCollection<HexCoord> avoid)
    {
        List<(HexCoord Cell, int Radius)> regions = _settlements.Select(s => (s.Cell, s.Data.IsRemote ? 9 : 3)).ToList();
        // La route de la capitale est longue : une halte à mi-chemin.
        if (_settlements.FirstOrDefault(s => s.Data.IsRemote) is { } city)
        {
            System.Numerics.Vector2 from = Grid.Layout.HexToWorld(RoadOrigin(city)), to = Grid.Layout.HexToWorld(city.Cell);
            regions.Add((Grid.WorldToCell(new Vector3((from.X + to.X) / 2f, 0f, (from.Y + to.Y) / 2f)), 0));
        }

        var taken = new HashSet<HexCoord>(avoid.Concat(_ruins).Concat(_dungeonSites.Select(d => d.Cell)).Concat(_landmarks.Select(l => l.Cell)));
        // Un village qui a son sanctuaire n'a pas besoin d'une halte à sa porte.
        bool Served(HexCoord cell) => _settlements.Any(s => s.Data.Sanctuary is not null && s.Cell.DistanceTo(cell) < 18);
        Dictionary<string, ShrineResource> kinds = Catalog.Shrines.ToDictionary(s => s.Id);
        IReadOnlyList<(string Id, HexCoord Cell)> places = Shrines.Place(kinds.Values.Select(s => s.ToNeed()).ToList(), regions, _world.CellAt, OnAnyRoad, Seed,
            (id, c) => !(kinds[id].IsTemple && Served(c)) && !InVillage(c) && taken.All(t => t.DistanceTo(c) > 1) && Settles(kinds[id], c));
        // Trois autels par petit dieu suffisent, le plus loin possible les uns des autres : ailleurs, autre chose (§5.6).
        foreach (IGrouping<string, HexCoord> of in places.GroupBy(p => p.Id, p => p.Cell))
        {
            (IReadOnlyList<HexCoord> kept, IReadOnlyList<HexCoord> freed) = Wayside.Thin(of.ToList(), kinds[of.Key].IsTemple ? int.MaxValue : Wayside.PerGod);
            _freedSites.AddRange(freed);
            foreach (HexCoord cell in kept)
            {
                Raise(kinds[of.Key], cell);
            }
        }

        foreach (HexCoord cell in _shrines.Select(s => s.Cell).Where(_map.Contains).DistinctBy(c => ChunkCoord.Of(c, ChunkSize)))
        {
            RebuildChunkOf(cell);
        }

        Log.Info(LogCategory, $"Lieux de croyance : {string.Join(", ", _shrines.Select(s => $"{s.Data.Id} {s.Cell}"))}.");
    }

    /// <summary>Le sol le porte-t-il ? Assez plat, au sec, et la Spire entière à côté du chemin.</summary>
    private bool Settles(ShrineResource kind, HexCoord cell)
    {
        Vector3 at = Grid.CellToWorld(cell);
        float around = kind.IsTemple ? 6f : 1.4f;
        return Grid.FootingAt(at, around, 0f).Drop < (kind.IsTemple ? 0.8f : 0.7f)
            && Enumerable.Range(0, 12).Select(i => Vector2.Right.Rotated(i / 12f * Mathf.Tau) * around)
                .Select(o => new System.Numerics.Vector2(at.X + o.X, at.Z + o.Y)).All(p => !Grid.Terrain!.Relief.IsOnRoad(p) && Grid.Terrain.Relief.Sample(p).Water < 0.1f);
    }

    private void Raise(ShrineResource kind, HexCoord cell)
    {
        if (kind.Model?.Instantiate<Node3D>() is not { } view)
        {
            Log.Error(LogCategory, $"Lieu de croyance sans modèle : {kind.Id}.");
            return;
        }

        // Il regarde le chemin ; celui du lac tourne le dos à l'eau, pour qu'on la voie derrière lui.
        Vector3 at = Grid.CellToWorld(cell);
        Vector3 Toward(System.Func<HexCoord, bool> which) => cell.Neighbors().Where(which).Aggregate(Vector3.Zero, (sum, n) => sum + Grid.CellToWorld(n) - at);
        Vector3 facing = kind.Ground == ShrineGround.Shore ? -Toward(c => _world.CellAt(c).Terrain == HexTerrain.Water) : Toward(OnAnyRoad);
        if (facing.Length() < 1f)
        {
            facing = Vector3.Forward.Rotated(Vector3.Up, ProceduralTerrain.Hash(cell.Q, cell.R, 43) % 360 * Mathf.Pi / 180f);
        }

        Grid.AddChild(view);
        view.Rotation = new Vector3(0f, Mathf.Atan2(-facing.X, -facing.Z), 0f);
        view.GlobalPosition = Grid.SetDown(at, kind.IsTemple ? 5.4f : 0.9f, 0f);
        foreach (GeometryInstance3D part in view.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
        {
            part.VisibilityRangeEnd = kind.IsTemple ? 260f : 90f;
        }

        _shrines.Add(new Shrine(kind, cell, view));
        if (kind.IsTemple)
        {
            // Visible de loin : son pied reste sous le voile des terres inconnues, comme celui des grands repères.
            Grid.Tower(view);
        }

        if (!kind.IsTemple)
        {
            _obstacles.Add((new Vector2(view.Position.X, view.Position.Z), kind.Girth));
            return;
        }

        // Les lames, une à une : on entre entre elles. Mêmes nombres que « spire » dans generer_autels.py.
        for (int i = 0; i < 14; i++)
        {
            float t = i / 13f, angle = Mathf.DegToRad(108f + (318f * t)), radius = 5.2f - (1.7f * t);
            Vector3 foot = view.Position + (view.Basis * new Vector3(Mathf.Cos(angle) * radius, 0f, -Mathf.Sin(angle) * radius));
            _obstacles.Add((new Vector2(foot.X, foot.Z), 0.45f));
        }

        _obstacles.Add((new Vector2(view.Position.X, view.Position.Z), 0.9f));
    }

    /// <summary>La vasque de chaque Spire s'allume à la nuit, comme les lampadaires.</summary>
    private void LightSpires()
    {
        foreach (Shrine shrine in _shrines.Where(s => s.Data.IsTemple))
        {
            LampView fire = LampView.Create(LampKind.Bowl, shrine.Cell.Q);
            shrine.View.AddChild(fire);
            _atmosphere.AddLamp(fire);
        }
    }

    private Offer? ShrineOffer(Vector3 hero)
    {
        Shrine? near = _shrines
            .Where(s => Flat2(s.View.GlobalPosition - hero).Length() <= (s.Data.IsTemple ? SpireReach : ShrineReach))
            .OrderBy(s => Flat2(s.View.GlobalPosition - hero).Length()).FirstOrDefault();
        return near is null ? null : new Offer(near.Data.Word.ToLowerInvariant(), () => OpenShrine(near), ContourKind.Use, near.View) { Word = near.Data.Word, Lesson = near.Data.Name };
    }

    /// <summary>Sols des sanctuaires (centre, rayon) : aucune herbe n'y pousse.</summary>
    /// <remarks>
    /// Le terrain se calcule avant que les villages soient posés : on ouvre donc leur scène juste pour lire la place. Lire ses
    /// propriétés sans l'ouvrir (<c>SceneState</c>) marche dans l'éditeur, mais pas dans le jeu exporté.
    /// </remarks>
    private List<(System.Numerics.Vector2 Center, float Radius)> SanctuaryFloors()
    {
        var floors = new List<(System.Numerics.Vector2, float)>();
        foreach (Settlement place in _settlements)
        {
            if (place.Data is not { Sanctuary: { } hall, Scene: { } scene })
            {
                continue;
            }

            var village = scene.Instantiate<Node3D>();
            if (village.GetNodeOrNull<Node3D>("Buildings/Sanctuary") is { } building)
            {
                Vector3 center = Grid.CellToWorld(place.Cell) + building.Position.Rotated(Vector3.Up, YawOf(place));
                floors.Add((new System.Numerics.Vector2(center.X, center.Z), hall.Floor));
            }

            village.Free();
        }

        return floors;
    }

    /// <summary>Le sanctuaire du village : la même visite, sous un toit. Sa dalle est celle du village.</summary>
    private void OpenSanctuary()
    {
        if (Hamlet?.GetNodeOrNull<Node3D>("Buildings/Sanctuary") is { } hall && _settlements.FirstOrDefault(s => s.Hamlet == Hamlet) is { Data.Sanctuary: { } data } here)
        {
            OpenShrine(new Shrine(data, here.Cell, hall));
        }
    }

    /// <summary>Ce qui agit en ce moment, sur une ligne : « BÉNÉDICTION : FORÊT ×2, VENT ».</summary>
    private string BlessingsText()
    {
        var active = _blessings.Active(PlaySeconds).Select(b => (Of: Catalog.Shrines.FirstOrDefault(s => s.Boon == b.Boon), b.Left)).Where(b => b.Of is not null)
            .Select(b => GameTranslation.Say(b.Of!.BoonName).ToUpperInvariant() + (b.Left > 0 ? $" ×{b.Left}" : string.Empty)).ToList();
        return active.Count == 0 ? string.Empty : $"\nBÉNÉDICTION : {string.Join(", ", active)}";
    }

    /// <summary>Élumine reçoit une fois par jour et par lieu ; un petit dieu, une fois par jour, où qu'on le trouve.</summary>
    private bool Listens(Shrine shrine)
        => shrine.Data.Boon != Boon.None ? _blessings.Listens(shrine.Data.Boon, Today) : Shrines.IsListening(_shrineDays.TryGetValue(shrine.Cell, out int day) ? day : null, Today);

    private void OpenShrine(Shrine shrine)
    {
        ShrineResource data = shrine.Data;
        bool Listening() => Listens(shrine);
        string text = data.BoonText.Length > 0 ? $"{data.Text}\n{data.BoonText}" : data.Text;
        StopWalking();
        _heroView.FaceTowards(shrine.View.GlobalPosition);
        _choiceMenu.Open(data.Name, Listening() ? text : data.Later, () => !Listening() ? System.Array.Empty<MenuChoice>() : new[]
        {
            new MenuChoice(data.Price > 0 ? $"{data.Choice}  ·  {Coins.Text(data.Price).ToUpperInvariant()}" : data.Choice, () => Honor(shrine), _purse.Copper >= data.Price),
        });
    }

    private string Honor(Shrine shrine)
    {
        ShrineResource data = shrine.Data;
        if (data.Price > 0)
        {
            if (!_purse.TrySpend(data.Price))
            {
                return data.Silence;
            }

            Game.Instance.Audio.Play(Sfx.Coins);
        }

        if (!_blessings.Receive(data.Boon, Today, PlaySeconds))
        {
            _shrineDays[shrine.Cell] = Today;
        }

        string said = data.Silence;
        if (data.Gift == ShrineGift.Rest)
        {
            _stamina.Recover(data.Stamina);
            said = $"{data.Answer}\n+{data.Stamina} endurance";
        }
        else if (Whisper(shrine) is { } told)
        {
            said = data.Answer.Replace("{quoi}", told.What).Replace("{lieu}", told.Where);
        }

        if (data.BoonText.Length > 0)
        {
            said = $"{said}\n{data.BoonText}";
        }

        RefreshExplorationHud();
        SaveNow();
        return said;
    }

    /// <summary>Ce que le dieu sait et que le héros ignore encore. Toujours vrai, jamais plus qu'un voisin bavard.</summary>
    private (string What, string Where)? Whisper(Shrine shrine)
    {
        Vector3 here = shrine.View.GlobalPosition;
        float Gap(Vector3 at) => Flat2(at - here).Length();
        (string, string)? Growing(params Profession[] trades) => _gatherSpots.Where(s => trades.Contains(s.Value.Data.Profession)).OrderBy(s => Gap(s.Value.View.GlobalPosition))
            .Select(s => ((string, string)?)(_itemsById[s.Value.Data.ItemId].Name.ToLowerInvariant(), Heading(s.Key, here))).FirstOrDefault();
        switch (shrine.Data.Gift)
        {
            case ShrineGift.Plant:
                return Growing(Profession.Herbalist);
            case ShrineGift.Ore:
                return Growing(Profession.Miner);
            case ShrineGift.Fish:
                return _fishSpots.OrderBy(s => s.Value.IsRare ? 0 : 1).ThenBy(s => Gap(s.Value.GlobalPosition))
                    .Select(s => ((string, string)?)(s.Value.IsRare ? "un gros poisson" : "du poisson", Heading(s.Key, here))).FirstOrDefault();
            case ShrineGift.Place:
                return _ruins.Select(r => (Cell: r, Name: "des ruines"))
                    .Concat(_dungeonSites.Select(d => (d.Cell, Name: "un donjon")))
                    .Concat(_shrines.Where(s => s.Data.IsTemple).Select(s => (s.Cell, Name: "une halte d'Élumine")))
                    .Where(p => !_fog.Explored.Contains(p.Cell)).OrderBy(p => p.Cell.DistanceTo(shrine.Cell))
                    .Select(p => ((string, string)?)(p.Name, Heading(p.Cell, here))).FirstOrDefault();
            case ShrineGift.Weather:
                return WeatherClock.Next(Seed, PlaySeconds) is { } next ? (next.Kind switch
                {
                    WeatherKind.Rain => "la pluie",
                    WeatherKind.Storm => "l'orage",
                    WeatherKind.Fog => "le brouillard",
                    WeatherKind.Snow => "la neige",
                    _ => "le beau temps",
                }, Soon(next.Hours)) : null;
            default:
                return null;
        }
    }

    /// <summary>Sur la carte, une fois vus : le nom pour la Spire, un petit signe pour les autels.</summary>
    private IEnumerable<(HexCoord Cell, string Name, MapSign Sign)> ShrinesOnMap()
        => _shrines.Where(s => _fog.Explored.Contains(s.Cell)).Select(s => (s.Cell, s.Data.IsTemple ? s.Data.Name : string.Empty, s.Data.IsTemple ? MapSign.Spire : MapSign.Altar));

    /// <summary>Développement, « --show=shrine:lake[:mètres[:menu]] » : devant le premier autel de ce nom.</summary>
    private async System.Threading.Tasks.Task ShowShrine(string[] parts)
    {
        Shrine shrine = _shrines.First(s => s.Data.Id == parts[1]);
        float away = parts.Length > 2 ? float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 5f;
        Vector3 at = shrine.View.GlobalPosition + (shrine.View.Basis * new Vector3(1.2f, 0f, -away));
        _heroCell = Grid.WorldToCell(at);
        RefreshChunks();
        _heroView.SnapTo(at with { Y = Grid.Terrain!.Relief.HeightAt(new System.Numerics.Vector2(at.X, at.Z)) });
        RefreshFog(force: true);
        Vector3 to = shrine.View.GlobalPosition - _heroView.GlobalPosition;
        CameraRig.RestoreYaw(Mathf.Atan2(-to.X, -to.Z));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(shrine.Data.IsTemple ? 9f : 5f);
        _monsters.ToList().ForEach(m => m.NextThinkAt = double.MaxValue);
        await Frames(4);
        if (parts.Length > 3)
        {
            OpenShrine(shrine);
        }
    }

    /// <summary>Chaque lieu existe, se tient au bon endroit, répond une fois par jour, et s'en souvient.</summary>
    private void ProbeShrines()
    {
        foreach (ShrineResource kind in Catalog.Shrines)
        {
            List<Shrine> of = _shrines.Where(s => s.Data == kind).ToList();
            Probe(of.Count >= 1, $"{kind.Id} : {of.Count} lieu(x) dans le monde");
            foreach (Shrine shrine in of)
            {
                Vector3 at = shrine.View.GlobalPosition;
                Probe(!Grid.Terrain!.Relief.IsOnRoad(new System.Numerics.Vector2(at.X, at.Z)), $"{kind.Id} barre le chemin en {shrine.Cell}");
                Probe(Mathf.Abs(Grid.Terrain!.Relief.HeightAt(new System.Numerics.Vector2(at.X, at.Z)) - at.Y) < 0.8f, $"{kind.Id} flotte en {shrine.Cell}");
            }

            if (of.Count == 0)
            {
                continue;
            }

            int before = _purse.Copper;
            _purse.Earn(kind.Price);
            string said = Honor(of[0]);
            Probe(said.Length > 0 && !said.Contains('{') && _purse.Copper == before, $"{kind.Id} répond : {said}");
            Probe(of.All(s => kind.Boon == Boon.None || !Listens(s)) && !Listens(of[0]), $"{kind.Id} répond deux fois le même jour");
            Probe(kind.Boon == Boon.None || (_blessings.Has(kind.Boon, PlaySeconds) && VillageHudText().Contains(GameTranslation.Say(kind.BoonName).ToUpperInvariant())), $"{kind.Id} : pas de bénédiction, ou on ne la voit pas");
        }

        Probe(CaptureSave().Hero.Blessings.Count == Catalog.Shrines.Count(s => s.Boon != Boon.None), "une bénédiction n'est pas sauvegardée");
        _shrineDays.Clear();
        _blessings.Restore(System.Array.Empty<Blessing>());
    }

    /// <summary>Un sanctuaire se visite pour de bon : on y entre depuis la porte du village, et les fidèles aussi.</summary>
    private void ProbeSanctuary(Settlement place, HamletView village)
    {
        if (place.Data.Sanctuary is null)
        {
            return;
        }

        Vector3 gate = village.GetNode<Node3D>("HeroStart").GlobalPosition;
        Probe(village.GetNodeOrNull("Buildings/Sanctuary") is not null, $"{place.Data.Name} : pas de sanctuaire");
        foreach (Vector3 spot in new[] { village.GetNode<Node3D>("Interactions/Sanctuary").GlobalPosition, village.PlacePosition("temple_a", 0), village.PlacePosition("temple_b", 0) })
        {
            Probe(village.IsClear(spot, 0.3f) && village.CanReach(gate, spot), $"{place.Data.Name} : on n'entre pas dans le sanctuaire en {village.ToLocal(spot)}");
        }

        OpenSanctuary();
        Probe(_choiceMenu.IsOpen, $"{place.Data.Name} : le sanctuaire ne s'ouvre pas");
        _choiceMenu.Close();
        var hall = new Shrine(place.Data.Sanctuary, place.Cell, village);
        _stamina.Spend(40);
        int tired = _stamina.Current;
        Honor(hall);
        Probe(_stamina.Current == tired + place.Data.Sanctuary.Stamina && !Shrines.IsListening(_shrineDays[place.Cell], Today), $"{place.Data.Name} : veiller ne repose pas, ou repose deux fois par jour");
        _choiceMenu.Close();
        _shrineDays.Clear();
    }
}
