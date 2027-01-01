using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Data;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Contrôles et mises en scène : pistes, bagarres à rejoindre, ennemis qui se rendent, coups appris.</summary>
public partial class WorldController
{
    /// <summary>Trouve un endroit calme, loin du village, et s'y tient.</summary>
    private HexCoord QuietPlace(int skip = 0)
    {
        HexCoord from = _settlements[0].Cell;
        HexCoord spot = HexCoord.Range(from, 16).Where(c => c.DistanceTo(from) > 7 && IsLand(c)).OrderBy(c => c.DistanceTo(from)).ThenBy(c => c.Q).ThenBy(c => c.R).Skip(skip * 5)
            .First(c =>
            {
                StandOn(c);
                return _map.IsWalkable(c) && !InVillage(c) && _monsters.All(m => m.Cell.DistanceTo(c) > 2) && EncounterGround(c) is not null;
            });
        RefreshFog(force: true);
        return spot;
    }

    private Trail? AnyTrail(TrailKind kind)
    {
        for (int i = 0; i < 12; i++)
        {
            HexCoord at = QuietPlace(i);
            for (int k = 0; k < 8; k++)
            {
                if (Trails.Lay(new TrailLog { Count = k + 50 }, Seed, at, null, CanEndTrail, CanBearSign) is { } trail)
                {
                    return trail with { Kind = kind };
                }
            }
        }

        return null;
    }

    private async Task ProbeTrails()
    {
        _tutorial.Skip();
        await LeaveDeath();
        ClearEncounter();
        _encounters = new EncounterState { Slot = Encounters.SlotOf(Today, WorldHour) };
        _choiceMenu.Close();
        _campMenu.Hide();
        QuietPlace();
        await Frames(5);
        Probe(!TrailsAsleep, $"les pistes dorment (menu {MenuOpen}, village {InHamlet}, sous terre {InDen}, combat {_combat is not null})");
        foreach (TrailKind kind in System.Enum.GetValues<TrailKind>().Where(k => k != TrailKind.Brawl))
        {
            if (AnyTrail(kind) is not { } trail)
            {
                Probe(false, $"aucune place pour une piste ({kind})");
                continue;
            }

            // La piste d'avant finissait peut-être aux portes d'un village : le temps d'en ressortir.
            await Frames(3);
            OpenTrail(trail);
            TickTrails(0.5);
            Probe(_trailViews.Count > 0 && _encounter is { OnTrail: true } && _encounterCell == trail.End, $"la piste {kind} ne mène à rien (menu {MenuOpen}, village {InHamlet}, combat {_combat is not null}, scène {_encounterView is not null}, héros {_heroCell})");
            Probe(kind != TrailKind.Smoke || _trailViews.Any(v => v.Visible), "la fumée ne se voit pas de loin");
            Probe(CaptureSave().World.Trails.Open?.End == trail.End, "la piste n'est pas sauvegardée");
            StandOn(trail.End.Neighbors().First(c => _map.IsWalkable(c)));
            RefreshFog(force: true);
            TickEncounters();
            Probe(EncounterOffer(_encounterView!.GlobalPosition) is not null, $"rien à faire au bout de la piste {kind}");
            Probe(Answer(_encounter!.Choices.First(c => c.Gives is null && c.Copper >= 0 && c.Stamina >= 0)) is { Length: > 0 } && _trailLog.Open is null && _trailViews.Count == 0, $"la piste {kind} ne se referme pas");
            _choiceMenu.Close();
            ClearEncounter();
            await Frames(1);
        }

        // La cachette d'un menteur est gardée ; et une piste qu'on abandonne disparaît.
        QuietPlace();
        if (OpenHideout("goblin_raider"))
        {
            HexCoord end = _trailLog.Open!.End;
            List<WorldMonster> Guards() => _monsters.Where(m => m.Herd is null && m.Data.Id == "goblin_raider" && m.Home.DistanceTo(end) == 1).ToList();
            StandOn(end.Neighbors().First(c => _map.IsWalkable(c)));
            TickTrails(0.5);
            Probe(Guards().Count == 2, "personne ne garde la cachette du menteur");
            Guards().ForEach(m =>
            {
                _monsters.Remove(m);
                m.View.QueueFree();
            });
            _trailLog = _trailLog with { Open = _trailLog.Open! with { Q = end.Q + 40 } };
            TickTrails(0.5);
            Probe(_trailLog.Open is null && _encounterView is null, "une piste froide reste ouverte");
        }
    }

    private Brawl? AnyBrawl()
    {
        HexCoord at = QuietPlace();
        StageBrawl(at.Neighbors().First(c => _map.IsWalkable(c)));
        Probe(_monsters.Count(m => m.Herd is null && m.Busy) >= 4, "les deux bandes ne sont pas venues");
        return null;
    }

