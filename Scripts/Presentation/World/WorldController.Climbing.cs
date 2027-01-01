using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Vec2 = System.Numerics.Vector2;
using Vec3 = System.Numerics.Vector3;

namespace Isekai.Presentation.World;

/// <summary>
/// Sauter, et grimper sur les grands repères (demande de l'auteur, 01/01/2027) : des prises jusqu'au sommet, d'où l'on voit
/// tout le pays, et où un coffre attend. Tomber ne blesse pas ; une fois en haut, on connaît le chemin et l'on remonte d'un geste.
/// </summary>
/// <remarks>Les règles du corps sont dans <see cref="Climber"/> ; les prises, dans Data/Climbs, écrites avec les modèles.</remarks>
public partial class WorldController
{
    /// <summary>Un repère, son parcours et son coffre.</summary>
    private sealed record Climb(HexCoord Cell, Node3D View, ClimbResource Data, ClimbCourse Course, Node3D Chest);

    private const float ClimbReach = 17f, ChestReach = 1.9f;

    private readonly List<Climb> _climbs = new();
    private readonly Climber _body = new();

    /// <summary>Les sommets déjà atteints : on y remonte sans refaire le parcours.</summary>
    private readonly HashSet<HexCoord> _climbed = new();

    /// <summary>Les coffres ouverts, avec ce qu'on y a laissé.</summary>
    private readonly Dictionary<HexCoord, LootHeap> _summitHeaps = new();

    private Climb? _climb;
    private Vector3 _groundSpot;
    private bool _toldToJump, _caught, _reset;

    /// <summary>Hors du sol, sur un repère : les bêtes ne l'atteignent pas, et rien d'en bas ne lui parle.</summary>
    private bool Perched => _body.Climbing;

    private bool AtSummit => _climb is { } climb && _body.On == climb.Course.Ledges.Count - 1;

    private bool CanJump => !_riding && !InCart && !_gathering && !_waking && !_caught && !Pouncing && _leap is null;

    private void RaiseClimb(HexCoord cell, Node3D view, string model)
    {
        var data = GD.Load<ClimbResource>($"res://Data/Climbs/{model}.tres");
        ClimbCourse course = data.At(view.GlobalTransform);
        var chest = GD.Load<PackedScene>("res://Assets/Models/Generated/den/den_chest.glb").Instantiate<Node3D>();
        view.AddChild(chest);
        chest.Position = data.Chest;
        // Le dos au vide, la serrure vers le milieu de la plate-forme.
        Ledge top = course.Summit;
        Vector3 toMiddle = new Vector3(top.Top.X, top.Top.Y, top.Top.Z) - chest.GlobalPosition;
        chest.GlobalRotation = new Vector3(0f, Mathf.Atan2(-toMiddle.X, -toMiddle.Z), 0f);
        // Le coffre se contourne, il ne se traverse pas.
        course = course with { Drums = course.Drums.Append(new Drum(new Vec3(chest.GlobalPosition.X, top.Top.Y + 0.4f, chest.GlobalPosition.Z), 0.45f, 0.3f)).ToArray() };
        _climbs.Add(new Climb(cell, view, data, course, chest));
    }

    /// <summary>La touche du saut. Là où le sol est plat (village, salle, souterrain), c'est un simple bond sur place.</summary>
    private void Jump()
    {
        if (!CanJump)
        {
            return;
        }

        if (_crouching)
        {
            Crouch(false);
        }

        if (InHamlet || Indoors || InDen)
        {
            _heroView.Skip();
            return;
        }

        _body.AskLeap();
    }

    private Climb? ClimbAt(Vector3 point) => _climbs.FirstOrDefault(c => Flat2(c.View.GlobalPosition - point).Length() < ClimbReach);

