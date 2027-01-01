using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Sondes de ce qui se vit entre deux combats : ruines, taverne, mémoire, second village.</summary>
public partial class WorldController
{
    /// <summary>Les textes sont complets : chaque fait a ses répliques, chaque rumeur ses tournures.</summary>
    private void ProbeTalk()
    {
        if (Catalog.Talk is not { } talk)
        {
            Probe(false, "les rumeurs et chansons manquent au catalogue");
            return;
        }

        foreach (DeedKind kind in Enum.GetValues<DeedKind>())
        {
            Probe(talk.Deeds.Any(d => d.Kind == kind && d.Lines.Length > 0), $"personne ne sait parler de {kind}");
        }

        foreach ((string name, string[] lines) in new[] { ("ruine", talk.Ruin), ("monstre", talk.Monster), ("groupe", talk.Party), ("nouvelle", talk.News), ("rien", talk.Nothing), ("pluie", talk.RainComing), ("orage", talk.StormComing), ("brouillard", talk.FogComing), ("neige", talk.SnowComing), ("éclaircie", talk.ClearComing), ("vers", talk.Verses), ("chanson", talk.Ballads) })
        {
            Probe(lines.Length > 1, $"rumeurs « {name} » : trop peu de tournures");
        }

        Probe(Catalog.Fists is { Cards.Count: >= 5 } && Catalog.Brawler is not null, "il manque de quoi se battre à mains nues");
        Probe(_settlements.Select(s => s.Data.Id).Distinct().Count() == _settlements.Count && _settlements.All(s => s.Data.Id.Length > 0), "deux villages ont le même identifiant");
        Probe(_settlements.SelectMany(s => s.Data.Quests).GroupBy(q => q.Id).All(g => g.Count() == 1), "deux villages affichent la même quête");
        List<VillagerResource> everyone = _settlements.SelectMany(s => s.Data.Villagers).ToList();
        Probe(everyone.Count(v => v.IsKin) == 2, "le héros n'a pas exactement deux parents");
        foreach (VillagerResource kin in everyone.Where(v => v.IsKin))
        {
            Probe(Looks.AsKin(kin.Visual!, _look).MaterialColors[Looks.SkinMaterial] == Hero.Visual!.MaterialColors[Looks.SkinMaterial], $"{kin.Name} n'a pas la peau du héros");
            Probe(kin.Home.Length > 0 && kin.Schedule.Any(e => Routine.IsHome(e.Place)), $"{kin.Name} ne rentre pas dans la maison familiale");
        }

        Probe(_settlements.SelectMany(s => s.Data.Villagers).GroupBy(v => v.Id).All(g => g.Count() == 1), "un habitant vit dans deux villages");
        foreach (MealResource meal in _settlements.SelectMany(s => s.Data.Tavern?.Meals ?? new()))
        {
            Probe(meal.Price > 0 && meal.Name.Length > 0 && (meal.Fatigue < 1f || meal.ToMeal().Stats != default), $"repas sans effet : {meal.Id}");
        }
    }

    /// <summary>Une ruine : on ne ramasse rien en passant ; les dés décident, puis le butin ou l'alpha.</summary>
    private async Task ProbeRuins()
    {
        await Frames(6);
        LeaveRoom();
        StepOut();
        _deathScreen.Close();
        _awaitingReturn = false;
        Probe(_ruins.Count >= 2 && _ruins.All(r => _settlements.All(s => s.Cell.DistanceTo(r) > s.Data.SafeRadius)), "des ruines dans un village");
        foreach (HexCoord ruin in _ruins)
        {
            Probe(Guardian(ruin) is { } g && g.Level <= _progress.Level + 4, $"ruines {ruin} : pas de gardien à la mesure du héros");
        }

        HexCoord first = _ruins[0];
        StandOn(first);
        int copper = _purse.Copper;
        await Frames(3);
        Probe(StateOf(first) == RuinState.Quiet && _purse.Copper == copper, "marcher sur les ruines suffit encore à les fouiller");
        Probe(FindOffer()?.Text.Contains("ruines", StringComparison.Ordinal) == true, "on ne propose pas de visiter les ruines");
        OpenRuin(first);
        Probe(_diceMenu?.IsOpen == true && MenuOpen, "la fenêtre des dés ne s'ouvre pas");
        if (_diceMenu is not { } dice)
        {
            return;
        }

        dice.Press("RENONCER");
        Probe(!dice.IsOpen && StateOf(first) == RuinState.Quiet, "renoncer coûte quelque chose");

        // Le vrai lancer de cette ruine, tel que le joueur le verrait.
        OpenRuin(first);
        DiceRoll expected = RuinCheck(first).Roll(RuinDice(first));
        dice.Press("LANCER");
        await ToSignal(GetTree().CreateTimer(1.8), SceneTreeTimer.SignalName.Timeout);
        Probe(dice.IsSettled && dice.Faces().All(f => f.Wanted == f.Shown) && dice.Faces().Select(f => f.Shown).SequenceEqual(new[] { expected.First, expected.Second }), "les dés ne montrent pas le résultat");
        dice.Press("CONTINUER");
        await Frames(2);
        if (expected.Success)
        {
            Probe(_lootMenu?.IsOpen == true && _purse.Copper == copper && _heaps.Any(h => h.Ruin == CellKey(first)), "le butin des ruines ne s'offre pas au choix");
            Probe(_lootMenu?.HoldsStill() == true, "la fenêtre du butin change de taille d'un objet à l'autre");
            _lootMenu?.TakeAll();
        }

        Probe(expected.Success ? StateOf(first) == RuinState.Searched && _purse.Copper > copper && _lootMenu?.IsOpen != true : StateOf(first) == RuinState.Awake && _combat is not null, "le lancer n'a pas les conséquences annoncées");
        if (_combat is not null)
        {
            await PlayFight(60);
        }

        // Un échec forcé : l'alpha se réveille, garde les ruines, et le butin est à qui le bat.
        HexCoord second = _ruins.First(r => r != first && StateOf(r) == RuinState.Quiet);
        _deathScreen.Close();
        _awaitingReturn = false;
        _heroHp = MaxHeroHp;
        _stamina.RestFully();
        _engageAllowedAt = 0;
        StandOn(second);
        _wokenRuins.Add(second);
        Probe(CaptureSave().World.WokenRuins.Contains($"{second.Q},{second.R}"), "le gardien réveillé n'est pas sauvegardé");
        WakeGuardian(second, ambush: true);
        List<WorldMonster> guards = _monsters.Where(m => m.IsGuardian).ToList();
        Probe(_combat is not null && guards.Count >= 1 && guards[0].DisplayName.EndsWith("alpha", StringComparison.Ordinal), "l'alpha ne se réveille pas");
        await PlayFight(60);
        await Frames(2);
        Probe(!_monsters.Any(m => m.IsGuardian), "le gardien traîne dans le monde après le combat");
        Probe(StateOf(second) is RuinState.Awake or RuinState.Searched, "les ruines ont oublié leur gardien");
        _lootMenu?.TakeAll();
        _deathScreen.Close();
        _awaitingReturn = false;
        _heroHp = MaxHeroHp;
    }

