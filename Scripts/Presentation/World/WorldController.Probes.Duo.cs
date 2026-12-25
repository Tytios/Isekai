using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.World;

/// <summary>
/// Sonde de la partie à deux : deux jeux lancés ensemble, « --host --probe=duo » et « --join=127.0.0.1 --probe=duo ».
/// Ils se rejoignent, descendent dans un donjon, s'y battent, partagent, et remontent ; chacun vérifie son côté.
/// </summary>
public partial class WorldController
{
    private const int DuoHoard = 25;

    private async Task ProbeDuo()
    {
        _tutorial.Skip();
        if (IsGuest)
        {
            await ProbeDuoGuest();
        }
        else
        {
            Probe(_role == NetRole.Host, "la partie à deux n'est pas ouverte");
            await ProbeDuoHost();
        }
    }

    /// <summary>Attend que ce soit vrai, sans bloquer le jeu.</summary>
    private async Task<bool> Until(Func<bool> ready, string what, int seconds = 20)
    {
        ulong limit = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (!ready() && Time.GetTicksMsec() < limit)
        {
            await Frames(1);
        }

        bool ok = ready();
        Probe(ok, what);
        return ok;
    }

    private async Task ProbeDuoHost()
    {
        WorldParty? Guest() => _parties.FirstOrDefault(p => p.RemotePeer is not null);
        if (!await Until(() => Guest() is not null, "personne ne rejoint la partie", 40))
        {
            return;
        }

        DungeonSite site = _dungeonSites[0];
        StandOn(site.Cell);
        Refreshed();
        _crewOverride = false;
        WorldParty guest = Guest()!;
        EnterDungeon(site);
        if (!await Until(() => _delver is not null, "l'ami ne descend pas"))
        {
            return;
        }

        Probe(IsBelow(guest) && guest.Members[0].View.GlobalPosition.Y < -50f && guest.Members[0].View.Visible, "l'ami ne se voit pas sous terre");
        Probe(JoiningParties().Contains(guest), "l'ami ne se battra pas en bas");
        int before = _guards.Count;
        _guards.ForEach(g => g.Man.Hp = 1);
        // C'est l'ami qui frappe ; l'hôte n'a pas bougé de l'entrée.
        if (!await Until(() => _combat is not null, "le coup de l'ami n'ouvre pas de combat"))
        {
            return;
        }

        Probe(_lastAllies == 1, $"{_lastAllies} allié(s) au lieu de l'ami seul");
        await PlayFight(90);
        await Frames(3);
        Probe(InDen && _guards.Count < before, "le combat à deux n'a rien changé");
        Probe(IsBelow(guest) && guest.Busy && guest.Members[0].View.GlobalPosition.Y < -50f, "l'ami a quitté le souterrain après le combat");
        int copper = _purse.Copper;
        _hoard = DuoHoard;
        OpenDungeonChest(site);
        _choiceMenu.Close();
        Probe(_purse.Copper == copper + LootSplit.Coins(DuoHoard, 2)[0], "le coffre n'est pas partagé");
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        LeaveDen();
        Probe(_delver is null && !guest.Busy && _descentHere is null, "l'ami est resté sous terre");

        // L'ami tombe : il se réveille au village, et l'hôte reste en bas.
        await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
        EnterDungeon(site);
        if (!await Until(() => _delver is not null, "l'ami ne redescend pas"))
        {
            return;
        }

        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        guest.Members[0].Hp = 0;
        ReportToGuest(guest, "Chute d'essai.", false, null, new System.Collections.Generic.Dictionary<string, int>());
        Probe(_delver is null && InDen && guest.Cell == VillageCell && guest.Members[0].Hp > 0, "l'ami tombé n'est pas rentré au village");

        // Il revient, et coupe sa partie en plein combat.
        if (!await Until(() => _delver is not null, "l'ami ne revient pas après sa chute"))
        {
            return;
        }

        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        Refreshed();
        _guards.ForEach(g => g.Man.Hp = 1);
        FightRoom(_guards[0].Man, surprise: true);
        await PlayFight(90);
        await Until(() => Guest() is null, "l'ami parti est encore là");
        Probe(_delver is null && _goneInFight is null, "la place de l'ami parti reste prise");
        LeaveDen();
        Probe(!InDen, "l'hôte ne remonte plus après le départ de l'ami");
    }