    /// <summary>
    /// Une image en l'air, sur une prise ou au pied d'un parcours. Faux : on est en terrain ordinaire, la marche s'en charge.
    /// </summary>
    private bool MoveAloft(float delta)
    {
        Vector3 from = _heroView.GlobalPosition;
        _climb = ClimbAt(from);
        if (_caught)
        {
            return true;
        }

        if (_climb is null && !_body.Aloft && !_body.Wants)
        {
            return false;
        }

        // Une image trop longue se découpe : à trente images par seconde, on ne traverse pas une prise.
        int parts = Mathf.Max(1, Mathf.CeilToInt(delta / 0.02f));
        Vector3 at = from;
        for (int i = 0; i < parts && !_caught; i++)
        {
            at = StepAloft(at, _heroVelocity * (delta / parts), delta / parts);
            if (_reset)
            {
                // Reposé ailleurs pendant ce pas : sa nouvelle place est la bonne.
                _reset = false;
                return true;
            }
        }

        if (_caught)
        {
            return true;
        }

        _heroView.GlobalPosition = at;
        float moved = Flat2(at - from).Length(), wanted = Flat2(_heroVelocity).Length() * delta;
        _stuckFor = wanted > 1e-4f && moved < wanted * 0.25f ? _stuckFor + delta : 0;
        if (_stuckFor > 0.5 && _heroRoute.Count > 0)
        {
            Arrive();
        }

        if (moved > 1e-3f)
        {
            _heroView.FaceTowards((at + _heroVelocity) with { Y = at.Y });
        }

        if (_body.Aloft)
        {
            _heroView.Hang(_body.Fall);
        }

        HexCoord cell = Grid.WorldToCell(at);
        if (cell != _heroCell)
        {
            EnterCell(cell);
        }

        HintToJump(at);
        return true;
    }

    private Vector3 StepAloft(Vector3 from, Vector3 step, float delta)
    {
        // Près du sol, les troncs, les murs et l'eau arrêtent comme d'habitude ; plus haut, seule la paroi compte.
        bool low = _climb is null || (!Perched && from.Y < Grid.OnGround(from).Y + 0.6f);
        Vector3 to = from;
        foreach (Vector3 candidate in new[] { from + step, from + new Vector3(step.X, 0f, 0f), from + new Vector3(0f, 0f, step.Z) })
        {
            Vector3 tried = low ? PushOut(candidate) : candidate;
            if (low ? CanStandAt(tried) : _map.Contains(Grid.WorldToCell(tried)))
            {
                to = tried;
                break;
            }
        }

        bool perched = Perched, atTop = AtSummit;
        if (!perched && !_body.Aloft)
        {
            _groundSpot = from;
        }

        (Vec3 now, JumpEvent what) = _body.Step(_climb?.Course, new Vec3(from.X, from.Y, from.Z), new Vec2(to.X, to.Z), delta, p => Grid.GroundHeight(new Vector3(p.X, 0f, p.Y)));
        var at = new Vector3(now.X, now.Y, now.Z);
        switch (what)
        {
            case JumpEvent.Leapt:
                _heroView.LeapUp();
                Game.Instance.Audio.Play(Sfx.Rustle, -6f);
                break;
            case JumpEvent.Landed:
                _heroView.Touch(HeroMoving);
                Game.Instance.Audio.Play(_body.On < 0 ? Sfx.StepGrass : _climb!.View.Name == "landmark_tree" || _climb.View.Name == "landmark_tower" ? Sfx.StepWood : Sfx.StepStone, 2f);
                if (_body.On < 0 && !CanStandAt(at))
                {
                    // Tombé dans l'eau : on le retrouve là où il a quitté le sol.
                    Catch(_groundSpot, -1);
                }

                break;
            case JumpEvent.Lost:
                Ledge rest = _climb!.Course.Ledges[_body.Rest];
                Catch(new Vector3(rest.Top.X, rest.Top.Y, rest.Top.Z), _body.Rest);
                break;
        }

        if (!perched && Perched)
        {
            // On quitte le sol : l'endroit où l'on allait n'a plus de sens.
            StopWalking(halt: false);
            HideGroundMark();
        }

        if (!atTop && AtSummit)
        {
            ReachSummit(_climb!);
        }

        return at;
    }

    /// <summary>Une chute trop longue : un battement de rideau, et l'on reprend un peu plus bas. Rien de cassé, rien de perdu.</summary>
    private void Catch(Vector3 at, int ledge)
    {
        StopWalking();
        if (_changingRoom)
        {
            // Le rideau bouge déjà (on vient d'être repris) : on le repose sans attendre, sinon personne ne le ferait.
            SetHeroAt(at, ledge, ledge);
            _reset = true;
            return;
        }

        _caught = true;
        _ = ThroughTheDoor(() =>
        {
            if (_caught && _combat is null)
            {
                SetHeroAt(at, ledge, ledge);
            }

            _caught = false;
        });
    }

