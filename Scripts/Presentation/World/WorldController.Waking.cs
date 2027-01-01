using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le réveil après une défaite, montré (demande de l'auteur du 31/12/2026) : à la guilde, deux aventuriers ramènent le
/// héros à l'infirmerie ; à l'auberge, il se réveille dans un lit ; au hameau, des passants l'ont déposé et se servent ;
/// un soigneur qui passait le relève sur place. N'importe quelle touche passe la scène.
/// Le jeu est déjà sauvegardé quand elle commence : elle ne décide de rien, elle ne fait que montrer.
/// </summary>
public partial class WorldController
{
    private const string InfirmaryPlace = "infirmary";
    private const string InnRoomPlace = "inn_room";

    /// <summary>La toile d'un lit de camp, plus haute que le matelas caché sous une couette.</summary>
    private const float CotHeight = 0.52f;

    /// <summary>Un pas de blessé (m/s).</summary>
    private const float HelpedPace = 1.05f;

    /// <summary>Écart entre le héros et chacun de ceux qui le portent : son bras tombe sur leur épaule.</summary>
    private const float SupportGap = 0.41f;

    /// <summary>La scène du réveil se joue : le héros n'obéit pas encore.</summary>
    private bool _waking;

    /// <summary>Le joueur a appuyé sur une touche : on va droit à la fin.</summary>
    private bool _skipWake;

    /// <summary>Contrôles automatiques : le héros est debout tout de suite, sauf quand c'est la scène qu'on vérifie.</summary>
    private bool _instantWake = OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--probe", System.StringComparison.Ordinal));

    /// <summary>Le soigneur qui a proposé de l'aider, et son groupe.</summary>
    private (WorldParty Party, PartyMember Healer)? _rescuer;

    private HouseView? Infirmary => _here?.Infirmary;

    private HouseView? InnRoom => _here?.InnRoom;

    /// <summary>Les pièces au fond d'une salle : on y entre par elle, et l'on en ressort chez elle.</summary>
    private IEnumerable<HouseView> BackRooms => new[] { Knackery, Infirmary, InnRoom }.OfType<HouseView>();

    private HouseView? BackRoom(string place) => BackRooms.FirstOrDefault(r => r.Place == place);

    /// <summary>La salle dont celle-ci est l'arrière-pièce.</summary>
    private TavernView? ParentOf(RoomView? room) => room is not HouseView back || !BackRooms.Contains(back) ? null : back.Place == InnRoomPlace ? Tavern ?? Hall : Hall;

    private void PlaceBackRooms()
    {
        int rank = 2 + _here!.Houses.Count;
        HouseView? Put(PackedScene? scene, string name)
        {
            if (scene?.Instantiate() is not HouseView room)
            {
                return null;
            }

            PlaceRoom(room, name, RoomSpacing * rank++);
            return room;
        }

        _here.Knackery = Put(Village!.Knackery, "Knackery");
        _here.Infirmary = Put(Village.Infirmary, "Infirmary");
        _here.InnRoom = Put(Village.InnRoom, "InnRoom");
    }

    /// <summary>D'une salle à son arrière-pièce : une porte intérieure, on ne repasse pas par la rue.</summary>
    private void EnterBackRoom(string place)
    {
        if (BackRoom(place) is not { } back || _room != ParentOf(back))
        {
            return;
        }

        LeaveRoom();
        EnterRoom(back);
        if (place == KnackeryPlace)
        {
            LayOnSlab();
        }
    }

    private void LeaveBackRoom()
    {
        if (ParentOf(_room) is not { } parent || _room is not HouseView back)
        {
            return;
        }

        ClearSlab();
        LeaveRoom();
        EnterRoom(parent);
        _heroView.SnapTo(parent.PlacePosition(back.Place));
        _heroView.FaceNow(parent.GlobalPosition);
        CameraRig.SnapTo(_heroView.GlobalPosition);
    }

    /// <summary>Une touche pendant la scène la passe, et ne fait rien d'autre.</summary>
    public override void _Input(InputEvent inputEvent)
    {
        if (_waking && !_deathScreen.Visible && inputEvent is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })
        {
            _skipWake = true;
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Joue la scène du réveil, puis rend la main.</summary>
    private async Task PlayWaking(ReturnPlace place)
    {
        (WorldParty Party, PartyMember Healer)? rescuer = _rescuer;
        _rescuer = null;
        if (_instantWake)
        {
            _heroView.PlayIdle();
            return;
        }

        _waking = _changingRoom = true;
        _skipWake = false;
        _engageAllowedAt = double.MaxValue;
        Hud.Visible = false;
        try
        {
            await (place switch
            {
                ReturnPlace.Guild when Infirmary is { } room && _room == room => WakeInInfirmary(room),
                ReturnPlace.Ranger when Infirmary is { } room && _room == room => WakeInInfirmary(room, alone: true),
                ReturnPlace.Inn when InnRoom is { } room && _room == room => WakeInBed(room, "bed_1", BedHeight, 2.4),
                ReturnPlace.Hamlet when Hamlet is not null => WakeByTheMarket(),
                ReturnPlace.Healer => WakeOnTheSpot(rescuer),
                _ => _heroView.Rise(),
            });
        }
        finally
        {
            if (IsInstanceValid(this) && IsInsideTree())
            {
                CameraRig.EndCloseUp();
                CameraRig.FollowTarget = _heroView;
                _heroView.LieDown(null);
                _heroView.Carried(null);
                _curtain.Color = _curtain.Color with { A = 0f };
                Hud.Visible = true;
                _engageAllowedAt = _time + (EngageCooldown * 2f);
                _waking = _changingRoom = false;
            }
        }
    }

    /// <summary>Attend ce temps, sauf si le joueur passe la scène.</summary>
    private async Task Beat(double seconds)
    {
        for (double left = seconds; left > 0 && !_skipWake; left -= GetProcessDeltaTime())
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    /// <summary>Deux aventuriers l'épaulent jusqu'au lit de camp ; il s'y réveille, et le médecin a un avis.</summary>
    /// <param name="room">L'infirmerie.</param>
    /// <param name="alone">C'est le rôdeur de Hilda : il vient seul, et quand le héros ouvre les yeux, il n'est plus là.</param>
    private async Task WakeInInfirmary(HouseView room, bool alone = false)
    {
        Vector3 bed = room.PlacePosition("bed_1"), door = room.PlacePosition("door");
        Vector3 foot = bed + (Vector3.Back * 0.75f);
        Vector3 way = (foot - door).Normalized();
        Vector3 left = Vector3.Up.Cross(way) * SupportGap;
        // Des gens de la guilde : ceux qu'on croise sur les routes.
        List<UnitView> friends = alone && Catalog.Watcher is { } ranger ? new List<UnitView> { Extra(room, ranger) } : Parties.SelectMany(p => p.Members).Where(m => m.Visual is not null).DistinctBy(m => m.Visual!.Model).OrderBy(_ => GD.Randi()).Take(2)
            .Select(m => Extra(room, m.Visual!)).ToList();
        var trio = new List<(UnitView View, Vector3 Aside, string Clip, float Phase)> { (_heroView, Vector3.Zero, "Supported", 0f) };
        trio.AddRange(friends.Zip(new[] { (left, "Support_Left", 0.12f), (-left, "Support_Right", 0.9f) }, (view, side) => (view, side.Item1, side.Item2, side.Item3)));
        foreach ((UnitView view, Vector3 aside, string clip, float phase) in trio)
        {
            view.SnapTo(door + aside);
            view.FaceNow(view.GlobalPosition + way);
            view.Carried(clip, phase);
        }

        UnitView? doctor = Villagers.FirstOrDefault(v => v.Current?.Place == InfirmaryPlace)?.View;
        if (doctor is not null)
        {
            doctor.SnapTo(room.PlacePosition("bedside"));
            doctor.FaceNow(door);
            doctor.Gaze = _heroView;
        }

        float length = door.DistanceTo(foot);
        for (float walked = 0f; walked < length && !_skipWake; walked += HelpedPace * (float)GetProcessDeltaTime())
        {
            foreach ((UnitView view, Vector3 aside, _, _) in trio)
            {
                view.GlobalPosition = door + (way * walked) + aside;
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        await Curtain(1f, _skipWake ? 0.05 : 0.45);
        if (alone)
        {
            friends.ForEach(f => f.QueueFree());
            friends.Clear();
        }

        for (int i = 0; i < friends.Count; i++)
        {
            friends[i].Carried(null);
            friends[i].SnapTo(foot + new Vector3(i == 0 ? -0.45f : 0.55f, 0f, 0.35f + (0.2f * i)));
            friends[i].FaceNow(bed);
        }

        doctor?.FaceNow(bed + (Vector3.Forward * 0.6f));
        LayHero(room, "bed_1", CotHeight);
        if (!_skipWake)
        {
            await Curtain(0f, 0.6);
            await Beat(0.9);
            friends.FirstOrDefault()?.Say("Plus lourd que ça en a l'air.");
            await Beat(alone ? 0.4 : 2.2);
            doctor?.Say(alone ? "« Il était là. À l’instant. Je n’ai même pas cligné. »" : "« Ça respire. La prochaine fois, on esquive. »");
            await Beat(2.6);
            await Curtain(1f, 0.3);
        }

        GetUp(room);
        _heroView.FaceNow(doctor?.GlobalPosition ?? door);
        foreach (UnitView friend in friends)
        {
            _ = LeaveBy(friend, room.PathBetween(friend.GlobalPosition, door));
        }

        await Curtain(0f, _skipWake ? 0.1 : 0.4);
        if (doctor is not null)
        {
            doctor.Gaze = null;
            _ = doctor.MoveAlong(room.PathBetween(doctor.GlobalPosition, room.SpotOf(false, 0)), VillagerWalkSpeed);
        }
    }

    /// <summary>Un vrai lit : un moment de calme, puis debout.</summary>
    private async Task WakeInBed(HouseView room, string bed, float height, double calm)
    {
        LayHero(room, bed, height);
        await Beat(1.2 + calm);
        if (!_skipWake)
        {
            await Curtain(1f, 0.3);
        }

        GetUp(room);
        await Curtain(0f, _skipWake ? 0.1 : 0.4);
    }

    /// <summary>De près, pour qu'on voie la scène. Un instant plus tard seulement : en arrivant au village, la caméra se règle d'abord.</summary>
    private async Task FrameWaking(Vector3 at)
    {
        // En images, pas en secondes : la première, qui charge les lieux, peut durer à elle seule une demi-seconde.
        for (int i = 0; i < 6; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        CameraRig.CloseUp(at + (Vector3.Up * 0.5f), 6.5f);
    }

    /// <summary>Des passants l'ont ramené. L'un d'eux fait les comptes dans sa bourse, puis file.</summary>
    private async Task WakeByTheMarket()
    {
        Vector3 at = _heroView.GlobalPosition;
        _heroView.FaceNow(Hamlet!.PlacePosition("square", 0));
        _heroView.Sprawl();
        await FrameWaking(at);
        if (Village?.Tavern?.Locals.OrderBy(_ => GD.Randi()).FirstOrDefault() is not { } look)
        {
            await Beat(1.5);
            await _heroView.Rise();
            return;
        }

        UnitView passer = Extra(this, look);
        passer.SnapTo(at + (_heroView.Forward.Cross(Vector3.Up) * 0.75f));
        passer.FaceNow(at);
        await Beat(1.3);
        _ = passer.PlayAction("PickUp");
        await Beat(1.1);
        passer.Say("« Pour le dérangement. »");
        await Beat(1.3);
        _ = LeaveBy(passer, Hamlet.PathBetween(passer.GlobalPosition, Hamlet.PlacePosition("tavern_door", 0)));
        await Beat(1.0);
        await _heroView.Rise();
    }

    /// <summary>Le soigneur a rejoint le héros à terre : il le soigne, lui tend la main, puis retourne vers les siens.</summary>
    private async Task WakeOnTheSpot((WorldParty Party, PartyMember Healer)? rescuer)
    {
        _heroView.Sprawl();
        Vector3 at = _heroView.GlobalPosition;
        await FrameWaking(at);
        if (rescuer is not { } help || !IsInstanceValid(help.Healer.View))
        {
            await Beat(1.6);
            await _heroView.Rise();
            return;
        }

        UnitView healer = help.Healer.View;
        help.Party.Busy = true;
        healer.Halt();
        healer.Visible = true;
        healer.SnapTo(at + (_heroView.Forward.Cross(Vector3.Up) * 0.85f));
        healer.FaceNow(at);
        await Beat(1.2);
        _ = healer.PlayAction("Ranged_Magic_Raise");
        await Beat(1.4);
        healer.Say("« Doucement. Tu reviens de loin. »");
        _ = healer.PlayAction("Interact");
        await Beat(0.5);
        await _heroView.Rise();
        _heroView.FaceTowards(healer.GlobalPosition);
        await Beat(0.8);
        _ = BackToParty(help.Party, help.Healer);
    }

    private async Task BackToParty(WorldParty party, PartyMember healer)
    {
        await healer.View.MoveAlong(new[] { Grid.CellToWorld(party.Cell) + healer.Offset }, PartyWalkSpeed);
        party.Busy = false;
        RefreshWorldLifeVisibility();
    }

    /// <summary>Un figurant de la scène : il n'a pas de nom, et disparaît une fois sorti.</summary>
    private static UnitView Extra(Node parent, UnitVisualResource look)
    {
        UnitView view = UnitView.Create(look, "Passer");
        parent.AddChild(view);
        view.NameShown = false;
        return view;
    }

    private static async Task LeaveBy(UnitView view, IReadOnlyList<Vector3> path)
    {
        await view.MoveAlong(path, VillagerWalkSpeed * 1.3f);
        view.QueueFree();
    }

    private void LayHero(HouseView room, string bed, float height)
    {
        _heroView.Carried(null);
        _heroView.SnapTo(room.PlacePosition(bed));
        _heroView.FaceNow(_heroView.GlobalPosition + room.FacingOf(asleep: true, 0));
        _heroView.LieDown(height);
        CameraRig.SnapTo(_heroView.GlobalPosition);
    }

    private void GetUp(HouseView room)
    {
        _heroView.LieDown(null);
        _heroView.SnapTo(room.PlacePosition("rise"));
        CameraRig.SnapTo(_heroView.GlobalPosition);
    }
}