    private async Task<Brawl?> WaitBrawl()
    {
        AnyBrawl();
        ulong limit = Time.GetTicksMsec() + 8000;
        while (!_brawls.Any(b => b.Joinable) && Time.GetTicksMsec() < limit)
        {
            await Frames(2);
        }

        return _brawls.FirstOrDefault(b => b.Joinable);
    }

    private async Task ProbeMelee()
    {
        foreach (bool help in new[] { true, false })
        {
            _stamina.RestFully();
            _heroHp = MaxHeroHp;
            _engageAllowedAt = 0;
            if (await WaitBrawl() is not { } brawl)
            {
                Probe(false, "la bagarre ne commence pas");
                return;
            }

            _heroView.GlobalPosition = brawl.At + new Vector3(4f, 0f, 0f);
            Probe(BrawlOffer(_heroView.GlobalPosition) is not null, "on ne peut pas se mêler de la bagarre");
            int foes = brawl.SideA.Count, others = brawl.SideB.Count;
            List<WorldMonster> friends = brawl.SideB;
            JoinBrawl(brawl, brawl.SideA, new Melee(brawl.SideB, help));
            Probe(_combat is not null, "se mêler de la bagarre ne lance pas le combat");
            if (_combat is not { } combat)
            {
                return;
            }

            CombatSession session = combat.Session;
            Probe(session.Combatants.Count(c => c.Team == Team.Monsters) == foes && session.Combatants.Count(c => c.Team == (help ? Team.Players : Team.Rivals) && c.DefinitionId == friends[0].Data.Id) == others, "les camps ne sont pas les bons");
            combat.SkipPreparation();
            await PlayFight(40);
            Probe(_combat is null && session.IsOver, "la mêlée ne se termine pas");
            Probe(friends.All(m => !m.Busy) && friends.Where(m => _monsters.Contains(m)).All(m => m.Hp > 0), "les bandes restent coincées");
            await LeaveDeath();
            _monsters.Where(m => m.Herd is null && (friends.Contains(m) || brawl.SideA.Contains(m))).ToList().ForEach(m =>
            {
                _monsters.Remove(m);
                m.View.QueueFree();
            });
            await Frames(3);
        }
    }

    /// <summary>Après une défaite d'essai : le retour gratuit, sans attendre.</summary>
    private async Task LeaveDeath()
    {
        _deathScreen.Close();
        _awaitingReturn = false;
        _choiceMenu.Close();
        _heroHp = MaxHeroHp;
        await Frames(2);
    }

    private async Task ProbePlea()
    {
        foreach (string clan in new[] { "goblins", "bandits" })
        {
            foreach (PleaKind kind in System.Enum.GetValues<PleaKind>())
            {
                Probe(Catalog.Pleas.Count(p => p.Clan == clan && p.Kind == kind) == 2, $"une reddition manque ({clan}, {kind})");
            }
        }

        MonsterResource goblin = Species.First(m => m.Id == "goblin_raider");
        WorldMonster foe = Extra(goblin, _heroCell);
        PleaResource honest = Catalog.Pleas.First(p => p.Clan == "goblins" && p.Kind == PleaKind.Purse && !p.Lie);
        int before = _purse.Copper;
        _spared = (foe, new Plea(PleaKind.Purse, false), honest);
        Probe(SettlePlea().Length > 0 && _purse.Copper > before, "la bourse promise n'arrive pas");
        before = _purse.Copper;
        _spared = (foe, new Plea(PleaKind.Purse, true), honest);
        Probe(SettlePlea().Length > 0 && _purse.Copper == before, "la bourse d'un menteur est pleine");
        _spared = null;
        foe.View.QueueFree();
        await Frames(1);

        // Un vrai combat, un vrai clic : épargné, il s'en va, et la piste de sa cachette s'ouvre. Refusé, il se bat.
        foreach (bool spare in new[] { false, true })
        {
            HexCoord at = QuietPlace();
            await Frames(3);
            _stamina.RestFully();
            _heroHp = MaxHeroHp;
            _probeByHand = true;
            _pleaOverride = new Plea(PleaKind.Stash, false);
            WorldMonster last = Extra(goblin, at.Neighbors().First(c => _map.IsWalkable(c)));
            last.Hp = 3;
            _monsters.Add(last);
            Probe(TryEngage(heroHasInitiative: false, last, foes: new List<WorldMonster> { last }) && _combat is not null, "le combat du gobelin qui se rend ne commence pas");
            _pleaOverride = null;
            _probeByHand = false;
            if (_combat is not { } combat)
            {
                return;
            }

            combat.SkipPreparation();
            ulong limit = Time.GetTicksMsec() + 12000;
            while (!_choiceMenu.IsOpen && Time.GetTicksMsec() < limit)
            {
                await Frames(2);
            }

            Probe(_choiceMenu.IsOpen, "le dernier gobelin ne se rend pas");
            Button? answer = _choiceMenu.FindChildren("*", nameof(Button), true, false).OfType<Button>().FirstOrDefault(b => b.Text == (spare ? "LAISSER PARTIR" : "CONTINUER"));
            combat.Autoplay = true;
            answer?.EmitSignal(BaseButton.SignalName.Pressed);
            CombatSession session = combat.Session;
            await PlayFight(30);
            Combatant beaten = session.Combatants.First(c => c.Team == Team.Monsters);
            Probe(session.Outcome == CombatOutcome.Victory && beaten.HasFled == spare && beaten.IsAlive == spare, $"la réponse à sa reddition ne compte pas ({spare}, {session.Outcome})");
            Probe(!spare || _trailLog.Open is { Kind: TrailKind.Stash }, "sa cachette n'est pas au bout d'une piste");
            await LeaveDeath();
        }

        CloseTrail();
        ClearEncounter();
    }