    private void SetHeroAt(Vector3 at, int ledge, int rest)
    {
        StopWalking();
        _heroView.Airborne = false;
        _heroView.SnapTo(at);
        // « SnapTo » repose au sol : sur une prise, c'est elle qu'on veut.
        _heroView.GlobalPosition = ledge < 0 ? Grid.OnGround(at) : at;
        _heroView.PlayIdle();
        _body.Place(ledge, _heroView.GlobalPosition.Y, rest);
        _climb = ClimbAt(at);
        _heroCell = Grid.WorldToCell(at);
        CameraRig.SnapTo(_heroView.GlobalPosition);
    }

    /// <summary>Le combat commence pendant un saut : il reprend pied, l'arène s'occupe du reste.</summary>
    private void EndJump()
    {
        if (_body.Aloft || _body.Climbing || _caught)
        {
            _body.Place(-1, _heroView.GlobalPosition.Y, -1);
            _heroView.Airborne = false;
            _caught = false;
        }
    }

    private void ReachSummit(Climb climb)
    {
        CameraRig.ZoomTo(14f);
        RefreshFog(force: true);
        if (_climbed.Add(climb.Cell))
        {
            Game.Instance.Audio.Play(Sfx.LevelUp, -8f);
            Log.Info(LogCategory, $"Sommet atteint : {climb.View.Name} {climb.Cell}.");
            SaveNow();
        }
    }

    /// <summary>La touche du saut, une seule fois, au pied du premier parcours.</summary>
    private void HintToJump(Vector3 hero)
    {
        if (_toldToJump || _climbed.Count > 0 || _climb is not { } climb || Flat2(hero - AsGodot(climb.Course.Ledges[0].Top)).Length() > 5f)
        {
            return;
        }

        _toldToJump = true;
        _toasts.Show(null, $"{InputActions.KeyOf(InputActions.Jump)} : {GameTranslation.Say("SAUTER")}", Inks.Faded);
    }

    private static Vector3 AsGodot(Vec3 at) => new(at.X, at.Y, at.Z);

    private Offer? PerchOffer(Vector3 hero)
    {
        if (Perched)
        {
            if (AtSummit && _climb is { } top && Flat2(top.Chest.GlobalPosition - hero).Length() < ChestReach && (!_summitHeaps.TryGetValue(top.Cell, out LootHeap? left) || !left.IsEmpty()))
            {
                return new Offer("ouvrir le coffre", () => OpenSummitChest(top), ContourKind.Use, top.Chest) { Word = "Ouvrir" };
            }

            return _body.Aloft || (HeroMoving && !AtSummit) ? null : new Offer("descendre", () => _ = ThroughTheDoor(ClimbDown), ContourKind.Use) { Word = "Descendre" };
        }

        if (_riding || _body.Aloft || _climbs.FirstOrDefault(c => _climbed.Contains(c.Cell) && NearFoot(c.View, hero)) is not { } climb || _monsters.Any(m => m.Awareness.Alerted && m.View.Visible))
        {
            return null;
        }

        return new Offer("monter", () => _ = ThroughTheDoor(() => ClimbUp(climb)), ContourKind.Use, _heroView) { Word = "Monter" };
    }

    /// <summary>Contre un de ses pieds : une arche en a deux, un cercle de pierres en a huit.</summary>
    private bool NearFoot(Node3D view, Vector3 hero) => _landmarkFeet[view].Any(f => f.Center.DistanceTo(Flat2(hero)) < f.Radius + 2f);

    /// <summary>Le raccourci : droit au sommet, par un chemin qu'on connaît.</summary>
    private void ClimbUp(Climb climb)
    {
        _groundSpot = _heroView.GlobalPosition;
        int top = climb.Course.Ledges.Count - 1;
        SetHeroAt(AsGodot(climb.Course.Summit.Top), top, top);
        ReachSummit(climb);
    }

    private void ClimbDown()
    {
        SetHeroAt(_groundSpot, -1, -1);
        CameraRig.ZoomTo(ExplorationZoom);
        RefreshFog(force: true);
    }

    /// <summary>Le coffre ne s'ouvre qu'une fois ; ce qu'on y laisse y reste. Jamais de carte dedans.</summary>
    private void OpenSummitChest(Climb climb) => OpenHeap(SummitHeap(climb));