    /// <summary>Option de développement « --show » : une scène, prête pour une capture.</summary>
    /// <summary>Images par seconde de chaque finesse, au même endroit et dans la même partie (avec « --disable-vsync »).</summary>
    private async Task MeasureQualities()
    {
        await ToSignal(GetTree().CreateTimer(5.0), SceneTreeTimer.SignalName.Timeout);
        Rid window = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(window, true);
        if (OS.GetCmdlineUserArgs().Contains("--show=scaling"))
        {
            foreach ((Upscaling upscaling, Smoothing smoothing) in System.Enum.GetValues<Upscaling>().Select(u => (u, Smoothing.Msaa)).Concat(new[] { (Upscaling.Native, Smoothing.None), (Upscaling.Super, Smoothing.Smaa) }))
            {
                Game.Instance.Settings.TryRender(upscaling, smoothing);
                await Measure($"Définition {upscaling}, {smoothing}");
            }

            return;
        }

        if (OS.GetCmdlineUserArgs().Contains("--show=cost"))
        {
            // Avec les réglages du joueur, puis en retirant une chose à la fois : on voit laquelle pèse, à cet endroit.
            SettingsService settings = Game.Instance.Settings;
            (Upscaling upscaling, Smoothing smoothing, bool light) = (settings.Upscaling, settings.Smoothing, settings.GlobalLight);
            await Measure($"Réglages actuels ({settings.Quality}, {upscaling}, {smoothing}, lumière globale {light})");
            settings.TryGlobalLight(false);
            await Measure("Sans lumière globale");
            settings.TryRender(Upscaling.Native, smoothing);
            await Measure("Sans elle, définition de l'écran");
            settings.TryGlobalLight(light);
            await Measure("Avec elle, définition de l'écran");
            settings.TryRender(upscaling, smoothing);

            // Puis, réglages remis, un effet éteint à la fois.
            Viewport view = GetViewport();
            Godot.Environment air = GetTree().Root.FindChildren("*", nameof(WorldEnvironment), true, false).OfType<WorldEnvironment>().First(e => e.Environment is not null).Environment;
            List<Light3D> lamps = GetTree().Root.FindChildren("*", nameof(Light3D), true, false).OfType<Light3D>().Where(l => l is not DirectionalLight3D && l.IsVisibleInTree()).ToList();
            await Measure($"Témoin ({lamps.Count} lampes, {lamps.Count(l => l.ShadowEnabled)} à ombre)");
            foreach ((string what, Action<bool> put) in new (string, Action<bool>)[]
            {
                ("anticrénelage 2x", off => view.Msaa3D = off ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X),
                ("anticrénelage éteint", off => view.Msaa3D = off ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa4X),
                ("sans creux d'ombre (SSAO)", off => air.SsaoEnabled = !off),
                ("sans rebonds proches (SSIL)", off => air.SsilEnabled = !off),
                ("sans brume en volume", off => air.VolumetricFogEnabled = !off),
                ("sans halo", off => air.GlowEnabled = !off),
                ("ombres 4096", off => RenderingServer.DirectionalShadowAtlasSetSize(off ? 4096 : 8192, false)),
                ("grain d'ombre bas", off => RenderingServer.DirectionalSoftShadowFilterSetQuality(off ? RenderingServer.ShadowQuality.SoftLow : RenderingServer.ShadowQuality.SoftMedium)),
                ("soleil sans ombre", off => GetTree().Root.FindChildren("*", nameof(DirectionalLight3D), true, false).OfType<DirectionalLight3D>().ToList().ForEach(l => l.ShadowEnabled = !off)),
                ("lampes éteintes", off => lamps.ForEach(l => l.Visible = !off)),
            })
            {
                put(true);
                await Measure(what);
                put(false);
            }

            return;
        }

        foreach ((GraphicsQuality quality, bool global) in System.Enum.GetValues<GraphicsQuality>().Select(q => (q, false)).Append((GraphicsQuality.Fine, true)))
        {
            Game.Instance.Settings.TryQuality(quality);
            Game.Instance.Settings.TryGlobalLight(global);
            await Measure($"Finesse {quality}{(global ? " et lumière globale" : string.Empty)}");
        }

        async Task Measure(string what)
        {
            await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);
            int frames = Engine.GetFramesDrawn();
            ulong start = Time.GetTicksUsec();
            double process = 0, draw = 0, card = 0;
            int seen = 0;
            ulong last = start;
            var times = new List<double>();
            while (Time.GetTicksUsec() - start < 1_500_000)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                process += Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000;
                draw += RenderingServer.ViewportGetMeasuredRenderTimeCpu(window) + RenderingServer.GetFrameSetupTimeCpu();
                card += RenderingServer.ViewportGetMeasuredRenderTimeGpu(window);
                times.Add((Time.GetTicksUsec() - last) / 1000.0);
                last = Time.GetTicksUsec();
                seen++;
            }