    private void ProbeLessons()
    {
        List<WeaponResource> unknown = _weaponsById.Values.Where(w => w.Slot == EquipSlot.MainHand && w.Cards.Count(c => !c.IsMagic && !c.IsStance) > 1 && w.Cards.All(c => !Masters(c.Id))).ToList();
        if (unknown.FirstOrDefault() is not { } weapon)
        {
            return;
        }

        List<string> cards = weapon.Cards.Where(c => !c.IsMagic).Select(c => c.Id).ToList();
        GainWeapon(weapon);
        Probe(cards.Where(Masters).Count(id => !IsStance(id)) == 1 && cards.Where(Masters).Any(IsAttack) && cards.Where(IsStance).All(Masters), $"{weapon.Id} ne donne pas un coup et ses postures pour commencer");
    }

    /// <summary>« --show=trail:Smoke », « --show=melee[:help|:all] », « --show=plea » : voir sans attendre que ça arrive.</summary>
    private async Task ShowTrailScene(string scene)
    {
        _tutorial.Skip();
        ClearEncounter();
        _encounters = new EncounterState { Slot = Encounters.SlotOf(Today, WorldHour) };
        if (scene.StartsWith("trail:", System.StringComparison.Ordinal))
        {
            TrailKind kind = System.Enum.Parse<TrailKind>(scene.Split(':')[1]);
            bool atEnd = scene.Contains(":end");
            if (AnyTrail(kind) is not { } trail)
            {
                return;
            }

            OpenTrail(trail);
            TickTrails(0.5);
            HexCoord stand = atEnd || trail.Signs.Count == 0 ? trail.End.Neighbors().First(c => _map.IsWalkable(c)) : trail.SignCells().First();
            if (kind == TrailKind.Smoke && !atEnd)
            {
                // De loin, et à découvert.
                stand = HexCoord.Range(trail.End, 5).Where(c => c.DistanceTo(trail.End) == 4 && _map.Contains(c) && EncounterGround(c) is not null).OrderBy(c => c.Neighbors().Count(n => _world.CellAt(n).Feature == HexFeature.Trees)).FirstOrDefault(_heroCell);
            }

            StandOn(stand);
            RefreshFog(force: true);
            Vector3 goal = Grid.CellToWorld(trail.End);
            Vector3 way = (goal - Grid.CellToWorld(stand)).Normalized();
            _heroView.GlobalPosition = Grid.OnGround(Grid.CellToWorld(stand) - (way * (atEnd ? -2f : 3f)));
            _heroView.FaceTowards(goal);
            CameraRig.RestoreYaw(Mathf.Atan2(-way.X, -way.Z));
            TickEncounters();
            Core.Log.Info(LogCategory, $"Vue de la piste : héros {_heroView.GlobalPosition}, bout {goal}, {string.Join(" ", _trailViews.Select(v => $"{v.Name}{v.GlobalPosition} {v.IsVisibleInTree()}"))}");
            if (atEnd && !scene.Contains(":look") && _encounter is { } waiting)
            {
                OpenEncounter(waiting);
            }

            return;
        }

        if (scene == "plea")
        {
            QuietPlace();
            WorldMonster goblin = Extra(Species.First(m => m.Id == "goblin_raider"), _heroCell.Neighbors().First(c => _map.IsWalkable(c)));
            _monsters.Add(goblin);
            goblin.Hp = 3;
            TryEngage(heroHasInitiative: false, goblin, foes: new List<WorldMonster> { goblin });
            _combat?.SkipPreparation();
            return;
        }

        if (await WaitBrawl() is not { } brawl)
        {
            return;
        }

        _engageAllowedAt = 0;
        Vector3 side = Grid.CellToWorld(_heroCell) - brawl.At;
        _heroView.GlobalPosition = Grid.OnGround(brawl.At + (side.Normalized() * 9f));
        _heroView.FaceTowards(brawl.At);
        CameraRig.RestoreYaw(Mathf.Atan2(side.X, side.Z));
        if (scene == "melee:menu")
        {
            OpenBrawlMenu(brawl);
        }
        else if (scene != "melee")
        {
            JoinBrawl(brawl, brawl.SideA, new Melee(brawl.SideB, scene == "melee:help"));
            _combat?.SkipPreparation();
        }
    }
}