    private LootHeap SummitHeap(Climb climb)
    {
        if (!_summitHeaps.TryGetValue(climb.Cell, out LootHeap? heap))
        {
            Vector3 at = climb.Chest.GlobalPosition;
            heap = new LootHeap { Title = "Coffre du sommet", Ruin = CellKey(climb.Cell), At = PlaySeconds, X = at.X, Y = at.Y, Z = at.Z, Copper = climb.Data.RewardCopper };
            for (int i = 0; i < climb.Data.RewardItems.Count; i++)
            {
                heap.Add(climb.Data.RewardItems[i].Id, climb.Data.RewardCounts[i]);
            }

            _summitHeaps[climb.Cell] = heap;
        }

        return heap;
    }

    /// <summary>Développement : voir une prise, ou le saut vers la suivante.</summary>
    private void ShowClimb(Climb climb, int ledge, bool hop)
    {
        SetHeroAt(AsGodot(climb.Course.Ledges[ledge].Top), ledge, -1);
        Vector3 next = AsGodot(climb.Course.Ledges[Mathf.Min(ledge + 1, climb.Course.Ledges.Count - 1)].Top), way = (next - _heroView.GlobalPosition) with { Y = 0f };
        _heroView.FaceTowards(_heroView.GlobalPosition + way);
        Vector3 outward = (_heroView.GlobalPosition - climb.View.GlobalPosition) with { Y = 0f };
        CameraRig.RestoreYaw(Mathf.Atan2(outward.X, outward.Z));
        CameraRig.ZoomTo(hop ? 6f : 9f);
        if (hop)
        {
            _ = FreezeHop(way);
        }
    }

    private async System.Threading.Tasks.Task FreezeHop(Vector3 way)
    {
        await Frames(30);
        _body.AskLeap();
        for (int i = 0; i < 10; i++)
        {
            _heroVelocity = way.Normalized() * 2.4f;
            MoveAloft(1f / 60f);
            await Frames(1);
        }

        // Figé là pour la photo.
        _caught = true;
    }

    // ───────────────────────────── Vérification ─────────────────────────────

