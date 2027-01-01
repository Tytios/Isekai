using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.World;

/// <summary>
/// « Rien ne se traverse » (retour de l'auteur, 01/01/2027) : chaque chose posée dans le monde est découpée en petits cubes, et
/// deux choses qui partagent trop de cubes sont signalées. Les arbres et les rochers entre eux sont laissés tranquilles.
/// </summary>
public partial class WorldController
{
    private const float VoxelSize = 0.15f;

    private sealed class Solid
    {
        public required string Name { get; init; }

        /// <summary>Ce qui l'a posé : deux pièces d'un même ensemble dessiné à la main ne sont pas comparées au monde.</summary>
        public required string Group { get; init; }

        public required List<(Mesh Mesh, Transform3D At)> Parts { get; init; }

        public Aabb Box { get; set; }

        /// <summary>Semé par le paysage (arbre, rocher).</summary>
        public bool IsWild { get; init; }

        /// <summary>Les petits cubes que touche sa surface, dans cette zone seulement.</summary>
        public HashSet<Vector3I> Cut(Aabb zone)
        {
            var found = new HashSet<Vector3I>();
            foreach ((Mesh mesh, Transform3D at) in Parts.Where(p => (p.At * p.Mesh.GetAabb()).Intersects(zone)))
            {
                Vector3[] faces = FacesOf(mesh);
                for (int i = 0; i + 2 < faces.Length; i += 3)
                {
                    Vector3 a = at * faces[i], b = at * faces[i + 1], c = at * faces[i + 2];
                    Vector3 low = a.Min(b).Min(c), high = a.Max(b).Max(c);
                    if (low.X > zone.End.X || low.Y > zone.End.Y || low.Z > zone.End.Z || high.X < zone.Position.X || high.Y < zone.Position.Y || high.Z < zone.Position.Z)
                    {
                        continue;
                    }

                    int n = Mathf.CeilToInt(Mathf.Max(a.DistanceTo(b), Mathf.Max(b.DistanceTo(c), c.DistanceTo(a))) / (VoxelSize * 0.7f));
                    for (int u = 0; u <= n; u++)
                    {
                        for (int v = 0; v <= n - u; v++)
                        {
                            Vector3 p = n == 0 ? a : a + ((b - a) * u / n) + ((c - a) * v / n);
                            if (zone.HasPoint(p))
                            {
                                found.Add((Vector3I)(p / VoxelSize).Floor());
                            }
                        }
                    }
                }
            }

            return found;
        }
    }

    /// <summary>Ce qui s'assemble exprès : remparts et tours, enseigne sur son bâtiment, toit sur ses murs, meubles adossés, branches mêlées.</summary>
    private static bool BelongTogether(Solid one, Solid two)
    {
        static string Model(Solid s) => s.Name[(s.Name.IndexOf('(', System.StringComparison.Ordinal) + 1)..].TrimEnd(')');
        static string Own(Solid s) => s.Name.Split('(')[0];
        bool Both(params string[] starts) => starts.Any(s => Model(one).StartsWith(s, System.StringComparison.Ordinal)) && starts.Any(s => Model(two).StartsWith(s, System.StringComparison.Ordinal));
        bool Signed(Solid a, Solid b) => Own(a) == "Sign_" + Own(b);
        bool Wall(Solid s) => Own(s) is "Shell" or "Wall" || Model(s).Contains("shell", System.StringComparison.Ordinal);
        return (one.Group.Length > 0 && one.Group == two.Group)
            && (Both("city_wall", "city_tower", "gate_") || Signed(one, two) || Signed(two, one) || (Own(one) is "Walls" && Own(two) is "Roof") || (Own(two) is "Walls" && Own(one) is "Roof")
                || Both("castle", "clock_hand", "library_door") || Wall(one) || Wall(two))
            || Both("pine", "broadleaf", "sapling", "tamarin", "letchi", "fanjan", "calumet", "vacoa");
    }

