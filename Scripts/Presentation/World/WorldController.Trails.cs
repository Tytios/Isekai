using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Des pistes à suivre : des pas dans la terre, une fumée au loin, des affaires semées, et au bout une petite chose. Rien
/// ne les annonce. Les règles sont dans <see cref="Trails"/>, ce qui attend au bout dans <c>Data/Encounters/</c>.
/// </summary>
public partial class WorldController
{
    /// <summary>Un signe doit tenir à plat sur le sol.</summary>
    private const float SignFootprint = 1.2f;

    private readonly List<Node3D> _trailViews = new();
    private TrailLog _trailLog = new();

    /// <summary>Secondes de marche depuis la dernière chose qui s'est passée.</summary>
    private double _quiet;

    private bool TrailsAsleep => IsGuest || !_tutorial.IsDone || _combat is not null || InDen || InHamlet || MenuOpen;

    /// <summary>Deux fois par seconde : compter le calme, tracer une piste, l'oublier si elle est froide.</summary>
    private void TickTrails(double elapsed)
    {
        if (TrailsAsleep)
        {
            return;
        }

        if (_trailLog.Open is { } open)
        {
            if (open.End.DistanceTo(_heroCell) > Trails.Lost)
            {
                CloseTrail();
                ClearEncounter();
                return;
            }

            ShowTrail(open);
            StageTrailEnd(open);
            return;
        }

        // Une scène de route qu'on a dépassée ne compte plus : celui qui n'en veut pas a droit à autre chose.
        bool busy = (_encounterView is not null && _encounterCell.DistanceTo(_heroCell) <= Encounters.Nearest + 1) || _pendingFights.Count > 0 || _brawls.Count > 0;
        _quiet = busy ? 0 : HeroMoving ? _quiet + elapsed : _quiet;
        if (_quiet >= Trails.QuietSeconds)
        {
            // Pas la place ici : on réessaiera un peu plus loin.
            _quiet = Trails.QuietSeconds - 12;
            HexCoord ahead = Grid.WorldToCell(_heroView.GlobalPosition + (_heroVelocity.Normalized() * 40f));
            HexDirection? heading = ahead == _heroCell ? null : CombatArenaGenerator.DirectionBetween(_heroCell, ahead);
            if (Trails.Lay(_trailLog, Seed, _heroCell, heading, CanEndTrail, CanBearSign) is { } trail && !(_encounterView is not null && _fog.IsVisible(_encounterCell)))
            {
                _encounters = _encounters with { Id = null };
                ClearEncounter();
                OpenTrail(trail);
            }
        }
    }

    private bool CanEndTrail(HexCoord cell) => !_fog.IsVisible(cell) && _map.Contains(cell) && EncounterGround(cell) is not null;

    /// <summary>Jamais sous les yeux du joueur : une empreinte qui apparaît n'est plus une empreinte.</summary>
    private bool CanBearSign(HexCoord cell) => _map.IsWalkable(cell) && !_fog.IsVisible(cell) && !InVillage(cell) && !InCampZone(cell) && _map[cell].Feature is HexFeature.None && cell.Neighbors().Count(c => _world.CellAt(c).Feature == HexFeature.Trees) <= 2;

    private void OpenTrail(Trail trail)
    {
        _quiet = 0;
        _trailLog = _trailLog with { Count = _trailLog.Count + 1, Last = trail.Kind, Open = trail };
        Log.Info(LogCategory, $"Piste : {trail.Kind} vers {trail.End}, {trail.Signs.Count / 2} signe(s).");
        Note(NoteKind.Step, $"Piste posée : {trail.Kind}");
    }

    /// <summary>La cachette d'un gobelin épargné : ses pas y mènent, à partir d'ici.</summary>
    private bool OpenHideout(string? ambush)
    {
        if (_trailLog.Open is not null)
        {
            CloseTrail();
        }

        if (_encounterView is not null && !_fog.IsVisible(_encounterCell))
        {
            ClearEncounter();
        }

        foreach (HexCoord end in HexCoord.Range(_heroCell, 5).Where(c => c.DistanceTo(_heroCell) >= 2 && CanEndTrail(c)).OrderBy(c => c.DistanceTo(_heroCell)).ThenBy(c => c.Q).ThenBy(c => c.R))
        {
            List<HexCoord> signs = HexCoord.Line(_heroCell, end).Skip(1).SkipLast(1).Where(c => _map.IsWalkable(c)).ToList();
            if (signs.Count > 0 && _encounterView is null)
            {
                OpenTrail(Trails.Toward(TrailKind.Stash, end, signs) with { Ambush = ambush });
                return true;
            }
        }

        return false;
    }