    /// <summary>
    /// Joue les cinq parcours avec les vrais pas du jeu, là où les repères sont posés (relief compris), puis la vue, le coffre,
    /// la chute et le raccourci.
    /// </summary>
    private void ProbeClimbs()
    {
        Probe(_climbs.Count == LandmarkKinds.Length && _climbs.Select(c => c.View.Name).Distinct().Count() == _climbs.Count, "deux grands repères se ressemblent");
        bool knew = _toldToJump;
        _toldToJump = true;
        foreach (Climb climb in _climbs)
        {
            StandOn(climb.Cell);
            Ledge first = climb.Course.Ledges[0];
            Vector2 outward = (Flat2(AsGodot(first.Top)) - Flat2(climb.View.GlobalPosition)).Normalized();
            // D'où l'on peut partir : tout autour de la première prise.
            Vector3? foot = Enumerable.Range(0, 16).Select(i => outward.Rotated((i + 1) / 2 * (i % 2 == 0 ? 1 : -1) * 0.35f) * (first.Radius + 1.1f))
                .Select(o => new Vector3(first.Top.X + o.X, 0f, first.Top.Z + o.Y)).Where(p => CanStandAt(p) && Flat2(PushOut(p) - p).Length() < 0.05f).Select(p => (Vector3?)Grid.OnGround(p)).FirstOrDefault();
            if (foot is not { } start)
            {
                Probe(false, $"{climb.View.Name} : pas de place au pied du parcours");
                continue;
            }

            float high = first.Top.Y - start.Y;
            Probe(high < Climber.LeapHeight, $"{climb.View.Name} : la première prise est à {high:0.00} m");
            SetHeroAt(start, -1, -1);
            int reached = -1, known = _fog.Explored.Count;
            for (int next = 0; next < climb.Course.Ledges.Count && reached == next - 1; next++)
            {
                reached = HopTo(climb, next) ? next : reached;
            }

            Probe(AtSummit && _climbed.Contains(climb.Cell), $"{climb.View.Name} {climb.Cell} : arrêté à la prise {reached + 1} sur {climb.Course.Ledges.Count}");
            if (!AtSummit)
            {
                SetHeroAt(start, -1, -1);
                continue;
            }

            GD.Print($"GRIMPE {climb.View.Name} : {climb.Course.Ledges.Count} prises, {_fog.Explored.Count - known} dalles découvertes, première à {high:0.00} m");
            Probe(_fog.Explored.Count > known + 40, $"{climb.View.Name} : d'en haut, on ne voit rien de plus");
            Probe(SecretCells().Count > 0 || _dungeonSites.All(d => _fog.Explored.Contains(d.Cell)), "d'en haut, un lieu se dévoile sans qu'on y aille");
            Probe(FindOffer()?.Word is "Descendre" or "Ouvrir", $"{climb.View.Name} : en haut, rien à faire");

            // Le coffre : on peut se tenir devant, il s'ouvre, et une seule fois.
            Vector3 middle = AsGodot(climb.Course.Summit.Top);
            SetHeroAt(middle + ((climb.Chest.GlobalPosition - middle) * 0.1f), climb.Course.Ledges.Count - 1, climb.Course.Ledges.Count - 1);
            Probe(FindOffer()?.Word == "Ouvrir", $"{climb.View.Name} : le coffre est hors de portée");
            TakeWhole(SummitHeap(climb));
            Probe(FindOffer()?.Word == "Descendre", $"{climb.View.Name} : le coffre se rouvre");

            ClimbDown();
            Probe(!Perched && _heroView.GlobalPosition.DistanceTo(start) < 1.5f, $"{climb.View.Name} : on reste en haut");
            SetHeroAt(Grid.OnGround(new Vector3(_landmarkFeet[climb.View][0].Center.X + _landmarkFeet[climb.View][0].Radius + 0.8f, 0f, _landmarkFeet[climb.View][0].Center.Y)), -1, -1);
            Probe(PerchOffer(_heroView.GlobalPosition)?.Word == "Monter", $"{climb.View.Name} : pas de raccourci pour remonter");
        }

        // Tomber du sommet de la tour : on reprend à la dernière prise de repos, sans rien perdre.
        Climb tower = _climbs.First(c => c.View.Name == "landmark_tower");
        StandOn(tower.Cell);
        int top = tower.Course.Ledges.Count - 1, rest = Enumerable.Range(0, top).Last(i => tower.Course.Ledges[i].IsRest);
        SetHeroAt(AsGodot(tower.Course.Summit.Top), top, rest);
        Vector3 away = (_heroView.GlobalPosition - tower.View.GlobalPosition) with { Y = 0f };
        for (int i = 0; i < 400 && !_caught && (Perched || _body.Aloft); i++)
        {
            _heroVelocity = away.Normalized() * 6f;
            MoveAloft(1f / 60f);
        }

        Probe(_caught, "une longue chute ne se rattrape pas");
        EndJump();
        Probe(!_caught && !Perched && !_heroView.Airborne, "un combat en pleine chute laisse le héros en l'air");

        // Reprendre, puis retomber pendant que le rideau se lève encore.
        _changingRoom = true;
        Catch(AsGodot(tower.Course.Ledges[rest].Top), rest);
        Probe(_body.On == rest && !_caught && _reset, "deux chutes de suite : personne ne reprend le héros");
        (_changingRoom, _reset) = (false, false);
        SetHeroAt(Grid.CellToWorld(_heroCell), -1, -1);
        _toldToJump = knew;
    }

    /// <summary>Vérification : va à cette prise comme le ferait un joueur.</summary>
    private bool HopTo(Climb climb, int next)
    {
        Ledge goal = climb.Course.Ledges[next];
        Vector3 to = AsGodot(goal.Top);
        bool leapt = false;
        for (int i = 0; i < 240 && !_caught; i++)
        {
            Vector3 at = _heroView.GlobalPosition, way = (to - at) with { Y = 0f };
            float gap = way.Length() - goal.Radius;
            Ledge? on = _body.On >= 0 ? climb.Course.Ledges[_body.On] : null;
            bool edge = on is { } under ? Flat2(AsGodot(under.Top) - at).Length() > under.Radius * 0.6f || gap < 0.5f : gap < 0.9f;
            if (!leapt && !_body.Aloft && edge && (to.Y > at.Y + Climber.StepUp || (on is { } from && Flat2(to - AsGodot(from.Top)).Length() > goal.Radius + from.Radius + 0.2f)))
            {
                _body.AskLeap();
                leapt = true;
            }

            _heroVelocity = way.Length() < 0.05f ? Vector3.Zero : way.Normalized() * Mathf.Min(WalkSpeed, way.Length() * 60f);
            MoveAloft(1f / 60f);
            leapt &= _body.Aloft;
            if (_body.On == next)
            {
                return true;
            }
        }

        return false;
    }
}
