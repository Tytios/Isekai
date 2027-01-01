using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Presentation.Cameras;
using Isekai.Core;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Marche du héros en exploration (§4) : libre, sans dalles. Au clavier, au clic, ou en gardant
/// le bouton enfoncé ; le héros prend de l'élan, tourne en douceur et glisse le long des obstacles.
/// </summary>
/// <remarks>
/// Les dalles restent la mesure des règles (perception, brouillard, fatigue, rencontres) : quand
/// le héros passe de l'une à l'autre, <see cref="EnterCell"/> applique ces règles. Pour un clic, on
/// cherche un chemin de dalle en dalle, puis on le « tend » : le héros coupe tout droit dès que
/// rien ne gêne, jusqu'au point exact qui a été cliqué.
/// </remarks>
public partial class WorldController
{
    private const float HeroAcceleration = 11f;
    private const float HeroBraking = 16f;
    private const float HeroRadius = 0.4f;

    /// <summary>Bouton gardé enfoncé plus longtemps que cela : le héros suit la souris.</summary>
    private const double HoldDelay = 0.28;

    private readonly List<Vector3> _heroRoute = new();
    private Vector3 _heroVelocity;
    private System.Action? _onArrival;
    private WorldMonster? _chased;
    private double _nextChaseAt;
    private double _pressedAt = -1;
    private double _stuckFor;
    private MeshInstance3D? _groundMark;
    private Tween? _markTween;

    /// <summary>Le héros est en train de marcher.</summary>
    private bool HeroMoving => _heroVelocity.LengthSquared() > 0.05f;

    /// <summary>Oublie la destination en cours. <paramref name="halt"/> : arrêt net (fenêtre, combat).</summary>
    private void StopWalking(bool halt = true)
    {
        _heroRoute.Clear();
        _onArrival = null;
        _chased = null;
        _pressedAt = -1;
        if (halt)
        {
            _heroVelocity = Vector3.Zero;
        }
    }

    /// <summary>Marche jusqu'à ce point (ou au plus près), puis fait <paramref name="onArrival"/>.</summary>
    private void WalkTo(Vector3 destination, System.Action? onArrival = null, WorldMonster? chased = null)
    {
        _heroRoute.Clear();
        _heroRoute.AddRange(FindRoute(_heroView.GlobalPosition, destination, chased));
        _onArrival = onArrival;
        if (chased is not null && _chased != chased)
        {
            _chargedFirst = !chased.Awareness.Alerted && Flat2(chased.View.GlobalPosition - _heroView.GlobalPosition).Length() < AttackReach;
        }

        _chased = chased;
        _nextChaseAt = _time + 0.4;
        _stuckFor = 0;
        CameraRig.FollowTarget = _heroView;
        if (_heroRoute.Count == 0)
        {
            Arrive();
        }
    }

    private List<Vector3> FindRoute(Vector3 from, Vector3 to, WorldMonster? chased)
    {
        HexCoord goal = Grid.WorldToCell(to);
        // On contourne les monstres, sauf celui qu'on vise : aller sur lui, c'est l'attaquer.
        HashSet<HexCoord> occupied = _monsters.Where(m => m != chased).Select(m => m.Cell).ToHashSet();
        occupied.Remove(goal);
        var points = new List<Vector3>();
        if (goal != _heroCell && !ClearLine(from, to, occupied))
        {
            // Les dalles de bâtiments ont des passages : c'est ClearLine et CanStandAt qui en décident.
            List<HexCoord>? path = HexPathfinder.FindPath(_map, _heroCell, goal, c => occupied.Contains(c) || (c != goal && (c == _camp || _villageBuildingCells.Contains(c))));
            if (path is { Count: > 1 })
            {
                points.AddRange(path.Take(path.Count - 1).Select(c => Grid.CellToWorld(c)));
            }
        }

        points.Add(to);

        // Chemin tendu : depuis chaque point, on vise le plus lointain qu'on atteint tout droit.
        var route = new List<Vector3>();
        Vector3 at = from;
        for (int i = 0; i < points.Count;)
        {
            int next = i;
            for (int j = points.Count - 1; j > i; j--)
            {
                if (ClearLine(at, points[j], occupied))
                {
                    next = j;
                    break;
                }
            }

            at = points[next];
            route.Add(at);
            i = next + 1;
        }

        return route;
    }