    /// <summary>Pose les signes qui manquent, chacun tourné vers la suite.</summary>
    private void ShowTrail(Trail trail)
    {
        if (_trailViews.Count == 0)
        {
            List<HexCoord> cells = trail.SignCells().Where(c => _map.Contains(c)).ToList();
            for (int i = 0; i < cells.Count; i++)
            {
                if (trail.Kind == TrailKind.Smoke)
                {
                    break;
                }

                Vector3 here = Grid.CellToWorld(cells[i]);
                Vector3 next = Grid.CellToWorld(i + 1 < cells.Count ? cells[i + 1] : trail.End);
                PackedScene? spilled = trail.Kind == TrailKind.Brawl ? Catalog.TrailScuffle : trail.Kind == TrailKind.Trouble ? Catalog.TrailSpilled : null;
                if (spilled is not null && i % 2 == 0)
                {
                    var sign = spilled.Instantiate<Node3D>();
                    AddChild(sign);
                    sign.GlobalPosition = Grid.SetDown(here, SignFootprint, 1.5f);
                    sign.Scale = Vector3.One * 1.7f;
                    sign.RotationDegrees = new Vector3(0f, i * 70f, 0f);
                    _trailViews.Add(sign);
                }

                if (Catalog.TrailSteps is { } step)
                {
                    _trailViews.Add(Footprints(step, here, next));
                }
            }

            if (trail.Kind == TrailKind.Smoke)
            {
                Node3D smoke = SmokeColumn();
                AddChild(smoke);
                smoke.GlobalPosition = Grid.SetDown(Grid.CellToWorld(trail.End), EncounterFootprint, 2f);
                _trailViews.Add(smoke);
            }

            // Rien à voir en chemin (trop loin pour être chargé) : la prochaine fois.
        }

        foreach (Node3D view in _trailViews)
        {
            HexCoord cell = Grid.WorldToCell(view.GlobalPosition);
            // La fumée se voit de loin, c'est tout son intérêt.
            view.Visible = view is GpuParticles3D || _fog.IsVisible(cell) || _fog.Explored.Contains(cell);
        }
    }

    /// <summary>Une file de pas d'une dalle vers la suivante : gauche, droite, chacun à la hauteur du sol sous lui.</summary>
    private Node3D Footprints(PackedScene step, Vector3 from, Vector3 to)
    {
        const float Stride = 1.05f;
        var prints = new Node3D { Name = "Footprints" };
        AddChild(prints);
        prints.GlobalPosition = from;
        Vector3 way = ((to - from) with { Y = 0f }).Normalized();
        Vector3 side = way.Cross(Vector3.Up);
        int count = Mathf.Clamp((int)(Flat2(to - from).Length() * 0.62f / Stride), 4, 14);
        for (int i = 0; i < count; i++)
        {
            var print = step.Instantiate<Node3D>();
            prints.AddChild(print);
            // On ne marche pas droit : la file ondule un peu.
            print.GlobalPosition = Grid.OnGround(from + (way * (i * Stride)) + (side * ((i % 2 == 0 ? 0.24f : -0.24f) + (0.5f * Mathf.Sin(i * 0.45f)))));
            print.Rotation = new Vector3(0f, Mathf.Atan2(-way.X, -way.Z) + (0.12f * Mathf.Sin(i * 1.7f)), 0f);
            print.Scale = Vector3.One * 1.25f;
        }

        return prints;
    }

    /// <summary>Prépare ce qui attend au bout, avant que le héros ne le voie.</summary>
    private void StageTrailEnd(Trail trail)
    {
        if (!_map.Contains(trail.End))
        {
            return;
        }

        if (trail.Kind == TrailKind.Brawl)
        {
            if (trail.End.DistanceTo(_heroCell) <= 3)
            {
                CloseTrail(keepSigns: true);
                StageBrawl(trail.End);
            }

            return;
        }

        if (_encounterView is null)
        {
            List<EncounterResource> fits = Catalog.Encounters.Where(e => e.OnTrail && e.Trail == trail.Kind).ToList();
            if (fits.Count == 0)
            {
                CloseTrail();
                return;
            }

            StageEncounter(fits[Draw.For(Seed, "trail-end", _trailLog.Count).Next(0, fits.Count)], trail.End);
        }

        if (trail.Ambush is { } species && trail.End.DistanceTo(_heroCell) <= 2)
        {
            _trailLog = _trailLog with { Open = trail with { Ambush = null } };
            Ambush(species, trail.End);
        }
    }