    private static readonly Dictionary<Mesh, Vector3[]> MeshFaces = new();

    private static Vector3[] FacesOf(Mesh mesh) => MeshFaces.TryGetValue(mesh, out Vector3[]? known) ? known : MeshFaces[mesh] = mesh.GetFaces();

    /// <summary>Tout ce qui est posé autour du héros. Le sol, l'eau, l'herbe, les pavés et les gens n'en sont pas.</summary>
    private List<Solid> Shapes()
    {
        var found = new List<Solid>();
        var skipped = new[] { "Ground", "Water", "Field", "RoadPaving", "Paving", "Floor", "Far", "Mist", "cart2", "ClockHand", "GateArch" };

        void Add(string name, string group, List<(Mesh Mesh, Transform3D At)> parts, bool wild)
        {
            if (parts.Count > 0)
            {
                found.Add(new Solid { Name = name, Group = group, Parts = parts, IsWild = wild, Box = parts.Select(p => p.At * p.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b)) });
            }
        }

        void Walk(Node node, string group)
        {
            if (node is UnitView or CpuParticles3D or GpuParticles3D or Label3D || node.IsQueuedForDeletion() || skipped.Any(s => node.Name.ToString().StartsWith(s, System.StringComparison.Ordinal)))
            {
                return;
            }

            if (node is MultiMeshInstance3D { Multimesh: { Mesh: { } mesh } many } batch)
            {
                float[] places = many.Buffer;
                int stride = many.InstanceCount == 0 ? 12 : places.Length / many.InstanceCount;
                for (int i = 0; i < many.InstanceCount; i++)
                {
                    int o = i * stride;
                    var at = new Transform3D(new Basis(new Vector3(places[o], places[o + 4], places[o + 8]), new Vector3(places[o + 1], places[o + 5], places[o + 9]), new Vector3(places[o + 2], places[o + 6], places[o + 10])),
                        new Vector3(places[o + 3], places[o + 7], places[o + 11]));
                    Add(batch.Name, group, new() { (mesh, batch.GlobalTransform * at) }, wild: group.Length == 0);
                }

                return;
            }

            if (node is Node3D thing && (node.SceneFilePath.EndsWith(".glb", System.StringComparison.Ordinal) || node is MeshInstance3D))
            {
                List<(Mesh, Transform3D)> parts = thing.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Concat(thing is MeshInstance3D self ? new[] { self } : System.Array.Empty<MeshInstance3D>())
                    .Where(m => m.Mesh is ArrayMesh && m.GetSkeletonPath().IsEmpty | m.Skin is null).Select(m => (m.Mesh, m.GlobalTransform)).ToList();
                string model = node.SceneFilePath.Length > 0 ? node.SceneFilePath.GetFile().GetBaseName() : node.Name;
                Add($"{node.Name}({model})", group, parts, wild: false);
                return;
            }

            foreach (Node child in node.GetChildren())
            {
                Walk(child, group.Length > 0 ? group : node is HamletView or RoomView ? node.Name : string.Empty);
            }
        }

        foreach (Node child in GetChildren().Concat(Grid.GetChildren()).Where(c => c != Grid).Distinct())
        {
            Walk(child, string.Empty);
        }