    private bool ClearLine(Vector3 from, Vector3 to, HashSet<HexCoord> occupied)
    {
        Vector3 flat = new(to.X - from.X, 0f, to.Z - from.Z);
        int steps = Mathf.CeilToInt(flat.Length() / 0.8f);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 point = from + flat * (i / (float)steps);
            if (!CanStandAt(point) || occupied.Contains(Grid.WorldToCell(point)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Une image de marche : vitesse voulue, élan, obstacles, relief.</summary>
    private void WalkHero(float delta)
    {
        if (TickLeap(delta))
        {
            return;
        }

        if (Perched)
        {
            _pressedAt = -1;
        }

        FollowPointer();
        Vector3 desired = DesiredVelocity();
        float change = desired.LengthSquared() >= _heroVelocity.LengthSquared() ? HeroAcceleration * (Pouncing ? 4f : 1f) : HeroBraking;
        _heroVelocity = _heroVelocity.MoveToward(desired, change * delta);
        if (MoveAloft(delta) || _heroVelocity.LengthSquared() < 1e-4f)
        {
            return;
        }

        Vector3 from = _heroView.GlobalPosition;
        Vector3 step = _heroVelocity * delta;
        // Essai direct, puis glissement sur un seul axe si l'eau ou un mur barre la route.
        Vector3? found = null;
        foreach (Vector3 candidate in new[] { from + step, from + new Vector3(step.X, 0f, 0f), from + new Vector3(0f, 0f, step.Z) })
        {
            Vector3 pushed = PushOut(candidate);
            if (CanStandAt(pushed))
            {
                found = pushed;
                break;
            }
        }

        Vector3 to = Grid.OnGround(found ?? from);
        float moved = new Vector2(to.X - from.X, to.Z - from.Z).Length();
        // Bloqué contre un obstacle : on renonce au lieu de marcher sur place.
        _stuckFor = moved < step.Length() * 0.25f ? _stuckFor + delta : 0;
        if (found is null || _stuckFor > 0.5)
        {
            _heroVelocity = Vector3.Zero;
            if (_heroRoute.Count > 0)
            {
                Arrive();
            }
        }

        _heroView.GlobalPosition = to;
        if (moved > 1e-3f)
        {
            _heroView.FaceTowards(to + _heroVelocity);
        }

        HexCoord cell = Grid.WorldToCell(to);
        if (cell != _heroCell)
        {
            EnterCell(cell);
        }
    }

    private readonly WalkHeading _heading = new();

    private Vector3 DesiredVelocity()
    {
        // Fatigue moyenne : la marche ralentit (§7.8) ; le sprint la presse.
        float speed = Pouncing ? PounceSpeed : HeroSpeed;
        Vector2 input = Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack);
        if (input != Vector2.Zero && (WalksWithKeys || Perched) && !Pouncing)
        {
            StopWalking(halt: false);
            CameraRig.FollowTarget = _heroView;
            return _heading.Read(input, CameraRig, _time) * speed;
        }

        _heading.Release(CameraRig);

        if (_chased is { } prey && _time >= _nextChaseAt)
        {
            if (_monsters.Contains(prey) && prey.View.Visible)
            {
                WalkTo(prey.View.GlobalPosition, null, prey);
            }
            else
            {
                StopWalking(halt: false);
            }
        }

        while (_heroRoute.Count > 0)
        {
            Vector3 toNext = _heroRoute[0] - _heroView.GlobalPosition;
            toNext.Y = 0f;
            float distance = toNext.Length();
            bool last = _heroRoute.Count == 1;
            // Les coins se prennent larges ; on ne s'arrête précisément qu'à l'arrivée.
            if (distance < (last ? 0.12f : 0.9f))
            {
                _heroRoute.RemoveAt(0);
                if (last)
                {
                    Arrive();
                }

                continue;
            }

            float wanted = last ? Mathf.Min(speed, Mathf.Sqrt(2f * HeroBraking * 0.7f * distance)) : speed;
            return toNext / distance * wanted;
        }

        return Vector3.Zero;
    }

    private void Arrive()
    {
        System.Action? then = _onArrival;
        StopWalking(halt: false);
        HideGroundMark();
        then?.Invoke();
    }

    /// <summary>Bouton gauche gardé enfoncé : la destination suit la souris.</summary>
    private void FollowPointer()
    {
        if (_pressedAt < 0)
        {
            return;
        }

        if (!Input.IsMouseButtonPressed(MouseButton.Left))
        {
            _pressedAt = -1;
            return;
        }

        if (_time - _pressedAt >= HoldDelay && (InDen ? DenPoint(GetViewport().GetMousePosition()) : Grid.PickGround(Camera, GetViewport().GetMousePosition())) is { } point)
        {
            double pressed = _pressedAt;
            _heroRoute.Clear();
            _heroRoute.Add(point);
            _onArrival = null;
            _chased = null;
            _pressedAt = pressed;
            HideGroundMark();
        }
    }

    /// <summary>Le héros peut-il se tenir à ce point du monde ?</summary>
    private bool CanStandAt(Vector3 point)
    {
        if (!_map.Contains(Grid.WorldToCell(point)) || Grid.Terrain!.IsUnderWater(Flat(point)))
        {
            return false;
        }

        // Le feu de camp et sa tente occupent le centre de leur dalle.
        Vector3 fire = Grid.CellToWorld(_camp);
        return new Vector2(point.X - fire.X, point.Z - fire.Z).Length() > CampObstacleRadius && ClearOfBuildings(point);
    }

    private Vector3 PushOut(Vector3 point)
    {
        System.Numerics.Vector2 pushed = Grid.Terrain!.PushOut(Flat(point), Grid.WorldToCell(point), HeroRadius);
        return new Vector3(pushed.X, point.Y, pushed.Y);
    }

    /// <summary>Pose un marcheur sur le relief, écarté des troncs (monstres et aventuriers).</summary>
    private Vector3 SettleOnGround(Vector3 point)
        => Town.TavernView.Holds(point) ? point with { Y = Rooms.FirstOrDefault(r => r.Near(point))?.FloorAt(point) ?? Town.TavernView.Depth } : Grid.OnGround(PushOut(point));

    private static System.Numerics.Vector2 Flat(Vector3 point) => new(point.X, point.Z);

    /// <summary>Le héros passe sur une autre dalle : les règles du monde s'appliquent.</summary>
    private void EnterCell(HexCoord cell)
    {
        _heroCell = cell;
        LookAround();
        RefreshFog(walking: true);
        SaveIfDue();
        if (_stamina.WalkStep(Weather.Effort * (_blessings.Has(Boon.Road, PlaySeconds) ? Blessings.RoadEffort : 1f)))
        {
            RefreshExplorationHud();
        }
    }

    // ───────────────────────────── Escorte ─────────────────────────────

    /// <summary>
    /// Les groupes qui escortent le héros marchent derrière lui, en petite colonne : on part en
    /// expédition ensemble. Chacun vise une place dans la formation, selon le sens de la marche.
    /// </summary>
    private void WalkEscort(float delta)
    {
        int rank = 0;
        foreach (WorldParty party in _parties.Where(p => InFormation(p)))
        {
            foreach (PartyMember member in party.Members)
            {
                rank++;
                Vector3 at = member.View.GlobalPosition;
                float side = (rank % 2 == 0 ? 1f : -1f) * (0.9f + 0.25f * (rank % 3));
                Vector3 place = _heroView.GlobalPosition - _heroView.Forward * (1.5f + 0.95f * rank) + _heroView.Forward.Cross(Vector3.Up) * side;
                Vector3 toPlace = new(place.X - at.X, 0f, place.Z - at.Z);
                float distance = toPlace.Length();
                // Zone morte : à l'arrêt, chacun garde sa place au lieu de piétiner.
                if (distance < (HeroMoving ? 0.15f : 1.1f))
                {
                    continue;
                }

                float speed = Mathf.Min(distance * 2.2f, Mathf.Max(WalkSpeed, HeroSpeed) * (distance > 6f ? 1.7f : 1.15f));
                Vector3 next = SettleOnGround(at + toPlace / distance * Mathf.Min(distance, speed * delta));
                if (CanStandAt(next))
                {
                    member.View.GlobalPosition = next;
                    member.View.FaceTowards(next + toPlace);
                }
            }

            party.Cell = Grid.WorldToCell(party.Members[0].View.GlobalPosition);
        }
    }

    /// <summary>Le groupe escorte le héros et l'a rejoint.</summary>
    private bool InFormation(WorldParty party)
        => Escorts(party) && !party.Busy && !party.IsMoving && party.RemotePeer is null && party.Members.Count > 0
            && party.Cell.DistanceTo(_heroCell) <= 2;

    // ───────────────────────────── Souris ─────────────────────────────

    /// <summary>Clic gauche dans le monde : attaquer, aborder, entrer, ou simplement marcher.</summary>
    private void ClickWorld()
    {
        Vector2 mouse = GetViewport().GetMousePosition();
        if (_monsters.Where(m => m.View.Visible && !m.Busy).Select(m => (Target: m, Gap: ScreenGap(m.View, mouse))).Where(p => p.Gap < 1f).OrderBy(p => p.Gap).Select(p => p.Target).FirstOrDefault() is { } prey)
        {
            WalkTo(prey.View.GlobalPosition, null, prey);
            MarkGround(prey.View.GlobalPosition, hostile: true);
            return;
        }

        if (_parties.Where(p => p.Members.Any(m => m.View.Visible && ScreenGap(m.View, mouse) < 1f)).FirstOrDefault() is { } party)
        {
            ApproachParty(party);
            return;
        }

        if (Grid.PickGround(Camera, mouse) is not { } point)
        {
            return;
        }

        if (Flat(point - Grid.CellToWorld(_camp)).Length() < CampObstacleRadius)
        {
            GoToCamp();
        }
        else if (Hamlet is not null && Hamlet.Holds(point))
        {
            GoToVillage();
        }
        else
        {
            WalkTo(point);
            _pressedAt = _time;
            MarkGround(point, hostile: false);
        }
    }

    /// <summary>Écart entre la souris et la silhouette d'une unité ; moins de 1 : elle est dessus.</summary>
    private float ScreenGap(UnitView view, Vector2 mouse)
    {
        Vector3 feet = view.GlobalPosition;
        if (Camera.IsPositionBehind(feet))
        {
            return float.MaxValue;
        }

        Vector2 low = Camera.UnprojectPosition(feet);
        Vector2 high = Camera.UnprojectPosition(feet + Vector3.Up * view.Visual.LabelHeight);
        Vector2 nearest = Geometry2D.GetClosestPointToSegment(mouse, low, high);
        return mouse.DistanceTo(nearest) / Mathf.Max(22f, low.DistanceTo(high) * 0.45f);
    }

    /// <summary>Anneau posé au sol à la destination, qui s'efface.</summary>
    private void MarkGround(Vector3 point, bool hostile)
    {
        if (_groundMark is null)
        {
            _groundMark = new MeshInstance3D
            {
                Name = "GroundMark",
                Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.5f, Rings = 24, RingSegments = 4 },
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_groundMark);
        }

        _markTween?.Kill();
        _groundMark.Visible = true;
        _groundMark.GlobalPosition = Grid.OnGround(point) + Vector3.Up * 0.06f;
        _groundMark.Scale = Vector3.One * 1.5f;
        var material = (StandardMaterial3D)_groundMark.MaterialOverride;
        // Braise pour une attaque, Or pour une destination (charte graphique).
        material.AlbedoColor = hostile ? new Color(1f, 0.302f, 0.369f, 0.95f) : new Color(1f, 0.784f, 0.341f, 0.9f);
        _markTween = CreateTween();
        _markTween.TweenProperty(_groundMark, "scale", Vector3.One, 0.2).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        _markTween.TweenProperty(material, "albedo_color:a", 0f, 0.9).SetDelay(0.5);
        _markTween.TweenCallback(Callable.From(HideGroundMark));
    }

    private void HideGroundMark()
    {
        if (_groundMark is not null)
        {
            _groundMark.Visible = false;
        }
    }
}