            times.Sort();
            double seconds = (Time.GetTicksUsec() - start) / 1_000_000.0;
            Log.Info(LogCategory, $"{what} : {(Engine.GetFramesDrawn() - frames) / seconds:0} images par seconde (jeu {process / seen:0.0} ms, préparation {draw / seen:0.0} ms, carte graphique {card / seen:0.0} ms, {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} tracés, {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)} nœuds, pires images {times[(int)(times.Count * 0.99)]:0.0} et {times[^1]:0.0} ms).");
        }
    }

    private async void ShowScene(string scene)
    {
        await Frames(20);
        if (scene.Split(':') is ["hatch" or "floor", ..] outing)
        {
            await ShowOuting(outing);
            return;
        }

        if (scene is "finds" or "found")
        {
            // Avec « --near=… --fight » : ce qui traîne sur le terrain, puis la première chose ramassée.
            while (_combat is null)
            {
                await Frames(5);
            }

            _combat.SkipPreparation();
            while (scene == "found" && _combat is { } fight && !(fight.IsComposing && fight.WalkToFind() is not null))
            {
                await Frames(5);
            }

            return;
        }

        if (scene is "exit" or "flee")
        {
            // Avec « --near=… --fight » : le héros sur une sortie, puis sa fuite dans la file.
            while (_combat is null)
            {
                await Frames(5);
            }

            _combat.SkipPreparation();
            while (_combat is { } waiting && !(waiting.IsComposing && waiting.WalkToExit()))
            {
                await Frames(5);
            }

            await ToSignal(GetTree().CreateTimer(2.5), SceneTreeTimer.SignalName.Timeout);
            if (scene == "flee")
            {
                _combat?.PressFlee();
            }

            return;
        }

        if (scene.StartsWith("tour:", StringComparison.Ordinal))
        {
            await MeasureTour(scene["tour:".Length..]);
            GetTree().Quit();
            return;
        }

        if (scene.StartsWith("trail:", StringComparison.Ordinal) || scene.StartsWith("melee", StringComparison.Ordinal) || scene == "plea")
        {
            await ShowTrailScene(scene);
            return;
        }

        if (scene.StartsWith("waking:", StringComparison.Ordinal))
        {
            // « --show=waking:Guild » (ou Inn, Hamlet, Healer ; « :3.5 » la fige) : la scène du réveil, comme après une défaite.
            _purse.Earn(5000);
            await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
            string[] wake = scene.Split(':');
            if (wake[1] == "Healer" && _parties.SelectMany(p => p.Members.Select(m => (Party: p, Member: m))).Where(x => x.Member.Data.IsHealer).Select(x => ((WorldParty, PartyMember)?)x).FirstOrDefault() is { } helper)
            {
                _rescuer = helper;
            }

            WakeUp(DeathReturn.Options(100000, _progress.Level, InnPrice, healerHelps: true).Append(DeathReturn.Watched).First(t => t.Place.ToString() == wake[1]), VillageCell);
            if (wake.Length > 2)
            {
                // « :3.5 » : la scène se fige après ce temps.
                await ToSignal(GetTree().CreateTimer(double.Parse(wake[2], System.Globalization.CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
                Engine.TimeScale = 0.02;
            }

            return;
        }

        _purse.Earn(60);
        if (scene == "fugitive")
        {
            // Un bandit a gagné : il revient avec l'arme de rechange dans le dos.
            _loadout.Acquire("notched_axe");
            RobHero(new List<WorldMonster> { Extra(Species.First(m => m.Id == "marauder"), _heroCell) });
            WorldMonster back = BringBack(_fugitives.All[0], HexCoord.Ring(_heroCell, 1).First(_map.IsWalkable))!;
            back.WaryUntil = back.NextThinkAt = _time + 600;
            back.View.GlobalPosition = _heroView.GlobalPosition + new Vector3(2.2f, 0f, 1.2f);
            back.View.Rotation = new Vector3(0f, Mathf.DegToRad(20f), 0f);
            return;
        }

        if (scene.StartsWith("works", StringComparison.Ordinal) || scene.StartsWith("ruins", StringComparison.Ordinal) || scene.StartsWith("feast", StringComparison.Ordinal) || scene.StartsWith("coach", StringComparison.Ordinal))
        {
            await ShowVillageLife(scene);
            return;
        }

        if (scene.StartsWith("shrine:", StringComparison.Ordinal))
        {
            await ShowShrine(scene.Split(':'));
            return;
        }

        if (scene.StartsWith("sign:", System.StringComparison.Ordinal))
        {
            await ShowSign(scene.Split(':'));
            return;
        }

        if (scene.StartsWith("climb:", System.StringComparison.Ordinal))
        {
            // « --show=climb:1:8 » : sur la huitième prise du repère 1 ; « --show=climb:1:8:hop » : en plein saut vers la suivante.
            string[] parts = scene.Split(':');
            await ShowLandmark(new[] { "landmark", parts[1], "2" });
            ShowClimb(_climbs[parts[1].ToInt()], parts[2].ToInt(), parts.Length > 3);
            return;
        }

        if (scene.StartsWith("perch:", System.StringComparison.Ordinal))
        {
            await ShowLandmark(new[] { "landmark", scene["perch:".Length..], "2" });
ClimbUp(_climbs[scene["perch:".Length..].ToInt()]);
            CameraRig.Gaze(6f);
            return;
        }

        if (scene.StartsWith("landmark:", StringComparison.Ordinal))
        {
            await ShowLandmark(scene.Split(':'));
            return;
        }

        if (scene.StartsWith("blows", StringComparison.Ordinal))
        {
            await ShowBlows(scene.EndsWith(":eyes", StringComparison.Ordinal));
            return;
        }

        if (scene.StartsWith("strides", StringComparison.Ordinal))
        {
            await ShowStrides(scene.Contains(':') ? Species.First(m => m.Id == scene.Split(':')[1]).Visual! : _heroView.Visual);
            return;
        }

        if (scene == "stage")
        {
            // Une arme de fortune prête à être améliorée.
            _loadout.Acquire("crude_bow");
            WeaponResource rough = _weaponsById["crude_bow"];
            Enumerable.Range(0, rough.StageUses).ToList().ForEach(_ => _upkeep.Handle(rough.Id));
            rough.StageNeeds.ToList().ForEach(n => _inventory.Add(n.Key, n.Value));
            return;
        }

        if (scene is "duo" or "duofight")
        {
            await ShowDuo();
            return;
        }

        if (scene is "heap" or "heap:shut")
        {
            // Un tas de butin aux pieds du héros, fenêtre ouverte (ou refermée, pour voir le sac posé).
            LootHeap fresh = FreshHeap();
            fresh.Items["wolf_pelt"] = 2;
            fresh.Items["letchi"] = 3;
            fresh.Weapons.Add("notched_axe");
            fresh.Copper = 34;
            LootHeap heap = SetDownHeap(_heroView.GlobalPosition)!;
            RefreshHeaps();
            if (scene == "heap")
            {
                OpenHeap(heap);
            }

            return;
        }

        if (scene == "stash")
        {
            // Avec « --house=family --give-loot ».
            OpenChest();
            _chestMenu!.StoreMaterials();
            return;
        }

        if (scene is "practice" or "waves" or "swap")
        {
            // Le terrain d'essai de Hilda : la fenêtre, une série de vagues, ou la leçon des deux armes.
            Species.Take(12).ToList().ForEach(s => _bestiary.Meet(s.Id));
            (scene switch { "practice" => () => OpenPractice(), "waves" => BeginSeries, _ => (System.Action)BeginSwapLesson })();
            return;
        }

        if (scene == "bivouac")
        {
            // De quoi souper, une arme fatiguée et un héros mal en point ; « --far=… » pour un coin moins tranquille.
            new[] { "travel_ration", "hearty_stew" }.ToList().ForEach(i => _inventory.Add(i, 2));
            _upkeep.Use(_loadout.MainHand!.Id, SolidityOf(_loadout.MainHand.Id), SolidityOf(_loadout.MainHand.Id) * 7 / 10);
            _heroHp = MaxHeroHp / 3;
            MoveCamp(CampSpotNearHero() ?? _camp);
            OpenCamp();
            return;
        }

        if (scene is "clause" or "clauses")
        {
            // Trois chasses avec leur clause, dont une tenue : au carnet, ou suivies à l'écran.
            QuestDefinition[] hunts = _guild.Quests.Where(q => q.Kind == QuestKind.Hunt && q.MinRank == AdventurerRank.F).Take(3).ToArray();
            for (int i = 0; i < hunts.Length; i++)
            {
                _guild.Accept(hunts[i].Id, _inventory, PlaySeconds);
                _clauses.Take(hunts[i].Id, ClauseRules[i * 3]);
            }

            _clauses.Judge(hunts[0].Id, ClauseRules[0], new FightFacts());
            RefreshTracking();
            if (scene == "clause")
            {
                OpenJournal();
            }

            return;
        }

        if (scene == "trophies")
        {
            Species.Select(s => s.SkillCard).OfType<Data.CardResource>().Where(c => c.Id.StartsWith("trophy_", StringComparison.Ordinal)).DistinctBy(c => c.Id).ToList().ForEach(c => _progress.TryAddToCollection(c.Id));
            OpenDeck();
            return;
        }

        if (scene == "covered")
        {
            WorldMonster big = Extra(Species.First(m => m.Id == "hobgoblin"), _heroCell.Neighbor(HexDirection.East));
            _campBreached = true;
            TryEngage(true, big, foes: new List<WorldMonster> { big, Extra(Species.First(m => m.Id == "goblin_raider"), big.Cell), Extra(Species.First(m => m.Id == "goblin_shaman"), big.Cell) });
            _campBreached = false;
            await Frames(5);
            _combat?.SkipPreparation();
            _combat?.ShowReady();
            return;
        }

        if (scene == "versions")
        {
            // Une carte mûre et ses deux voies, au feu de camp ; et une autre déjà choisie.
            _progress.Apply(new Simulation.Progression.CombatRewards(0, new Dictionary<string, Simulation.Progression.CardReward> { ["sword_straight_strike"] = new(9999, 1, 0), ["sword_backhand"] = new(9999, 1, 0), ["sword_lunge"] = new(9999, 1, 0) }));
            _progress.TryEvolve("sword_backhand", "sword_backhand_a", 3);
            _progress.TryEvolve("sword_lunge", "sword_lunge_b", 3);
            OpenCamp();
            _campMenu.ShowEvolutions(_cardsById["sword_straight_strike"]);
            return;
        }

        if (scene == "yard")
        {
            // Le premier chantier à financer d'ici.
            OpenWork(Village!.Works.First(), $"« {Village!.Works.First().Pitch} »");
            return;
        }

        if (scene == "repair")
        {
            // Avec « --worn=0.8 » : le fondeur regarde ce qu'on lui apporte.
            _purse.Earn(150);
            VillagerResource smith = VillagerData("garrun")!;
            _choiceMenu.Open($"{smith.Name} · {smith.Role}", smith.MendsLine, () => RepairLines(smith.Mends).ToList(), "banner_craft", aside: true);
            return;
        }

        if (scene == "trophies")
        {
            // Avec « --house=family ».
            LeaveRoom();
            foreach (string id in new[] { "elder_dragon", "ice_bear", "shadow_hound", "blade_claw_stalker", "iron_fang_wolf", "naga" })
            {
                HangTrophy(Species.First(s => s.Id == id), id, 10);
            }

            _dungeonSites.ForEach(KeepMemento);
            ArriveIn(Houses.First(IsOwnHouse));
            StandIn(Houses.First(IsOwnHouse), "=1.0,0.3,90,3.6");
            return;
        }

        if (scene is "sell" or "split")
        {
            // « Combien ? », chez le marchand ou dans le sac.
            foreach ((string id, int count) in new[] { ("vital_herb", 14), ("wolf_pelt", 6), ("iron_ore", 9), ("travel_ration", 3), ("bandage", 4), ("goblin_spoon", 3), ("chipped_claw", 5), ("holey_sock", 2) })
            {
                _inventory.Add(id, count);
            }

            _purse.Earn(30_250);
            if (scene == "sell")
            {
                _villageMenu.Open(this, MerchantTab, Village!.Villagers.First(v => v.SellsEverythingElse));
                _villageMenu.TryClick("sell:wolf_pelt", sells: true, many: false);
            }
            else
            {
                _bagMenu.Open(this);
                _bagMenu.Pick("vital_herb", split: true);
                _bagMenu.Answer(5);
                _bagMenu.Pick("iron_ore", split: true);
            }

            return;
        }

        if (scene is "master" or "stall")
        {
            // Devant l'étal : le marchand, maître tanneur, ou la bâche s'il dort (« --hour=23 »).
            Villager keeper = Villagers.First(v => v.Data.SellsEverythingElse);
            _heroView.SnapTo(Hamlet!.PlacePosition(keeper.Data.WorkPlaces()[0], keeper.Index) + new Vector3(0.6f, 0f, 1.6f));
            CameraRig.SnapTo(_heroView.GlobalPosition);
            await Frames(30);
            if (scene == "master")
            {
                _inventory.Add("plant_fiber", 6);
                OpenMaster(keeper, Catalog.Trials.First(t => t.Profession == keeper.Data.Teaches[0]));
            }
            else
            {
                VisitStall(new TownInteraction("1", TownInteractionKind.OpenMenu, string.Empty, default));
            }

            return;
        }

        if (scene.StartsWith("out:", StringComparison.Ordinal))
        {
            // Juste après être sorti d'un lieu : ce que voit la caméra.
            RoomView? left = scene == "out:tavern" ? Tavern : scene == "out:home" ? HouseOf(Villagers[0]) : Hall;
            ArriveIn(left);
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
            LeaveRoom();
            return;
        }

        if (scene is "quality" or "scaling" or "cost")
        {
            await MeasureQualities();
            GetTree().Quit();
            return;
        }

        if (scene == "slow")
        {
            await MeasureParts();
            return;
        }

        if (scene.StartsWith("leap", StringComparison.Ordinal))
        {
            await ShowLeap(float.Parse(scene.Split(':').ElementAtOrDefault(1) ?? "9", System.Globalization.CultureInfo.InvariantCulture));
            return;
        }

        if (await ShowLiving(scene))
        {
            return;
        }

        if (scene is "ruin" or "roll" or "awake")
        {
            StandOn(_ruins.First(r => StateOf(r) == RuinState.Quiet));
            RefreshFog(force: true);
            if (scene == "awake")
            {
                _wokenRuins.Add(_heroCell);
                WakeGuardian(_heroCell, ambush: true);
                return;
            }

            OpenRuin(_heroCell);
            if (scene == "roll")
            {
                await ToSignal(GetTree().CreateTimer(12.0), SceneTreeTimer.SignalName.Timeout);
                _diceMenu?.Press("LANCER");
            }

            return;
        }

        if (scene == "song")
        {
            RememberDeed(DeedKind.SlewAlpha, "Loup croc-de-fer alpha");
        }

        ArriveIn(Tavern);
        if (Tavern is not { } tavern)
        {
            return;
        }

        await ToSignal(GetTree().CreateTimer(6.0), SceneTreeTimer.SignalName.Timeout);
        if (tavern.Crowd.Parties.FirstOrDefault(t => t.Local) is { } table && scene is "table" or "thirteen")
        {
            _heroView.SnapTo(tavern.Crowd.Parties.First(t => t.Local).At + new Vector3(1.9f, 0f, 1.2f));
            OpenTable($"table:{tavern.Crowd.Parties.First(t => t.Local).Table}");
            if (scene == "thirteen")
            {
                _choiceMenu.Close();
                PlayThirteen(3);
                await ToSignal(GetTree().CreateTimer(4.0), SceneTreeTimer.SignalName.Timeout);
                _diceMenu?.Press("M'ARRÊTER");
            }
        }
        else if (scene == "meals" && Villagers.FirstOrDefault(v => v.Data.Post == "bar" && RoomOf(v.Current?.Place) == tavern) is { } keeper)
        {
            OpenMeals(keeper, Village!.Tavern!);
        }
        else if (scene == "song" && Villagers.FirstOrDefault(v => v.Data.Post == "stage" && RoomOf(v.Current?.Place) == tavern) is { } bard)
        {
            _heroView.SnapTo(bard.View.GlobalPosition + new Vector3(1.4f, 0f, 1.4f));
            OnHamletInteraction(new TownInteraction(bard.Data.Id, TownInteractionKind.Talk, string.Empty, default));
        }
        else if (scene is "brawl" or "fists")
        {
            while (!tavern.Crowd.IsBrawling && !tavern.Crowd.Provoke())
            {
                await Frames(5);
            }

            while (!tavern.Crowd.CanStepIn)
            {
                await Frames(1);
            }

            _heroView.SnapTo(tavern.Crowd.FightAt + new Vector3(1.6f, 0f, 1.8f));
            if (scene == "fists")
            {
                StepOutside();
            }
            else
            {
                OpenBrawl();
            }
        }
    }

    private void StepOut()
    {
        if (InHamlet)
        {
            LeaveHamlet();
        }
    }

    private void StandOn(HexCoord cell)
    {
        StopWalking();
        _heroCell = cell;
        RefreshChunks();
        _heroView.SnapTo(StandingSpot(cell));
        LookAround();
    }

    /// <summary>La taverne : rumeur contre une tournée, Treize, repas, bagarre de bout en bout.</summary>
    private async Task ProbeTavernGames()
    {
        _purse.Earn(300);
        LeaveRoom();
        ArriveIn(Tavern);
        if (Tavern is not { } tavern || _room != Tavern || _here is not { } here || _diceMenu is not { } dice)
        {
            Probe(false, "on n'entre pas dans la taverne");
            return;
        }

        tavern.Crowd.Clear();
        tavern.Crowd.Enter(HallTime, 20);
        await Frames(4);
        IReadOnlyList<TableParty> parties = tavern.Crowd.Parties;
        Probe(parties.Count > 0 && TavernLife(tavern).Count() == parties.Count, "aucune tablée à qui parler");
        TableParty table = parties[0];
        OpenTable($"table:{table.Table}");
        Probe(_choiceMenu.IsOpen, "on ne peut pas s'asseoir à une table");
        _choiceMenu.Close();

        int copper = _purse.Copper;
        int known = _rumors.Known.Count + _rumors.News.Count;
        string heard = BuyRound(table, table.Size);
        Probe(heard.Length > 10 && !heard.Contains('{') && _purse.Copper == copper - table.Size && known != _rumors.Known.Count + _rumors.News.Count, $"la tournée n'apprend rien : {heard}");
        Probe(RumorsOnMap().Count() == _rumors.Known.Count(r => r.Kind != RumorKind.Village), "une rumeur n'arrive pas sur la carte");
        Probe(_treatedTables.ContainsValue(Today), "la même table raconte tout à volonté");

        // Une partie de Treize : la mise part, les comptes tombent juste.
        copper = _purse.Copper;
        PlayThirteen(3);
        Probe(dice.IsOpen && _purse.Copper == copper - 3 && here.DiceGames == 1, "la mise n'est pas prélevée");
        await ToSignal(GetTree().CreateTimer(1.3), SceneTreeTimer.SignalName.Timeout);
        Probe(dice.Press("M'ARRÊTER"), "on ne peut pas s'arrêter");
        await ToSignal(GetTree().CreateTimer(4.2), SceneTreeTimer.SignalName.Timeout);
        Probe(dice.Faces().All(f => f.Wanted == f.Shown) && new[] { copper - 3, copper, copper + 3 }.Contains(_purse.Copper), "les comptes du Treize sont faux");
        dice.Press("SE LEVER");

        // Un plat chaud : il s'ajoute au héros, et s'oublie le lendemain.
        MealResource meal = here.Data.Tavern!.Meals.First(m => m.MaxHp > 0);
        int hp = MaxHeroHp;
        Eat(meal, meal.Price);
        Probe(MaxHeroHp == hp + meal.MaxHp && CaptureSave().Hero.Meal?.Id == meal.Id && VillageHudText().Contains(meal.Name, StringComparison.Ordinal), "le repas ne nourrit pas");
        _meal = _meal! with { Until = PlaySeconds - 1 };
        TickMeal();
        Probe(MaxHeroHp == hp && _meal is null && _heroHp <= hp, "le repas ne se digère jamais");

        // La bagarre : on parie, on sépare, puis on s'en mêle.
        Engine.TimeScale = 4;
        for (int wait = 0; wait < 600 && !tavern.Crowd.Provoke(); wait++)
        {
            await Frames(1);
        }

        async Task<bool> WaitFor(Func<bool> ready, double seconds)
        {
            double until = _time + seconds;
            while (!ready() && _time < until)
            {
                await Frames(1);
            }

            return ready();
        }

        Probe(await WaitFor(() => tavern.Crowd.CanStepIn, 60), "on ne peut pas se mêler de la bagarre");
        Probe(TavernLife(tavern).Any(i => i.Kind == TownInteractionKind.Brawl), "la bagarre n'est pas proposée");
        OpenBrawl();
        Probe(_choiceMenu.IsOpen, "le choix de la bagarre ne s'ouvre pas");
        _choiceMenu.Close();
        int standing = here.Standing;
        copper = _purse.Copper;
        Bet(TavernBrawl.Bumped);
        Probe(_purse.Copper == copper - BetPrice, "le pari est gratuit");
        SeparateFighters(here, new DiceCheck(-99, Array.Empty<DiceBonus>()));
        Probe(_purse.Copper == copper && _betOn is null, "séparer les bagarreurs ne rend pas les paris");
        Probe(here.Standing == Standing.Shift(standing, 2) || _heroHp < MaxHeroHp, "séparer une bagarre ne change rien");
        Probe(await WaitFor(() => !tavern.Crowd.IsBrawling, 120), "la bagarre séparée ne finit pas");

        for (int wait = 0; wait < 4000 && !tavern.Crowd.Provoke(); wait++)
        {
            await Frames(1);
        }

        if (await WaitFor(() => tavern.Crowd.CanStepIn, 60))
        {
            _heroHp = MaxHeroHp;
            standing = here.Standing;
            string? weapon = _loadout.MainHand?.Id;
            StepOutside();
            Engine.TimeScale = 1;
            await WaitFor(() => _combat is not null, 6);
            Probe(_combat?.Session is { } fight && _fistFight && !Indoors && fight.Combatants.Count == 2, "la bagarre ne sort pas dans la rue");
            await PlayFight(60);
            await Frames(3);
            Probe(!_fistFight && !MenuOpen && _heroHp > 0 && _heroHp < MaxHeroHp && here.Standing != standing, "la bagarre laisse le héros intact, ou pire");
            Probe(_loadout.MainHand?.Id == weapon, "le héros ne reprend pas ses armes après la bagarre");
        }
        else
        {
            Probe(false, "pas de seconde bagarre");
        }

        Engine.TimeScale = 1;
        StepOut();
    }

    /// <summary>On parle de ce que le héros a fait, une fois chacun ; le barde en a fait une chanson.</summary>
    private void ProbeMemory()
    {
        _chronicle = new Chronicle();
        Villager one = Villagers[0];
        Villager two = Villagers[1];
        Probe(Remark(one) is null && Verse() is null, "on commente ce qui n'est pas arrivé");
        foreach (DeedKind kind in Enum.GetValues<DeedKind>())
        {
            RememberDeed(kind, "Sujet de sonde");
            string? said = Remark(one);
            Probe(said is { Length: > 10 } && !said.Contains('{'), $"commentaire incomplet sur {kind} : {said}");
            Probe(Remark(one) is null, "un habitant se répète");
        }

        Probe(Remark(two) is not null, "un seul habitant est au courant");
        Probe(Verse() is { } verse && verse.Contains("Sujet de sonde", StringComparison.Ordinal) && Ballad() is { Length: > 60 }, "le barde ne chante pas la victoire");
        Probe(CaptureSave().World.Chronicle.Deeds.Count > 5, "les exploits ne sont pas sauvegardés");
        _chronicle = new Chronicle();
    }

    /// <summary>Le second village : une route y mène, chaque lieu est accessible, il a sa vie à lui.</summary>
    private async Task ProbeSettlements()
    {
        LeaveRoom();
        StepOut();
        Probe(_settlements.Count >= 2, "il n'y a qu'un village");
        foreach (Settlement village in _settlements.Skip(1).Where(s => !s.Data.IsFallen))
        {
            string name = village.Data.Name;
            Probe(CellsOf(village).Count() == HexCoord.Range(village.Cell, village.Data.SafeRadius).Count(), $"{name} est au bord de l'eau");
            Probe(_settlements.Where(s => s != village).All(s => s.Cell.DistanceTo(village.Cell) > 8), $"{name} touche un autre village");
            StandOn(village.Cell);
            Probe(_here == village && Hamlet == village.Hamlet, $"{name} : le héros ne sait pas où il est");
            if (Hamlet is not { } hamlet || Hall is not { } hall || Tavern is not { } tavern)
            {
                Probe(false, $"{name} : il manque un bâtiment");
                continue;
            }

            Vector3 gate = hamlet.ToGlobal(new Vector3(0f, 0f, hamlet.Plan.Edge - 0.5f));
            _heroView.SnapTo(gate + Vector3.Up * 0.01f);
            village.Welcomed = false;
            EnterHamlet();
            foreach (string place in Village!.Villagers.SelectMany(v => v.Schedule).Select(e => e.Place).Where(p => RoomOf(p) is null && BackRoom(p) is null).Concat(new[] { "hall_door", "tavern_door", "home" }).Distinct())
            {
                Vector3 goal = hamlet.PlacePosition(place, 0);
                Probe(hamlet.CanReach(gate, goal), $"{name} : lieu inaccessible, {place}");
                Probe(hamlet.IsClear(goal, 0.3f), $"{name} : lieu dans un mur, {place}");
            }

            Probe(new[] { "desk", "bar", "stage" }.All(p => Villagers.Any(v => v.Data.Post == p)), $"{name} : un poste est vide");
            ArriveIn(hall);
            await Frames(4);
            Probe(InGuild && hall.Crowd.Count > 4, $"{name} : le hall est mort");
            OpenBoard();
            Probe(hall.Board.Papers.Count > 0 && hall.Board.Papers.Values.All(p => OwnerOf(p.Text.Id) == village), $"{name} : le tableau affiche les quêtes d'ailleurs");
            hall.Board.Close();
            LeaveRoom();
            await ProbeKnackery(village, name);
            await ProbeWaking(village, name);
            ArriveIn(tavern);
            await Frames(4);
            Probe(_room == tavern && tavern.Crowd.Count > 4 && !tavern.Decor.Values.SequenceEqual(_settlements[0].Tavern!.Decor.Values), $"{name} : la taverne n'est pas la sienne");
            Probe(village.Visited && _chronicle.Deeds.Any(d => d.Kind == DeedKind.FirstVisit), $"{name} : la première visite ne compte pas");
            LeaveRoom();
            StepOut();
        }

        ProbeTheLongRoad();
        StandOn(_settlements[0].Cell);
        Probe(_here == _settlements[0], "on ne revient pas au premier village");
    }

    /// <summary>Au fond du hall : on entre chez le dépeceur, il est là, tout s'atteint, et l'on ressort dans le hall.</summary>
    private async Task ProbeKnackery(Settlement village, string name)
    {
        ArriveIn(village.Hall);
        await Frames(3);
        Probe(village.Hall!.Navigator.FindPath(village.Hall.Flat(_heroView.GlobalPosition), village.Hall.Flat(village.Hall.PlacePosition(KnackeryPlace))) is { Count: > 0 } way && way[^1].Length() > 0 && village.Hall.ToGlobal(new Vector3(way[^1].X, 0f, way[^1].Y)).DistanceTo(village.Hall.PlacePosition(KnackeryPlace)) < 0.6f, $"{name} : la porte du dépeceur est inaccessible");
        _hauled.Add(new Carcass(Species.First(m => Butchery.NeedsKnacker(m.CarcassKilos)).Id, 0, 0, 3, PlaySeconds));
        EnterBackRoom(KnackeryPlace);
        await Frames(4);
        Probe(_room is not null && _room == Knackery && Knackery!.HiddenWalls is >= 1 and <= 2 && _onSlab is not null, $"{name} : on n'entre pas chez le dépeceur");
        if (_room is not HouseView room || room != Knackery || Villagers.FirstOrDefault(v => v.Current?.Place == KnackeryPlace) is not { } knacker)
        {
            Probe(false, $"{name} : pas de dépeceur dans sa salle");
            return;
        }

        Probe(room.InRoom(knacker.View.GlobalPosition) && PeopleIn(room).Any(p => p.Id == knacker.Data.Id), $"{name} : on ne peut pas parler au dépeceur");
        foreach (Node3D marker in room.GetNode("Interactions").GetChildren().OfType<Node3D>())
        {
            Vector3? near = room.Navigator.FindPath(room.Flat(_heroView.GlobalPosition), room.Flat(marker.GlobalPosition)) is { Count: > 0 } path ? room.ToGlobal(new Vector3(path[^1].X, 0f, path[^1].Y)) : null;
            Probe(near is { } at && at.DistanceTo(marker.GlobalPosition) < 1.2f && (!marker.HasMeta("model") || room.HasNode(marker.GetMeta("model").AsString())), $"{name} : hors d'atteinte chez le dépeceur, {marker.Name}");
        }

        string block = ManaCores.BlockOf(Species.First(m => HasCore(m) && m.IsBoss && !m.GreatCore).Id);
        _inventory.Add(block, 1);
        _purse.Earn(5000);
        TalkTo(knacker);
        Probe(KnackerChoices(knacker).Count() == (MasterHere ? 4 : 3), $"{name} : le dépeceur ne propose pas ce qu'il sait faire");
        _choiceMenu.Close();
        _inventory.TryRemove(block, 1);
        _hauled.Clear();
        LeaveBackRoom();
        await Frames(3);
        Probe(InGuild && _onSlab is null && _heroView.GlobalPosition.DistanceTo(village.Hall.PlacePosition(KnackeryPlace)) < 0.5f, $"{name} : on ne ressort pas dans le hall");
        LeaveRoom();
    }

    /// <summary>
    /// L'infirmerie et la chambre : on y entre et l'on en ressort au bon endroit, tout s'y atteint. Puis chaque réveil se
    /// joue : en entier au premier village, coupé court par une touche dans les autres.
    /// </summary>
    private async Task ProbeWaking(Settlement village, string name)
    {
        foreach ((HouseView? back, TavernView? parent) in new[] { (village.Infirmary, (TavernView?)village.Hall), (village.InnRoom, village.Tavern) })
        {
            ArriveIn(parent);
            await Frames(3);
            if (back is null || parent is null)
            {
                Probe(false, $"{name} : il manque une arrière-pièce");
                continue;
            }

            Vector3 before = parent.PlacePosition(back.Place);
            Vector3? reached = parent.Navigator.FindPath(parent.Flat(_heroView.GlobalPosition), parent.Flat(before)) is { Count: > 0 } way ? parent.ToGlobal(new Vector3(way[^1].X, 0f, way[^1].Y)) : null;
            Probe(reached is { } there && there.DistanceTo(before) < 0.6f, $"{name} : la porte est inaccessible, {back.Place}");
            EnterBackRoom(back.Place);
            await Frames(3);
            Probe(_room == back && back.HiddenWalls is >= 1 and <= 2, $"{name} : on n'entre pas, {back.Place}");
            foreach (Node3D marker in back.GetNode("Interactions").GetChildren().Concat(back.GetNode("Places").GetChildren()).OfType<Node3D>())
            {
                Vector3? near = back.Navigator.FindPath(back.Flat(_heroView.GlobalPosition), back.Flat(marker.GlobalPosition)) is { Count: > 0 } path ? back.ToGlobal(new Vector3(path[^1].X, 0f, path[^1].Y)) : null;
                Probe(near is { } at && at.DistanceTo(marker.GlobalPosition) < (marker.Name.ToString().StartsWith("bed_", System.StringComparison.Ordinal) ? 1.4f : 0.6f) && (!marker.HasMeta("model") || back.HasNode(marker.GetMeta("model").AsString())), $"{name} : hors d'atteinte, {back.Place} / {marker.Name}");
            }

            LeaveBackRoom();
            await Frames(3);
            Probe(_room == parent && _heroView.GlobalPosition.DistanceTo(before) < 0.6f, $"{name} : on ne ressort pas au bon endroit, {back.Place} ({_room?.Name}, {parent.ToLocal(_heroView.GlobalPosition)} au lieu de {parent.ToLocal(before)})");
            LeaveRoom();
        }

        Probe(Villagers.Any(v => v.Current?.Place == InfirmaryPlace && village.Infirmary?.InRoom(v.View.GlobalPosition) == true), $"{name} : pas de médecin à l'infirmerie");
        bool whole = village == _settlements[0];
        _instantWake = false;
        foreach (ReturnTerms terms in DeathReturn.Options(100000, _progress.Level, InnPrice, healerHelps: true))
        {
            _purse.Earn(terms.GoldCost);
            WakeUp(terms, VillageCell);
            RoomView? wanted = terms.Place switch { ReturnPlace.Guild => village.Infirmary, ReturnPlace.Inn => village.InnRoom, _ => null };
            bool lay = false;
            ulong limit = Time.GetTicksMsec() + 25000;
            for (int i = 0; _waking && Time.GetTicksMsec() < limit; i++)
            {
                lay |= _heroView.IsLying;
                _skipWake |= !whole && i > 5;
                await Frames(1);
            }

            Probe(!_waking && !_changingRoom && Hud.Visible && _curtain.Color.A < 0.05f && !_heroView.IsLying, $"{name} : le réveil ne rend pas la main, {terms.Place}");
            Probe(_room == wanted && (wanted is null || lay || !whole), $"{name} : réveil au mauvais endroit, {terms.Place}");
            LeaveRoom();
        }

        _instantWake = true;
    }

    /// <summary>La route de la capitale : longue, toujours praticable, et trois mauvais coins à traverser.</summary>
    private void ProbeTheLongRoad()
    {
        if (_settlements.FirstOrDefault(s => s.Data.IsRemote) is not { } city)
        {
            Probe(false, "il n'y a pas de capitale");
            return;
        }

        List<HexCoord> road = Causeway().ToList();
        Probe(road.Count > 35 && road.All(c => c.DistanceTo(HexCoord.Zero) <= WorldRadius || _world.CellAt(c) == new HexCell(HexTerrain.Grass)), "une grande route est coupée");
        Probe(road.All(IsLand), $"une route passe dans l'eau ({string.Join(", ", road.Where(c => !IsLand(c)))})");
        Probe(city.Cell.DistanceTo(HexCoord.Zero) >= 55, "la capitale est trop près du départ");
        HashSet<string> looks = AtmosphereData.Looks.Select(l => l.Id).ToHashSet();
        foreach (string look in Perils.Select(p => p.Look).Concat(_settlements.Select(s => s.Data.Look)).Concat(_dungeonSites.Select(d => d.Data.Look)).Concat(new[] { "woods", "room", "den", "fallen" }))
        {
            Probe(looks.Contains(look), $"l'ambiance « {look} » n'existe pas");
        }

        Probe(Perils.Count >= 3 && _signposts.Count == Perils.Count * 2, "un mauvais coin n'a pas ses écriteaux");
        foreach (PerilZoneResource peril in Perils)
        {
            var center = new HexCoord(peril.Cell.X, peril.Cell.Y);
            int crossed = road.Count(c => c.DistanceTo(center) <= peril.Radius);
            int lairs = ChunkCoord.Of(center, ChunkSize).Around(1).SelectMany(WildLairs).Count(l => l.Cell.DistanceTo(center) <= peril.Radius + 2);
            Probe(crossed >= peril.Radius, $"la route évite {peril.Name}");
            Probe(lairs >= 1, $"{peril.Name} est désert");
            Probe(center.DistanceTo(city.Cell) > peril.Radius + city.Data.SafeRadius, $"{peril.Name} mord sur la capitale");
        }

        // Un quart de chaque rue : son milieu peut tomber sur la fontaine.
        Vector3 gate = city.Hamlet!.ToGlobal(new Vector3(0f, 0f, 88f));
        foreach (Street street in city.Hamlet.Plan.Streets)
        {
            System.Numerics.Vector2 spot = System.Numerics.Vector2.Lerp(street.From, street.To, 0.25f);
            Probe(city.Hamlet.CanReach(gate, city.Hamlet.ToGlobal(new Vector3(spot.X, 0f, spot.Y))), $"une rue de la capitale est murée, vers {spot}");
        }

        var outside = city.Hamlet.ToGlobal(new Vector3(88.9f, 0f, 0f));
        Probe(!city.Hamlet.CanReach(outside, city.Hamlet.PlacePosition("west_street", 0)) || city.Hamlet.PathBetween(outside, city.Hamlet.PlacePosition("west_street", 0)).Any(p => Mathf.Abs(city.Hamlet.ToLocal(p).X) < 5f && city.Hamlet.ToLocal(p).Z > 80f), "on entre dans la capitale à travers la muraille");
    }

    /// <summary>
    /// Développement : ce que chaque sorte d'objet coûte en calcul. On les endort une à une, de façon cumulée ;
    /// ce que l'image gagne est leur part. À lancer avec « --disable-vsync ».
    /// </summary>
    private async Task MeasureParts()
    {
        await ToSignal(GetTree().CreateTimer(4.0), SceneTreeTimer.SignalName.Timeout);
        await MeasureFrames("tout");
        var kinds = new Dictionary<string, List<Node>>();
        void Walk(Node node)
        {
            string kind = node is AnimationMixer ? "AnimationMixer" : node.GetType().Name;
            if (node is AnimationMixer or Skeleton3D || node.IsProcessing())
            {
                (kinds.TryGetValue(kind, out List<Node>? list) ? list : kinds[kind] = new List<Node>()).Add(node);
            }

            foreach (Node child in node.GetChildren(includeInternal: true))
            {
                Walk(child);
            }
        }

        Walk(GetTree().Root);
        foreach ((string kind, List<Node> nodes) in kinds.Where(k => k.Key != nameof(WorldController)).OrderByDescending(k => k.Key == nameof(AnimationMixer) ? 1000 : k.Value.Count).Take(5))
        {
            nodes.Where(IsInstanceValid).ToList().ForEach(n => n.ProcessMode = ProcessModeEnum.Disabled);
            await MeasureFrames($"sans {kind} ({nodes.Count})");
        }

        foreach (CanvasLayer layer in FindChildren("*", nameof(CanvasLayer), owned: false).Cast<CanvasLayer>())
        {
            layer.Visible = false;
        }

        await MeasureFrames("sans affichage");
        SetProcess(false);
        await MeasureFrames("sans le monde");
        GetTree().Quit();
    }

    private async Task MeasureFrames(string name)
    {
        for (int i = 0; i < 10; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        var times = new List<double>();
        int collections = System.GC.CollectionCount(0);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread();
        System.TimeSpan paused = System.GC.GetTotalPauseDuration();
        ulong start = Time.GetTicksUsec(), last = start;
        while (last - start < 2_500_000)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            ulong now = Time.GetTicksUsec();
            times.Add((now - last) / 1000.0);
            last = now;
        }

        times.Sort();
        Log.Info(LogCategory, $"PART {name} : médiane {times[times.Count / 2]:0.0} ms, 95 % sous {times[times.Count * 95 / 100]:0.0}, pire {times[^1]:0.0}, mémoire {(System.GC.GetAllocatedBytesForCurrentThread() - allocated) / 1024.0 / times.Count:0.0} Ko par image, {System.GC.CollectionCount(0) - collections} nettoyages pour {(System.GC.GetTotalPauseDuration() - paused).TotalMilliseconds:0} ms");
    }

    /// <summary>Les épreuves de rang : les points ouvrent la porte, le duel la fait passer, et une bête attend dehors.</summary>
    private async Task ProbeExams()
    {
        await Frames(6);
        LeaveRoom();
        StepOut();
        foreach (AdventurerRank rank in Enum.GetValues<AdventurerRank>().Where(r => r != AdventurerRank.F))
        {
            RankExamResource? exam = ExamFor(rank);
            Probe(exam is { Title.Length: > 0, Brief.Length: > 0, Won.Length: > 0 }, $"pas d'épreuve pour le rang {rank}");
            Probe(exam?.Kind switch
            {
                ExamKind.Duel => exam.Examiner is { Visual: not null, Deck.Count: > 3 } && exam.Lost.Length > 0,
                ExamKind.LoneHunt => Species.Any(s => s.Id == exam.TargetId),
                ExamKind.Depths => SiteOf(exam.TargetId) is not null,
                _ => false,
            }, $"l'épreuve du rang {rank} n'a pas de cible");
        }

        if (_guild.Rank != AdventurerRank.F || ExamFor(AdventurerRank.E) is not { } first)
        {
            Probe(false, "la sonde des épreuves attend un débutant");
            return;
        }

        _guild.AddRankPoints(_guild.RankThresholds[0]);
        Probe(_guild.OpenExam is null, "une seule récompense suffit à ouvrir l'épreuve");
        _guild.AddRankPoints(0, Guild.QuestsPerRank);
        Probe(_guild.Rank == AdventurerRank.F && _guild.OpenExam == AdventurerRank.E, "les points font encore monter de rang tout seuls");
        ArriveInHall();
        await Frames(3);
        Villager clerk = Villagers.First(v => v.Data.Post == "desk");
        OpenCounter(clerk);
        Probe(CounterChoices(clerk)[0].Label.StartsWith("L'ÉPREUVE", StringComparison.Ordinal), "la réceptionniste ne propose pas l'épreuve");
        _choiceMenu.Close();
        await Frames(2);
        for (int attempt = 0; attempt < 4 && _guild.Rank == AdventurerRank.F; attempt++)
        {
            _heroHp = MaxHeroHp;
            BeginDuel(first);
            Probe(_combat?.Session is { } fight && fight.Combatants.Count == 2 && !Indoors, "le duel ne commence pas");
            await PlayFight(60);
            await Frames(3);
            Probe(_duel is null && !MenuOpen && _combat is null && _heroHp > 0, "on ne revient pas du duel");
        }

        Log.Info(LogCategory, $"[Sonde] duel : rang {_guild.Rank}.");
        // Selon les cartes tirées, Hilda peut gagner quatre fois : la suite n'en dépend pas.
        if (_guild.Rank == AdventurerRank.F)
        {
            _guild.BeginExam(HexCoord.Zero);
            _guild.PassExam();
            Promote();
        }

        _guild.AddRankPoints(_guild.RankThresholds[1], Guild.QuestsPerRank);
        BeginExam(ExamFor(AdventurerRank.D)!);
        Probe(_guild.Exam is { Passed: false } && ExamPlace is { } place && place.DistanceTo(VillageCell) is > 4 and < 16 && VillageHudText().Contains("ÉPREUVE", StringComparison.Ordinal), "la bête de l'épreuve n'est nulle part");
        Probe(CaptureSave().Guild.Exam == _guild.Exam && CaptureSave().Guild.Rank == AdventurerRank.E, "l'épreuve n'est pas sauvegardée");
        StandOn(ExamPlace!.Value.Neighbors().First(c => _world.CellAt(c).IsWalkable));
        for (int wait = 0; wait < 400 && _combat is null && !_monsters.Any(m => m.IsExamBeast); wait++)
        {
            await Frames(1);
        }

        WorldMonster? beast = _monsters.FirstOrDefault(m => m.IsExamBeast);
        Probe(beast is not null, "la bête désignée n'est pas au rendez-vous");
        if (beast is null)
        {
            return;
        }

        if (_combat is null)
        {
            beast.Hp = 1;
            TryEngage(heroHasInitiative: true, beast, foes: new List<WorldMonster> { beast });
        }

        await PlayFight(60);
        await Frames(3);
        Log.Info(LogCategory, $"[Sonde] chasse seul : {_guild.Exam}.");
        Probe(_awaitingReturn || _guild.Exam is { Passed: true }, "abattre la bête seul ne valide pas l'épreuve");
        _deathScreen.Close();
        _awaitingReturn = false;
    }
}