    /// <summary>Il avait menti : deux des siens attendaient à côté du coffre.</summary>
    private void Ambush(string species, HexCoord at)
    {
        if (Species.FirstOrDefault(m => m.Id == species) is not { Visual: not null } kin)
        {
            return;
        }

        foreach (HexCoord cell in at.Neighbors().Where(c => _map.IsWalkable(c) && c != _heroCell && _monsters.All(m => m.Cell != c)).OrderByDescending(c => c.DistanceTo(_heroCell)).Take(2))
        {
            SpawnMonster(kin, cell);
            _monsters[^1].AlertUntil = _time + 30;
        }

        Log.Info(LogCategory, $"La cachette était gardée : {kin.Name}, en {at}.");
    }

    private void CloseTrail(bool keepSigns = false)
    {
        _trailLog = _trailLog with { Open = null };
        _quiet = 0;
        if (keepSigns)
        {
            // Les pas restent le temps qu'on s'éloigne : effacés d'un coup, on les verrait disparaître.
            foreach (Node3D view in _trailViews.ToList())
            {
                GetTree().CreateTimer(90).Timeout += () =>
                {
                    if (IsInstanceValid(view))
                    {
                        view.QueueFree();
                    }
                };
            }
        }
        else
        {
            foreach (Node3D view in _trailViews)
            {
                if (view is GpuParticles3D smoke)
                {
                    // Le feu est éteint : la dernière bouffée finit de monter.
                    smoke.Emitting = false;
                    GetTree().CreateTimer(smoke.Lifetime).Timeout += smoke.QueueFree;
                }
                else
                {
                    view.QueueFree();
                }
            }
        }

        _trailViews.Clear();
    }

    /// <summary>Le monde s'efface devant un combat ou un village : les signes aussi.</summary>
    private void HideTrail() => _trailViews.ForEach(v => v.Visible = false);

    /// <summary>Une colonne de fumée grise, deux fois plus haute que la forêt, un peu couchée par le vent.</summary>
    private static GpuParticles3D SmokeColumn()
    {
        var grow = new Curve();
        grow.AddPoint(new Vector2(0f, 0.22f));
        grow.AddPoint(new Vector2(1f, 1f));
        var fade = new Gradient { Offsets = new[] { 0f, 0.12f, 0.7f, 1f }, Colors = new[] { new Color(0.09f, 0.09f, 0.11f, 0f), new Color(0.11f, 0.11f, 0.13f, 0.85f), new Color(0.24f, 0.25f, 0.30f, 0.60f), new Color(0.42f, 0.44f, 0.50f, 0f) } };
        StandardMaterial3D puff = Atmosphere.GlowMaterial(Colors.White, 1f);
        puff.BlendMode = BaseMaterial3D.BlendModeEnum.Mix;
        puff.VertexColorUseAsAlbedo = true;
        // Le voile de l'air ne l'efface pas : elle doit se voir de l'autre bout de la vallée.
        puff.DisableFog = true;
        return new GpuParticles3D
        {
            Name = "Smoke",
            Amount = 170,
            Lifetime = 11f,
            Preprocess = 11f,
            ProcessMaterial = new ParticleProcessMaterial
            {
                Direction = new Vector3(0.12f, 1f, 0.05f),
                Spread = 3f,
                Gravity = new Vector3(0.22f, 0f, 0.08f),
                InitialVelocityMin = 3.4f,
                InitialVelocityMax = 4.2f,
                ScaleMin = 0.8f,
                ScaleMax = 1.3f,
                ScaleCurve = new CurveTexture { Curve = grow },
                ColorRamp = new GradientTexture1D { Gradient = fade },
            },
            VisibilityAabb = new Aabb(new Vector3(-14f, -1f, -14f), new Vector3(46f, 56f, 36f)),
            DrawPass1 = new QuadMesh { Size = new Vector2(11f, 11f), Material = puff },
        };
    }
}