        return found;
    }

    /// <summary>Les paires qui se traversent, la plus profonde d'abord, et ce qui flotte sans rien toucher.</summary>
    private List<string> Clashes(System.Func<Aabb, bool>? only = null)
    {
        List<Solid> all = Shapes().Where(s => only?.Invoke(s.Box) ?? s.Box.Position.X < 2000f).ToList();
        List<Solid> placed = all.Where(s => !s.IsWild).ToList();
        var clashes = new List<(float Depth, string Text)>();
        var touching = new HashSet<Solid>();
        // Un quadrillage de huit mètres : on ne compare que des voisins.
        var squares = new Dictionary<(int, int), List<Solid>>();
        foreach (Solid solid in all)
        {
            for (int x = Mathf.FloorToInt(solid.Box.Position.X / 8f); x <= Mathf.FloorToInt(solid.Box.End.X / 8f); x++)
            {
                for (int z = Mathf.FloorToInt(solid.Box.Position.Z / 8f); z <= Mathf.FloorToInt(solid.Box.End.Z / 8f); z++)
                {
                    (squares.TryGetValue((x, z), out List<Solid>? list) ? list : squares[(x, z)] = new()).Add(solid);
                }
            }
        }

        var seen = new HashSet<(Solid, Solid)>();
        foreach (List<Solid> square in squares.Values)
        {
            for (int i = 0; i < square.Count; i++)
            {
                for (int j = i + 1; j < square.Count; j++)
                {
                    (Solid one, Solid two) = (square[i], square[j]);
                    if ((one.IsWild && two.IsWild) || !one.Box.Intersects(two.Box) || !seen.Add((one, two)))
                    {
                        continue;
                    }

                    if (BelongTogether(one, two))
                    {
                        touching.Add(one);
                        touching.Add(two);
                        continue;
                    }

                    Aabb zone = one.Box.Intersection(two.Box).Grow(VoxelSize);
                    HashSet<Vector3I> cubes = one.Cut(zone);
                    List<Vector3I> shared = two.Cut(zone).Where(cubes.Contains).ToList();
                    if (shared.Count == 0)
                    {
                        continue;
                    }

                    touching.Add(one);
                    touching.Add(two);
                    var size = new Vector3I(shared.Max(v => v.X) - shared.Min(v => v.X), shared.Max(v => v.Y) - shared.Min(v => v.Y), shared.Max(v => v.Z) - shared.Min(v => v.Z));
                    float depth = Mathf.Min(size.X, Mathf.Min(size.Y, size.Z)) * VoxelSize;
                    if (depth > 0.16f && shared.Count > 8)
                    {
                        Vector3 at = (Vector3)shared[shared.Count / 2] * VoxelSize;
                        clashes.Add((depth, $"{one.Group}:{one.Name} x {two.Group}:{two.Name} | {depth:0.00} m, {shared.Count} cubes en ({at.X:0.0} ; {at.Y:0.0} ; {at.Z:0.0})"));
                    }
                }
            }
        }

        IEnumerable<string> floating = placed.Where(s => !touching.Contains(s) && s.Box.Position.Y > -20f)
            .Select(s => (Solid: s, Gap: s.Box.Position.Y - new[] { s.Box.GetCenter(), s.Box.Position, s.Box.End, new Vector3(s.Box.Position.X, 0f, s.Box.End.Z), new Vector3(s.Box.End.X, 0f, s.Box.Position.Z) }.Max(Grid.GroundHeight))).Where(s => s.Gap > 0.2f)
            .Select(s => $"FLOTTE {s.Solid.Group}:{s.Solid.Name} | {s.Gap:0.00} m en {s.Solid.Box.GetCenter()}");
        // Un coin dans l'eau suffit à faire drôle : on regarde le centre et les quatre bords.
        IEnumerable<string> drowned = placed.Where(s => s.Box.Position.X < 2000f && s.Box.Position.Y > -20f)
            .Select(s => (Solid: s, Ground: Grid.GroundHeight(s.Box.GetCenter()) - Grid.GlobalPosition.Y)).Where(s => s.Ground < Isekai.Simulation.World.TerrainRelief.WaterLevel + 0.05f)
            .Select(s => $"NOYÉ {s.Solid.Group}:{s.Solid.Name} | fond à {s.Ground:0.00} m, bas à {s.Solid.Box.Position.Y:0.00} m, en {s.Solid.Box.GetCenter()}");
        return clashes.OrderByDescending(c => c.Depth).Select(c => c.Text).Concat(floating).Concat(drowned).ToList();
    }

    /// <summary>Autour du départ et dans tous les villages, la cour de Hilda retournée comprise : rien ne se traverse, rien ne flotte.</summary>
    private void ProbeOverlaps()
    {
        StandOn(HexCoord.Zero);
        RefreshFog(force: true);
        Erasures alive = _erasures;
        _erasures = new Erasures(new[] { Erasures.First });
        ClearTrainingCentre();
        BuildTrainingCentre();
        // Le contrôle voit-il quelque chose ? Un pantin posé au travers d'un autre doit se remarquer.
        Node3D bad = Catalog.TrainingDummy!.Visual!.Model!.Instantiate<Node3D>();
        Grid.AddChild(bad);
        bad.Scale = _trainingDummies[0].Scale;
        bad.GlobalPosition = _trainingDummies[0].GlobalPosition + new Vector3(0.4f, 0f, 0.2f);
        Probe(Clashes(box => box.Grow(0.5f).Intersects(new Aabb(bad.GlobalPosition, Vector3.One))).Count > 0, "le contrôle des objets qui se traversent ne voit rien");
        bad.Free();
        List<string> clashes = Clashes();
        Probe(clashes.Count == 0, $"{clashes.Count} objets se traversent ou flottent : {string.Join(" ; ", clashes.Take(4))}");
        Probe(_settlements.All(s => s.Hamlet is null || s.Known || !s.Hamlet.Visible || s.Hamlet.IsVeiled), "un village inconnu flotte dans le ciel");
        Probe(_shrines.Where(s => !s.Data.IsTemple).All(s => !s.View.Visible || _fog.IsVisible(Grid.WorldToCell(s.View.GlobalPosition)) || _fog.Explored.Contains(Grid.WorldToCell(s.View.GlobalPosition))), "un autel inconnu paraît suspendu dans le vide");
        List<string> villages = VillageClashes().ToList();
        Probe(villages.Count == 0, $"{villages.Count} objets se traversent dans les villages : {string.Join(" ; ", villages.Take(4))}");
        _erasures = alive;
        ClearTrainingCentre();
        BuildTrainingCentre();
    }

    /// <summary>
    /// Chaque village tel que le joueur peut le voir un jour : travaux à faire, en cours et finis, chaque fête, la carriole, et
    /// les villages morts à chaque étape. Ce qu'on pose aujourd'hui ne doit pas être à la place de ce qu'on bâtira demain.
    /// </summary>
    private IEnumerable<string> VillageClashes(int from = 0, int step = 1)
    {
        const string town = "res://Scenes/Town/", living = town + "Living/", fallen = town + "Fallen/";
        var states = new List<(string Name, string Base, string[] Parts)>();
        foreach ((string scene, string coach, string feast, string[] works) in new[]
        {
            ("Hamlet", "croisee", "feast_", new[] { "square", "stall", "dyke", "house" }),
            ("MineVillage", "combegrise", "mine_feast_", new[] { "bell", "winch", "bath", "glass" }),
        })
        {
            string[] Built(string stage) => works.Select(w => $"{living}{w}_{stage}.tscn").Append($"{living}coach_{coach}.tscn").ToArray();
            states.AddRange(new[] { "open", "building", "done" }.Select(stage => ($"{scene} {stage}", $"{town}{scene}.tscn", Built(stage))));
            states.AddRange(new[] { "spring", "summer", "autumn", "winter" }.Select(s => ($"{scene} {s}", $"{town}{scene}.tscn", Built("done").Append($"{living}{feast}{s}.tscn").ToArray())));
        }

        states.Add(("Capital", town + "Capital.tscn", new[] { living + "coach_capital.tscn" }));
        string[] files = DirAccess.GetFilesAt(fallen);
        foreach (string village in new[] { "essarts", "hauteclame", "valronce" })
        {
            for (int stage = 0; stage <= 5; stage++)
            {
                string life = $"{village}_life_{System.Math.Min(stage, 4)}", works = stage > 2 ? "_done" : "_open";
                states.Add(($"{village} {stage}", $"{fallen}{village}.tscn", files.Where(f => f.StartsWith(village + "_", System.StringComparison.Ordinal)
                        && (f.Contains(life) || f.Contains(works) || (stage == 5 && f.Contains("_feast")))).Select(f => fallen + f).Append($"{living}coach_{village}.tscn").ToArray()));
            }
        }

        for (int i = from; i < states.Count; i += step)
        {
            Node3D land = GD.Load<PackedScene>(states[i].Base).Instantiate<Node3D>();
            foreach (string part in states[i].Parts)
            {
                land.AddChild(GD.Load<PackedScene>(part).Instantiate());
            }

            AddChild(land);
            land.GlobalPosition = new Vector3(3000f, 60f, 0f);
            foreach (string clash in Clashes(box => box.Position.X > 2000f).Where(c => !c.StartsWith("FLOTTE", System.StringComparison.Ordinal)))
            {
                yield return $"{states[i].Name} {clash}";
            }

            land.Free();
        }
    }

    /// <summary>Développement, « --overlaps=1/3 » : fait le tour des lieux du monde (ce tiers-là) et écrit tout ce qui se traverse.</summary>
    private async Task ListOverlaps(string share)
    {
        int[] part = share.Split('/').Select(int.Parse).ToArray();
        _firstDays = new FirstDays(Days(), "done");
        List<(string Name, HexCoord Cell)> places = new() { ("départ", HexCoord.Zero) };
        places.AddRange(_settlements.Select(s => (s.Data.Name, s.Cell)));
        places.AddRange(_dungeonSites.Select(d => (d.Data.Id, d.Cell)));
        places.AddRange(_shrines.Select(s => (s.Data.Id, s.Cell)));
        places.AddRange(_landmarks.Select(l => ((string)l.View.Name, l.Cell)));
        places.AddRange(_ruins.Select(r => ("ruine", r)));
        places.AddRange(_bounties.Select(b => (b.Kind, b.Cell)));
        var told = new HashSet<string>();
        VillageClashes(part[0] - 1, part[1]).ToList().ForEach(c => GD.Print("TRAVERSE " + c));
        GD.Print($"VILLAGES {Time.GetTicksMsec()} ms");
        for (int i = part[0] - 1; i < places.Count; i += part[1])
        {
            StandOn(places[i].Cell);
            RefreshFog(force: true);
            await Frames(6);
            ulong start = Time.GetTicksMsec();
            List<string> clashes = Clashes();
            GD.Print($"LIEU {places[i].Name} {places[i].Cell} : {clashes.Count} en {Time.GetTicksMsec() - start} ms");
            clashes.Where(told.Add).ToList().ForEach(c => GD.Print("TRAVERSE " + c));
            if (i == 1)
            {
                HexCoord open = HexCoord.Range(HexCoord.Zero, 9).First(c => EncounterGround(c) is not null);
                foreach (Data.EncounterResource each in Catalog.Encounters.Concat(Catalog.Stories.SelectMany(s => s.Steps).Select(s => s.Scene?.Stage).OfType<Data.EncounterResource>()))
                {
                    Node3D scene = BuildScene(each, open);
                    scene.Visible = true;
                    Vector3 at = scene.GlobalPosition;
                    Clashes(box => box.Grow(1f).HasPoint(at with { Y = box.GetCenter().Y }) || box.GetCenter().DistanceTo(at) < 8f).ForEach(c => GD.Print($"TRAVERSE scène {each.Id} {c}"));
                    _obstacles.Remove(EncounterObstacle(at));
                    scene.Free();
                }
            }

            if (i == 0)
            {
                Erase();
                await Frames(2);
                Clashes().Where(told.Add).ToList().ForEach(c => GD.Print("MIROIR " + c));
            }
        }

        GetTree().Quit();
    }
}