    private async Task ProbeDuoGuest()
    {
        if (!await FollowInDuo())
        {
            return;
        }

        Shade guard = _shades.Values.Where(s => s.Guard is not null).OrderBy(s => Flat2(s.View.GlobalPosition - _heroView.GlobalPosition).Length()).First();
        Probe(_den!.Plan.Rooms.Any(r => System.Numerics.Vector2.Distance(r.Center, new(guard.Figure.X, guard.Figure.Y)) <= r.Radius), "un garde est hors des salles : les deux plans diffèrent");
        // Derrière lui, accroupi.
        Crouch(true);
        _heroView.SnapTo(_den.At(_den.Plan.Step(new(guard.Figure.X, guard.Figure.Y), new(-1.3f * Mathf.Sin(guard.Figure.Yaw), -1.3f * Mathf.Cos(guard.Figure.Yaw)))));
        await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        int xp = _progress.Xp, level = _progress.Level, copper = _purse.Copper;
        Offer? strike = DenOffer(_heroView.GlobalPosition);
        Probe(_fightBelow || strike?.Kind == ContourKind.Attack, "on ne propose pas à l'ami de frapper");
        strike?.Open();
        if (!await Until(() => _fightBelow, "le combat ne se voit pas chez l'ami"))
        {
            return;
        }

        await Until(() => !_fightBelow, "le combat ne finit jamais chez l'ami", 120);
        Probe(_progress.Level > level || _progress.Xp > xp, "l'ami n'a pas eu sa part d'expérience");
        await Until(() => _purse.Copper == copper + LootSplit.Coins(DuoHoard, 2)[1], "l'ami n'a pas eu sa part du coffre");
        await Until(() => !InDen && !_changingRoom, "l'ami ne remonte pas avec l'hôte");
        Probe(_shades.Count == 0 && _heroView.GlobalPosition.Y > -50f && Grid.Visible, "l'ami est mal revenu en surface");
        await Until(() => _puppets.Values.Any(p => p.View.Visible), "l'ami ne revoit personne en surface", 10);
        if (!await FollowInDuo())
        {
            return;
        }

        await Until(() => !InDen, "l'ami tombé reste sous terre");
        Probe(_heroCell == VillageCell && _heroHp > 0, "l'ami tombé ne se réveille pas au village");
        if (await FollowInDuo())
        {
            await Until(() => _fightBelow, "l'ami ne voit pas le dernier combat");
        }
    }

    /// <summary>« --show=duo » : les deux héros au bord de la première salle (captures ; un jeu avec --host, l'autre avec --join).</summary>
    private async Task ShowDuo()
    {
        if (IsGuest)
        {
            if (await FollowInDuo())
            {
                Crouch(true);
                _heroView.SnapTo(_den!.At(_den.Plan.Step(_den.Plan.Rooms[0].Center, new(1.2f, 3.6f))));
            }

            return;
        }

        if (await Until(() => _parties.Any(p => p.RemotePeer is not null), "personne ne rejoint la partie", 40))
        {
            StandOn(_dungeonSites[0].Cell);
            EnterDungeon(_dungeonSites[0]);
            Crouch(true);
            _heroView.SnapTo(_den!.At(_den.Plan.Step(_den.Plan.Rooms[0].Center, new(-1.2f, 4f))));
        }
    }

    /// <summary>L'invité va à l'entrée et rejoint l'hôte (sondes, captures).</summary>
    private async Task<bool> FollowInDuo()
    {
        if (!await Until(() => _guestNetId != 0, "l'hôte n'accueille pas l'ami", 40))
        {
            return false;
        }

        StandOn(_dungeonSites[0].Cell);
        if (!await Until(() => !InHamlet && FindOffer()?.Text.StartsWith("rejoindre", StringComparison.Ordinal) == true, "on ne propose pas à l'ami de descendre"))
        {
            return false;
        }

        FindOffer()!.Open();
        return await Until(() => InDen && !_changingRoom && _shades.Values.Any(s => s.Guard is not null), "l'ami ne voit personne sous terre")
            && await Until(() => _shades.ContainsKey(HostHeroNetId), "l'ami ne voit pas l'hôte");
    }
}
