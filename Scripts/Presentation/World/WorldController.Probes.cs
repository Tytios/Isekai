using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.Living;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Sondes de test (« --probe ») : le jeu tourne pour de vrai, sans joueur, et se contrôle lui-même.
/// Les tests xUnit couvrent les règles ; les sondes couvrent ce qu'ils ne voient pas : données
/// complètes, menus qui tiennent à l'écran, marche, combat mené jusqu'au bout.
/// </summary>
/// <remarks>Code de sortie 1 au premier échec : <c>Tools/verifier.bat</c> s'arrête alors.</remarks>
public partial class WorldController
{
    /// <summary>Formats d'écran essayés, en unités d'interface (hauteur 900 au moins, comme en jeu).</summary>
    private static readonly (string Name, Vector2I Size)[] ProbeScreens =
    {
        ("16:9", new Vector2I(1920, 1080)),
        ("21:9", new Vector2I(2560, 1080)),
        ("16:10", new Vector2I(1280, 800)),
        ("4:3", new Vector2I(1024, 768)),
    };

    private readonly List<string> _probeFailures = new();
    private int _probeCount;

    /// <summary>La sonde tient le rôle du joueur : le combat ne se joue pas tout seul.</summary>
    private bool _probeByHand;

    private void Probe(bool ok, string what)
    {
        _probeCount++;
        if (!ok)
        {
            _probeFailures.Add(what);
            Log.Error("Sonde", $"ÉCHEC : {what}");
        }
    }

    private async void RunProbes()
    {
        try
        {
            // Des parts indépendantes, qu'on peut lancer en même temps ; « --probe » seul fait tout.
            string[] args = OS.GetCmdlineUserArgs();
            if (args.Contains("--probe") || args.Contains("--probe=1"))
            {
                ProbeData();
                ProbeCatalog();
                ProbeGestures();
                ProbeTalk();
                ProbeMemory();
                await ProbeTutorial();
                await ProbeHall();
            }

            if (args.Contains("--probe") || args.Contains("--probe=2"))
            {
                await ProbeMenus();
                await ProbeCreation();
                ProbeTrade();
                await ProbeWindows();
                await ProbeWalk();
                await ProbePad();
                await ProbeMap();
                await ProbeCombat();
                await ProbeWeapons();
                await ProbeHelp();
                ProbeFugitives();
                ProbeStages();
                await ProbeJoin();
                await ProbeReturn();
            }

            if (args.Contains("--probe") || args.Contains("--probe=3"))
            {
                await ProbeTavern();
                await ProbeTavernGames();
            }

            if (args.Contains("--probe") || args.Contains("--probe=4"))
            {
                await ProbePractice();
                await ProbeRuins();
                ProbeOverlaps();
                await ProbeSettlements();
                await ProbeHouses();
            }

            if (args.Contains("--probe") || args.Contains("--probe=6"))
            {
                await ProbeExams();
                await ProbeStories();
                await ProbeWeather();
                await ProbeNature();
                ProbeCompass();
                ProbeShrines();
                ProbeWayside();
            }

            if (args.Contains("--probe=climbs"))
            {
                ProbeClimbs();
            }

            if (args.Contains("--probe") || args.Contains("--probe=7"))
            {
                await ProbeVillageWorks();
                await ProbeFestivals();
                await ProbeFishing();
                ProbeClauses();
                await ProbeBivouac();
            }

            if (args.Contains("--probe") || args.Contains("--probe=9"))
            {
                await ProbeTrails();
                await ProbeMelee();
                await ProbePlea();
                ProbeLessons();
            }

            if (args.Contains("--probe") || args.Contains("--probe=8") || args.Contains("--probe=strides"))
            {
                await ProbeStrides();
            }

            if (args.Contains("--probe") || args.Contains("--probe=8"))
            {
                await ProbeRevival();
                await ProbeGreats();
                await ProbeRival();
                await ProbeOutfit();
                await ProbeWork();
                await ProbeCollection();
            }

            // Celle-ci part du menu, avec une partie d'essai : « --review-lessons --save-slot=n_… --probe=review ».
            if (args.Contains("--probe=review"))
            {
                if (_saves.IsReview)
                {
                    await ProbeReview();
                    return;
                }

                Probe(_saves.IsActive && _tutorial.IsDone && _loadout.Owned.Count > 0, "sa partie ne revient pas après la formation revue");
                Probe(CanSkipTraining, "la formation revue n'est pas retenue");
            }

            // Avec le vrai Steam, lancé et connecté : à la main seulement.
            if (args.Contains("--probe=steam"))
            {
                await Isekai.Platform.SteamSelfCheck.Run(Game.Instance.Net.Social, Probe, () => Frames(1));
            }

            // Celle-ci se lance à deux jeux (Tools/sondes.ps1) : « --probe » seul ne la fait pas.
            if (args.Contains("--probe=duo"))
            {
                await ProbeDuo();
            }

            if (args.Contains("--probe") || args.Contains("--probe=5"))
            {
                await ProbeLiving();
            }
        }
        catch (Exception error)
        {
            Probe(false, $"exception : {error}");
        }

        Log.Info("Sonde", _probeFailures.Count == 0 ? $"{_probeCount} contrôles, tous bons." : $"{_probeFailures.Count} échec(s) sur {_probeCount} contrôles.");
        Game.Instance.Quit(_probeFailures.Count == 0 ? 0 : 1);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    // ───────────────────────────── Données ─────────────────────────────

    private void ProbeData()
    {
        foreach (string path in ResourcesIn("res://Data"))
        {
            Resource? data = GD.Load(path);
            Probe(data is not null, $"{path} ne se charge pas");
            switch (data)
            {
                case CardResource card:
                    Probe(card.Illustration is not null, $"carte sans illustration : {card.Id}");
                    Probe(card.Id.Length > 0 && card.Name.Length > 0, $"carte sans nom : {path}");
                    break;
                case ItemResource item:
                    Probe(item.Icon is not null, $"objet sans icône : {item.Id}");
                    Probe(item.Name.Length > 0 && item.Description.Length > 0, $"objet sans nom ou description : {path}");
                    break;
                case WeaponResource weapon:
                    Probe(weapon.Icon is not null, $"arme sans icône : {weapon.Id}");
                    break;
                case MonsterResource monster:
                    Probe(monster.Visual is not null && monster.Deck.Count > 0, $"monstre incomplet : {monster.Id}");
                    break;
            }
        }
    }

    /// <summary>Tout ce qu'une recette ou une ressource nomme existe, et rien ne s'achète moins cher qu'il ne se revend.</summary>
    private void ProbeCatalog()
    {
        // L'effort par niveau, en bêtes de son niveau : court au début, toujours plus long ensuite.
        int[] steps = Progression.CharacterLevelThresholds;
        float[] foes = steps.Select((xp, i) => (xp - (i == 0 ? 0 : steps[i - 1])) / (float)((i + 1) * Progression.CharacterXpPerMonsterLevel)).ToArray();
        Probe(foes[0] <= 15f && foes[^1] >= 5f * foes[0] && foes.Zip(foes.Skip(1)).All(p => p.Second >= p.First), "les niveaux ne sont pas de plus en plus longs");

        // Les objets composés au chargement (noyaux, quartiers) compris : ce sont eux qu'aucun fichier ne montre.
        foreach (ItemResource item in _itemsById.Values)
        {
            Probe(item.Icon is not null, $"objet sans image : {item.Id}");
        }

        foreach (RecipeResource recipe in Catalog.Recipes)
        {
            Probe(recipe.Ingredients.Count > 0 && recipe.Ingredients.Keys.All(_itemsById.ContainsKey), $"recette {recipe.Id} : ingrédient inconnu");
            Probe(recipe.IsWeapon ? _weaponsById.ContainsKey(recipe.ResultId) : _itemsById.ContainsKey(recipe.ResultId), $"recette {recipe.Id} : résultat inconnu");
        }

        foreach ((Isekai.Simulation.Hex.HexCoord cell, GatherSpot spot) in _gatherSpots.Where(g => g.Key != Isekai.Simulation.Hex.HexCoord.Zero))
        {
            Vector3 at = spot.View.GlobalPosition;
            Probe(!TrainingFloor().HasPoint(new Vector2(at.X, at.Z)) && !InAnyHamlet(at), $"une récolte pousse dans un bâtiment ({cell})");
        }

        foreach (GatherNodeResource node in Catalog.Gathering)
        {
            Probe(_itemsById.ContainsKey(node.ItemId) && node.Model is not null, $"ressource incomplète : {node.Id}");
            Probe(node.Sound is Sfx.Pluck or Sfx.Mine or Sfx.Chop or Sfx.StepStone, $"bruit de récolte étrange : {node.Id} ({node.Sound})");
        }

        foreach (ItemResource item in Catalog.Items)
        {
            Probe(item.BuyPrice == 0 || item.BuyPrice > item.Price, $"{item.Id} se revend plus cher qu'il ne s'achète");
        }

        Probe(_gatherSpots.Count > 20, "presque rien à récolter autour du départ");
        Probe(_gatherSpots.Count(s => s.Value.Data.Id == FirstPlant && s.Key.DistanceTo(Isekai.Simulation.Hex.HexCoord.Zero) <= 3) >= 2, "pas de vacoa près du départ");
        Probe(System.Enum.GetValues<Profession>().Where(p => Catalog.Gathering.Any(n => n.Profession == p)).All(p => Catalog.Gathering.Any(n => n.Profession == p && n.MinLevel >= 5)), "un métier de récolte n'a plus rien à découvrir après ses débuts");
    }

    /// <summary>La formation, jouée du début à la fin par les mêmes actions que le joueur.</summary>
    private async Task ProbeTutorial()
    {
        _tutorial = new Tutorial();
        _loadout = NewLoadout(Array.Empty<string>(), null, null);
        _outfit = NewOutfit(null, null);
        _inventory = new Inventory();
        _led = false;
        RefreshObjective();

        async Task Talk()
        {
            _heroView.SnapTo(_instructor!.GlobalPosition + Vector3.Back * 1.6f);
            RefreshOffer();
            Probe(_offer?.Text.Contains(InstructorName, StringComparison.Ordinal) == true, "l'instructrice ne propose pas de parler");
            Probe(_contour.Count > 0, "aucun contour près de l'instructrice");
            _offer?.Open();
            await Frames(2);
            _choiceMenu.Close();
            await Frames(1);
        }

        await Talk();
        Probe(_tutorial.Step == TutorialStep.Spar && _loadout.MainHand is not null, "pas d'épée d'entraînement");
        int hp = _heroHp;
        await ProbeGuidedFight();
        Probe(_tutorial.Step == TutorialStep.Report && _heroHp == hp, $"le combat d'entraînement n'a pas compté ({_tutorial.Step})");
        await Talk();
        Probe(_inventory.Count("bandage") > 0 && _tutorial.Step == TutorialStep.Dress, "la tenue n'est pas remise");
        string? own = _loadout.MainHand?.Id;
        foreach (WeaponResource weapon in Catalog.TrialWeapons)
        {
            _heroView.SnapTo(_weaponRack!.GlobalPosition + Vector3.Back * 1.6f);
            RefreshOffer();
            Probe(_offer?.Targets.Contains(_weaponRack) == true, "le râtelier ne propose rien");
            _offer?.Open();
            Probe(_choiceMenu.IsOpen, "le râtelier ne s'ouvre pas");
            _choiceMenu.Close();
            TryWeapon(weapon);
            Probe(_combat is not null && _loadout.MainHand?.Id == weapon.Id, $"{weapon.Id} ne s'essaie pas");
            Probe(CaptureSave().Hero.MainHand == own, "une sauvegarde pendant l'essai perdrait l'équipement");
            await PlayFight(30);
            Probe(_loadout.MainHand?.Id == own && !_loadout.Owned.Contains(weapon.Id), $"{weapon.Id} n'est pas rendue");
            Probe(_tutorial.Step == TutorialStep.Dress, $"l'essai de {weapon.Id} dérange la formation ({_tutorial.Step})");
        }

        foreach (ItemResource item in Catalog.StartingGear)
        {
            Probe(_outfit.Equip(item.Id, _inventory), $"impossible de porter {item.Id}");
        }

        Probe(_outfit.Attach("bandage"), "le bandage ne s'accroche pas à la ceinture");
        CheckDressed();
        await Talk();
        Probe(_tutorial.IsDone && _loadout.MainHand?.Id == "worn_sword", $"la formation ne se termine pas ({_tutorial.Step})");
        await ProbeFirstUses();
        ProbeFirstDays();
    }

    /// <summary>La formation revue se joue à part : rien ne s'écrit, et la vraie partie revient d'elle-même à la fin.</summary>
    private async Task ProbeReview()
    {
        Probe(!_saves.IsActive && !_saves.SaveNow(), "la formation revue pourrait écraser une partie");
        Probe(_tutorial.Step == TutorialStep.Meet && _led, "la formation revue ne commence pas au début");
        Log.Info("Sonde", "Formation revue, à part.");
        _tutorial = new Tutorial(TutorialStep.Graduate);
        StandByHilda();
        for (int i = 0; i < 900 && !_choiceMenu.IsOpen; i++)
        {
            await Frames(1);
        }

        Probe(_choiceMenu.IsOpen && _saves.IsReview, "Hilda ne rend pas sa partie au joueur");
        if (_probeFailures.Count > 0)
        {
            Game.Instance.Quit(1);
            return;
        }

        _choiceMenu.FindChildren("*", nameof(Button), true, false).OfType<Button>().First(b => b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>Hilda mène : on ne lui échappe pas, et le combat guidé se joue en ne faisant que ce que montre la flèche.</summary>
    private async Task ProbeGuidedFight()
    {
        _led = true;
        _heroView.SnapTo(_instructor!.GlobalPosition + (Vector3.Left * 26f));
        // Le monde finit peut-être de s'ouvrir.
        for (int i = 0; i < 900 && Flat2(_heroView.GlobalPosition - _instructor.GlobalPosition).Length() > 4f; i++)
        {
            await Frames(1);
        }

        Probe(Flat2(_heroView.GlobalPosition - _instructor.GlobalPosition).Length() < 4f, "on peut fuir la formation");
        _probeByHand = true;
        for (int i = 0; i < 60 && _combat is null; i++)
        {
            await Frames(1);
        }

        _probeByHand = false;
        Probe(_combat?.Lesson is not null, "le combat guidé ne s'ouvre pas de lui-même");
        if (_combat is not { Lesson: { } lesson } fight)
        {
            return;
        }

        // Hilda ne mène plus : sinon elle enchaîne aussitôt sur la suite, parfois avant que la sonde ait regardé.
        _led = false;
        var seen = new List<LessonStep>();
        bool held = true, pointed = true;
        ulong limit = Time.GetTicksMsec() + 60000;
        fight.AnimationSpeed = 4;
        while (_combat is not null && Time.GetTicksMsec() < limit)
        {
            await Frames(2);
            LessonStep step = lesson.Step;
            if (seen.LastOrDefault() != step || seen.Count == 0)
            {
                seen.Add(step);
                pointed &= step is LessonStep.Watch or LessonStep.Press or LessonStep.Parry or LessonStep.Finish || fight.Guide?.Points == true;
                held &= step is not (LessonStep.Place or LessonStep.Walk or LessonStep.Strike or LessonStep.Guard) || fight.LessonRefuses();
            }

            fight.DoLesson();
        }

        Probe(_combat is null, $"le combat guidé ne finit pas ({lesson.Tries} coups reçus ; {string.Join(", ", seen)})");
        Probe(new[] { LessonStep.Place, LessonStep.Ready, LessonStep.Walk, LessonStep.Strike, LessonStep.Guard, LessonStep.Validate, LessonStep.Watch, LessonStep.Parry }.All(seen.Contains), $"le combat guidé saute un geste ({string.Join(", ", seen)})");
        Probe(pointed, "le combat guidé ne montre pas où cliquer");
        Probe(held, "le tour se valide avant que le geste soit fait");
    }

    /// <summary>Métiers, pêche et quêtes : une phrase la première fois, plus jamais ensuite, et la sauvegarde s'en souvient.</summary>
    private async Task ProbeFirstUses()
    {
        _lessons = new LessonBook();
        string[] all = System.Enum.GetValues<Profession>().Select(p => $"trade_{p}").Append(LessonBook.Quest).Append(LessonBook.QuestReady).Append(LessonBook.Fishing).ToArray();
        Probe(all.All(l => LessonText(l) is { Length: < 130 }), "une leçon manque, ou est trop longue");
        TeachTrade(Profession.Miner);
        TeachTrade(Profession.Miner);
        await Frames(3);
        Probe(_voice.Text.Length > 0, "la leçon du métier ne s'affiche pas");
        Probe(CaptureSave().Hero.Lessons is [string only] && only == "trade_Miner", "la sauvegarde oublie les leçons données");
        _voice.Hush();
        await Frames(3);
        Probe(_voice.Text.Length == 0, "une leçon se répète");
        _lessons = new LessonBook(all);
    }

    /// <summary>Les premiers jours, d'un bout à l'autre : chaque pas s'affiche, se raconte à la bonne personne et mène au suivant.</summary>
    private void ProbeFirstDays()
    {
        foreach (FirstDayResource day in Catalog.FirstDays)
        {
            Probe(FirstStep == day && !_firstDays.IsReady, $"premiers jours : on attendait « {day.Id} »");
            Probe(_objective.Visible && !_objective.Text.Contains('{'), $"premiers jours : l'objectif de « {day.Id} » ne s'affiche pas ({_objective.Text})");
            Probe(day.Person == HildaId || Villagers.Any(v => v.Data.Id == day.Person), $"premiers jours : {day.Person} n'habite pas le hameau");
            Probe(FirstDayTalk(day.Person) is null, $"premiers jours : « {day.Id} » se raconte avant d'être fait");
            FirstTime(day.Deed);
            Probe(_firstDays.IsReady && FirstDayPlace() is not null, $"premiers jours : « {day.Id} » n'a pas compté");
            Probe((day.Person == HildaId ? _instructorMark is not null : _firstDayMark is not null), $"premiers jours : pas de signe au-dessus de {day.Person}");
            Probe(CaptureSave().Hero is { } saved && saved.FirstDay == day.Id && saved.FirstDeeds?.Contains(day.Deed) == true, "premiers jours : la sauvegarde les oublie");
            Probe(FirstDayTalk(day.Person) is { } said && !said.Contains('{'), $"premiers jours : {day.Person} n'a rien à dire");
        }

        Probe(FirstStep is null && _firstDayMark is null, "premiers jours : ils ne finissent pas");
        Probe(_loadout.Owned.Contains("crude_bow"), "premiers jours : l'arc de Hilda n'est pas donné");
    }

    /// <summary>La vie de la salle : on converse, le barde fait la musique, les serveuses vont et viennent des cuisines.</summary>
    private async Task ProbeTavernLife(TavernView hall)
    {
        foreach (TalkMove move in Enum.GetValues<TalkMove>())
        {
            Probe(Mathf.Abs(hall.Crowd.ClipSeconds(move) - (float)TableTalk.Seconds[move]) < 0.1f, $"geste {move} : {hall.Crowd.ClipSeconds(move):0.0} s d'animation pour {TableTalk.Seconds[move]:0.0} s prévues");
        }

        Probe(hall.Bard.IsPlaying && hall.Repertoire.Count > 1, "le barde ne joue pas");
        Probe(hall.Bard.SoundAt.DistanceTo(hall.PlacePosition("stage")) < 1.5f, "la musique ne vient pas de l'estrade");
        Probe(hall.Staff.Waitresses > 1 && hall.Staff.InKitchen == hall.Staff.Waitresses, "les serveuses n'attendent pas en cuisine");
        Probe(PeopleIn(hall).All(p => Villagers.First(v => v.Data.Id == p.Id).Data.Post.StartsWith("kitchen_", StringComparison.Ordinal) == false), "on parle aux serveuses à travers le mur");
        await ToSignal(GetTree().CreateTimer(9.0), SceneTreeTimer.SignalName.Timeout);
        Probe(hall.Crowd.ScenesPlayed.Values.Sum() >= 3, "les tables ne conversent pas");
        Probe(hall.Crowd.Turned > 0, "personne ne se tourne vers celui qui parle");
        Probe(hall.Staff.InKitchen < hall.Staff.Waitresses, "aucune serveuse ne sort des cuisines");
        hall.Bard.EndPiece();
        await Frames(4);
        Probe(!hall.Bard.IsPlaying, "le barde ne reprend jamais son souffle");
    }

    /// <summary>La taverne du village : ses habitués, son décor, ses gestes, son escalier, et une bagarre jusqu'à la tournée.</summary>
    private async Task ProbeTavern()
    {
        LeaveRoom();
        ArriveIn(Tavern);
        if (Tavern is null || _room != Tavern || Hall is null)
        {
            Probe(false, "on n'entre pas dans la taverne du village");
            return;
        }

        TavernView tavern = Tavern;
        await Frames(4);
        Probe(!InGuild && TavernView.Holds(_heroView.GlobalPosition) && tavern.InRoom(_heroView.GlobalPosition), "le héros n'est pas dans la taverne");
        foreach (string place in new[] { "door", "guest_1", "guest_2", "bar_gate", "kitchen_door", "stairs" })
        {
            Probe(tavern.Navigator.FindPath(tavern.Flat(_heroView.GlobalPosition), tavern.Flat(tavern.PlacePosition(place))) is not null, $"lieu de la taverne inaccessible : {place}");
        }

        foreach (TavernView room in Taverns)
        {
            Probe(room.Decor.Count >= 12, $"{room.Name} : décor trop maigre ({room.Decor.Count})");
        }

        Probe(!tavern.Decor.Values.OrderBy(d => d).SequenceEqual(Hall.Decor.Values.OrderBy(d => d)), "la taverne et le hall ont le même décor");
        Probe(tavern.Staff.Waitresses == 2 && Hall.Staff.Waitresses > 1, "une salle manque de serveuses");
        Vector3 top = tavern.PlacePosition("stairs_top");
        Probe(tavern.FloorAt(top) > tavern.GlobalPosition.Y + 3f && tavern.FloorAt(tavern.PlacePosition("door")) < tavern.GlobalPosition.Y + 0.01f, "l'escalier des chambres ne monte pas");

        tavern.Crowd.Clear();
        tavern.Crowd.Enter(HallTime, 12);
        Probe(tavern.Crowd.Locals > tavern.Crowd.Count / 2, $"à midi, peu de gens du pays ({tavern.Crowd.Locals} sur {tavern.Crowd.Count})");
        // Une soirée peut être creuse : on en compte trois.
        int regulars = 0;
        for (int evening = 0; evening < 3; evening++)
        {
            tavern.Crowd.Clear();
            tavern.Crowd.Enter(HallTime, 21);
            regulars += tavern.Crowd.Count - tavern.Crowd.Locals;
        }

        Probe(regulars >= 24, $"le soir, peu d'aventuriers ({regulars} en trois soirées)");
        Probe(tavern.Rack is { Count: > 0 }, "personne n'a déposé son arme au râtelier");

        foreach (TalkMove move in new[] { TalkMove.Drink, TalkMove.Eat, TalkMove.Pour, TalkMove.Sip, TalkMove.Polish })
        {
            (int doing, int holding) = tavern.Crowd.Demonstrate(move);
            Probe(doing > 0 && holding == doing, $"geste {move} : {holding} objets en main pour {doing} personnes");
        }

        foreach (TalkMove move in new[] { TalkMove.RollDice, TalkMove.Read, TalkMove.CountCoins, TalkMove.Listen })
        {
            Probe(tavern.Crowd.Demonstrate(move).Holding == 0, $"geste {move} : un objet reste en main");
        }

        // La bagarre, en accéléré : on laisse les conversations reprendre, puis quelqu'un bouscule son voisin.
        Engine.TimeScale = 4;
        var wrong = new HashSet<string>();
        await Watch(6, () => false);
        Probe(tavern.Crowd.Provoke(), "personne ne peut se battre");
        Vector3 bar = tavern.PlacePosition("bar");
        UnitView? keeper = Villagers.FirstOrDefault(v => v.Data.Post == "bar" && RoomOf(v.Current?.Place) == tavern)?.View;
        bool faced = false;
        bool helped = false;
        await Watch(200, () =>
        {
            IReadOnlyList<UnitView> two = tavern.Crowd.Fighters;
            faced |= two.Count == 2 && two[0].GlobalPosition.DistanceTo(two[1].GlobalPosition) < 1f;
            helped |= keeper is not null && keeper.GlobalPosition.DistanceTo(bar) > 2f;
            return !tavern.Crowd.IsBrawling;
        });
        Probe(faced, "les bagarreurs ne se font pas face");
        Probe(helped, "le tenancier ne vient pas les séparer");
        Probe(tavern.Crowd.RoundsOffered == 1, $"la bagarre ne finit pas par une tournée générale ({tavern.Crowd.BrawlState})");
        await Watch(20, () => keeper is null || keeper.GlobalPosition.DistanceTo(bar) < 0.6f);
        Probe(keeper is not null && keeper.GlobalPosition.DistanceTo(bar) < 0.6f, "le tenancier ne retourne pas à son comptoir");
        Probe(wrong.Count == 0, $"gestes sans l'objet qu'il faut : {string.Join(" ; ", wrong.Take(4))}");
        Engine.TimeScale = 1;

        LeaveRoom();
        await Frames(4);
        Probe(!Indoors && InHamlet && _heroView.GlobalPosition.DistanceTo(Hamlet!.PlacePosition("tavern_door", 0)) < 1.5f, "on ne ressort pas devant la taverne");
        LeaveHamlet();

        // Attend (secondes de jeu) en surveillant que chaque geste va avec ce qui est posé devant celui qui le fait.
        async Task Watch(double seconds, Func<bool> over)
        {
            double until = _time + seconds;
            while (_time < until && !over())
            {
                wrong.UnionWith(tavern.Crowd.Mismatches());
                await Frames(1);
            }
        }
    }

    /// <summary>Le hall : on y arrive, il vit, on arrache une quête, d'autres se servent, on ressort.</summary>
    private async Task ProbeHall()
    {
        // La conversation finie, Hilda y mène toute seule la nouvelle recrue.
        ulong limit = Time.GetTicksMsec() + 8000;
        while ((!InGuild || _changingRoom) && Time.GetTicksMsec() < limit)
        {
            await Frames(2);
        }

        if (Hall is null || !InGuild)
        {
            Probe(false, "Hilda ne mène pas la recrue au hall");
            return;
        }

        await Frames(4);
        Probe(TavernView.Holds(_heroView.GlobalPosition), "le héros n'est pas dans la salle");
        Probe(Hall.Crowd.Count > 0, "le hall est vide");
        foreach (string place in new[] { "door", "board_1", "board_2", "board_3", "board_4", "guest_1", "guest_2", "kitchen_door", "browse_1", "browse_2", "browse_3" })
        {
            Probe(Hall.Navigator.FindPath(Hall.Flat(_heroView.GlobalPosition), Hall.Flat(Hall.PlacePosition(place))) is not null, $"lieu du hall inaccessible : {place}");
        }

        await ProbeTavernLife(Hall);
        var ranks = Board.Papers.OfType<string>().Select(id => _guild.Quests.First(q => q.Id == id).MinRank).ToList();
        Probe(ranks.Any(r => QuestBoard.IsNear(_guild.Rank, r)) && ranks.Any(r => !QuestBoard.IsNear(_guild.Rank, r)), "le tableau ne mêle pas les rangs");
        OpenBoard();
        await Frames(3);
        Probe(MenuOpen && Hall.Board.Papers.Count == ranks.Count, "le tableau ne montre pas ses papiers");
        QuestBoardView view = Hall.Board;
        Probe(view.GetNodeOrNull<Control>("Words/Rank") is { Visible: true }, "le tableau ne rappelle pas le rang du héros");
        int far = view.Papers.First(p => !p.Value.Text.Doable).Key;
        view.TakePaper(far);
        Probe(view.Papers.ContainsKey(far) && !_guild.ActiveQuests.Any(), "une quête hors de portée a été prise");
        // Une enquête ne se compte pas : on en prend une autre pour suivre son papier jusqu’au bout.
        KeyValuePair<int, BoardPaper> near = view.Papers.First(p => p.Value.Text.Doable && _guild.Quests.First(q => q.Id == p.Value.Text.Id).Kind != QuestKind.Inquiry);
        string taken = near.Value.Text.Id;
        view.TakePaper(near.Key);
        Probe(_guild.ActiveQuests.Any(q => q.Id == taken) && Board.Papers[near.Key] is null, "le papier arraché ne donne pas la quête");
        int before = view.Papers.Count;
        OtherTakesPaper();
        Probe(view.Papers.Count == before - 1, "personne d'autre ne prend de quête");
        Probe(CaptureSave().World.Villages[Village!.Id].Board?.Papers.Count(p => p is not null) == view.Papers.Count, "le tableau n'est pas sauvegardé");
        await ToSignal(GetTree().CreateTimer(3.4), SceneTreeTimer.SignalName.Timeout);
        // Le hall vit pendant l'attente : un client peut aussi se servir. Un bout déchiré par papier parti, ni plus ni moins.
        int gone = ranks.Count - view.Papers.Count;
        Probe(gone >= 2 && view.Scraps == gone, "les bouts déchirés ne restent pas sous leur punaise");
        Probe(_fates.Away.Count == gone - 1 && CaptureSave().Guild.Fates?.Away.Count == gone - 1, "le groupe qui a pris un papier n'est pas parti");
        Probe(!view.IsBusy, "la main reste occupée après avoir arraché un papier");
        view.Close();
        Probe(!MenuOpen && _heroView.Visible, "on ne revient pas du tableau");
        Probe(_guild.StatusOf(_guild.Quests.First(q => q.Id == taken), _inventory, PlaySeconds) == QuestStatus.Active && _choiceMenu.IsOpen == false, "un papier arraché ne compte pas tout de suite");
        Probe(_tracking.Follows(taken) && _questPanel!.Lines.Any(l => l.Id == taken) && CompassMarks().Count(m => m.IsGoal) <= QuestTracking.Max + 1, "la quête prise n'est pas suivie");
        FollowQuest(taken);
        bool dropped = !_tracking.Follows(taken);
        FollowQuest(taken);
        Probe(dropped && _tracking.Follows(taken), "on ne choisit pas la quête suivie");
        Villager clerk = Villagers.First(v => v.Data.Post == "desk");
        QuestDefinition paper = _guild.Quests.First(q => q.Id == taken);
        OpenCounter(clerk);
        Probe(MenuOpen && CounterChoices(clerk).Any(c => c.Page == AdvicePage && c.Label == paper.Title.ToUpperInvariant()), "le comptoir ne donne pas de conseil");
        Probe(AdviceFor(paper).Length > 20, "la réceptionniste n'a pas de conseil");
        Probe(_counterView?.Current == true, "on ne voit pas la réceptionniste pendant la conversation");
        _choiceMenu.Close();
        await Frames(2);
        Probe(Camera.Current && _heroView.Visible && Hud.Visible, "la vue ne revient pas après le comptoir");
        // Commencée, puis laissée : le papier en garde la trace.
        if (paper.Kind == QuestKind.Gather)
        {
            _inventory.Add(paper.TargetId, 1);
        }
        else
        {
            _guild.Record(paper.Kind, paper.TargetId);
        }

        WithdrawQuest(taken);
        Probe(Board.Papers[near.Key] == taken, "le papier rendu ne retourne pas à sa punaise");
        foreach (QuestResource quest in _settlements.SelectMany(s => s.Data.Quests))
        {
            Probe(quest.Advice.Length > 0, $"quête sans conseil : {quest.Id}");
        }

        Probe(!_guild.ActiveQuests.Any() && Board.Papers.Contains(taken), "une quête abandonnée ne retourne pas au tableau");
        Probe(ReadPaper(taken) is { Note.Length: > 0, OldReward.Length: > 0 }, "un papier rendu ne porte ni mot ni nouvelle prime");
        LeaveRoom();
        await Frames(4);
        Probe(!Indoors && !TavernView.Holds(_heroView.GlobalPosition) && InHamlet, "on ne ressort pas du hall");
        // Les sondes suivantes se passent dehors, loin des murs.
        _heroView.SnapTo(_instructor!.GlobalPosition + (Vector3.Back * 1.6f));
        LeaveHamlet();

        // Chaque écriture doit savoir écrire ce qu'on lui confie.
        foreach (QuestResource quest in _settlements.SelectMany(s => s.Data.Quests))
        {
            Font font = view.Handwriting[quest.Hand];
            string text = quest.Title + quest.Description + quest.Author + "—×,";
            string missing = string.Concat(text.Distinct().Where(c => !char.IsWhiteSpace(c) && !font.HasChar(c)));
            Probe(missing.Length == 0, $"{quest.Id} : l'écriture {quest.Hand} ne sait pas écrire « {missing} »");
        }
    }

    /// <summary>Où en est un combat, en une ligne : pour comprendre celui qui ne finit pas.</summary>
    private static string Situation(CombatSession session) => $"tour {session.Round}, à {session.Current} ; "
        + string.Join(" ; ", session.Combatants.Select(c => $"{c} en {c.Position}, {c.Hp} PV, main : {string.Join(", ", c.Cards.Hand.Select(h => h.Definition.Id))}"));

    /// <summary>Laisse l'IA jouer le combat en cours, en accéléré, jusqu'au retour au monde.</summary>
    private async Task PlayFight(int seconds)
    {
        if (_combat is { } fight)
        {
            fight.AnimationSpeed = 6;
        }

        ulong limit = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (_combat is not null && Time.GetTicksMsec() < limit)
        {
            await Frames(3);
        }

        Probe(_combat is null, $"le combat ne se termine pas en {seconds} secondes ({(_combat is { } stuck ? Situation(stuck.Session) : string.Empty)})");
    }

    /// <summary>La touche « combat rapide » gardée appuyée accélère ce que font les autres, sans toucher au réglage du joueur.</summary>
    private async Task ProbeRush()
    {
        static void Key(bool pressed) => Input.ParseInputEvent(new InputEventAction { Action = InputActions.CombatSpeed, Pressed = pressed });
        bool fast = Game.Instance.Settings.FastCombat;
        Key(true);
        bool rushed = false;
        ulong limit = Time.GetTicksMsec() + 15000;
        while (!rushed && _combat is not null && Time.GetTicksMsec() < limit)
        {
            await Frames(1);
            rushed = _combat?.Rushing == true;
        }

        Key(false);
        await Frames(2);
        Probe(rushed, "garder la touche n'accélère pas le combat");
        Probe(_combat?.Rushing != true, "le combat reste accéléré une fois la touche lâchée");
        Probe(Game.Instance.Settings.FastCombat == fast, "garder la touche change le réglage du joueur");
    }

    /// <summary>Le terrain d'essai de Hilda : de vrais combats, dont il ne reste rien.</summary>
    private async Task ProbePractice()
    {
        _bestiary.Meet("goblin_raider");
        string? held = _loadout.MainHand?.Id;
        (int xp, int copper) = (_progress.Xp, _purse.Copper);
        OpenPractice();
        Probe(_choiceMenu.IsOpen && PracticeFoes().Count > 0, "le terrain d'essai ne propose personne");
        _choiceMenu.Close();
        _practiceWeapon = Catalog.TrialWeapons[1];
        BeginPractice(new List<WorldMonster> { Extra(PracticeFoes()[0], _heroCell), Extra(PracticeFoes()[0], _heroCell) }, new FightPlan());
        Probe(_combat is not null && _loadout.MainHand?.Id == Catalog.TrialWeapons[1].Id && _loadout.BackMain?.Id == held, "l'arme prêtée ne va pas en main, ou la sienne dans le dos");
        await ProbeRush();
        await PlayFight(40);
        await Frames(3);
        _choiceMenu.Close();
        _practiceWeapon = null;
        BeginSeries();
        Probe(_combat is not null, "la série de vagues ne commence pas");
        await PlayFight(60);
        await Frames(3);
        _choiceMenu.Close();
        BeginSwapLesson();
        Probe(_combat is not null && _loadout.Back is not null, "la leçon des deux armes n'a qu'une arme");
        await PlayFight(30);
        await Frames(3);
        _choiceMenu.Close();
        Probe(_loadout.MainHand?.Id == held && _progress.Xp == xp && _purse.Copper == copper && _trialPlan is null && _ownLoadout is null, "le terrain d'essai laisse des traces");
        Probe(_monsters.All(m => m.View.IsInsideTree()), "le terrain d'essai dérange le monde");
    }

    /// <summary>Un bandit gagne, prend l'arme de rechange, revient avec, et la rend.</summary>
    private void ProbeFugitives()
    {
        // Un combat précédent a pu laisser filer du monde.
        _fugitives = new Fugitives();
        _loadout.Acquire("hunter_dagger");
        MonsterResource bandit = Species.First(s => s.Id == "marauder");
        WorldMonster winner = Extra(bandit, _heroCell);
        int owned = _loadout.Owned.Count;
        Probe(RobHero(new List<WorldMonster> { winner }) && _fugitives.All.Count == 1 && _robbed is not null, "le bandit vainqueur reste un inconnu");
        Fugitive man = _fugitives.All[0];
        Probe(man.WeaponId is not null && _loadout.Owned.Count == owned - 1, "il n'emporte rien");
        Probe(Facts().Any(f => f.Subject == man.Id && f.Text.Contains(man.Name) && !f.Text.Contains('{')), "personne ne parle de lui à la taverne");
        Probe(_saves is not null && CaptureSave().World.Fugitives.Count == 1, "il n'est pas sauvegardé");
        WorldMonster? back = BringBack(man, MeetingCell());
        Probe(back is not null && back.DisplayName == man.Name && back.Level == bandit.Level + man.Levels && back.View.GetNodeOrNull("Spoil") is not null, "il ne revient pas avec l'arme");
        Fell(man, back!);
        Probe(_loadout.Owned.Contains(man.WeaponId!) && _fugitives.All.Count == 0, "l'arme ne revient pas");
        _monsters.Remove(back!);
        back!.View.QueueFree();
        _robbed = null;
    }

    /// <summary>L'arc dégrossi, étape après étape, jusqu'au bon arc.</summary>
    private void ProbeStages()
    {
        IBagHost bag = this;
        foreach (WeaponResource first in Catalog.Weapons.Where(w => w.NextStage is not null && Catalog.Weapons.All(o => o.NextStage != w)).ToList())
        {
            _loadout.Acquire(first.Id);
            WeaponResource weapon = first;
            while (weapon.NextStage is { } next)
            {
                Probe(!bag.CanImprove(weapon.Id) && bag.Improve(weapon.Id) is null && bag.StageText(weapon.Id).Contains(next.Name), $"{weapon.Id} s'améliore sans rien");
                Enumerable.Range(0, weapon.StageUses).ToList().ForEach(_ => _upkeep.Handle(weapon.Id));
                weapon.StageNeeds.ToList().ForEach(n => _inventory.Add(n.Key, n.Value));
                Probe(bag.Improve(weapon.Id) is not null && _loadout.Owned.Contains(next.Id) && !_loadout.Owned.Contains(weapon.Id), $"{weapon.Id} ne devient pas {next.Id}");
                Probe(next.Look?.Model is not null && next.Icon is not null && next.Durability > weapon.Durability && next.CritChance > weapon.CritChance, $"{next.Id} ne vaut pas mieux que {weapon.Id}");
                weapon = next;
            }

            _loadout.Remove(weapon.Id);
        }
    }

    private void ProbeTrade()
    {
        IVillageHost host = this;
        Purse purse = _purse;
        purse.Earn(500);
        int gold = purse.Copper;
        Probe(host.Store.Items.Count("bandage") > 0, "l'étal du marchand est vide");
        Probe(host.Store.Buy(_inventory, purse, "bandage", 6) && purse.Copper == gold - 6, "l'achat échoue");
        Probe(host.Store.Sell(_inventory, purse, "bandage", 1, 2) == 2, "la vente échoue");
        ProbeTraders();
        ProbeTrades();
        ProbePiles();
        _villageMenu.Open(this, WorkshopTab);
        RecipeResource recipe = Catalog.Recipes.First(r => !r.IsWeapon && !r.Secret && r.MinLevel == 1);
        foreach ((string id, int count) in recipe.Ingredients)
        {
            _inventory.Add(id, count);
        }

        ProbeForge();
        ProbeSecondWeapon();
        int before = _inventory.Count(recipe.ResultId);
        Probe(Craft(recipe) is not null && _inventory.Count(recipe.ResultId) > before, $"la recette {recipe.Id} échoue");
        _villageMenu.Close();
    }

    /// <summary>
    /// Chez chacun, ses marchandises et rien d'autre ; ensemble, tout l'étal du village ; la nuit, presque personne ;
    /// et un clic achète, vend ou se reprend.
    /// </summary>
    private void ProbeTraders()
    {
        foreach (Settlement town in _settlements)
        {
            List<Trader> traders = Traders(town);
            foreach (string good in town.Data.Stock.Select(i => i.Id).Concat(town.Data.WeaponStock.Select(w => WeaponGood(w.Id))))
            {
                Probe(traders.Any(t => t.Carries(good, traders)), $"{town.Data.Name} : personne ne vend {good}");
            }

            foreach (VillagerResource data in town.Data.Villagers.Where(v => v.IsTrader))
            {
                ScheduleEntry[] day = data.ToSchedule();
                Probe(Enumerable.Range(0, 24).Any(h => data.ToTrader().Serves(Routine.Current(day, h))), $"{data.Name} ne travaille jamais");
                Probe(data.WorkPlaces().All(p => day.Any(e => e.Place == p)), $"{data.Name} travaille dans un lieu où il ne va pas");
                Probe(data.Wares.All(w => w.StartsWith("w:", System.StringComparison.Ordinal) ? _weaponsById.ContainsKey(w[2..]) : _itemsById.ContainsKey(w)), $"{data.Name} vend un objet inconnu");
                Probe(data.Post.Length > 0 || !data.ToTrader().Serves(Routine.Current(day, 3)), $"{data.Name} tient boutique à 3 h du matin");
            }
        }

        VillagerResource keeper = Village!.Villagers.First(v => v.SellsEverythingElse);
        _villageMenu.Open(this, MerchantTab, keeper);
        int copper = _purse.Copper, had = _inventory.Count("travel_ration");
        Probe(_villageMenu.TryClick("buy:travel_ration", sells: false, many: false) && _inventory.Count("travel_ration") == had + 1 && _purse.Copper < copper, "un clic sur l'étal n'achète pas");
        _inventory.Add("travel_ration", 3);
        had += 3;
        Probe(_villageMenu.TryClick("sell:travel_ration", sells: true, many: false) && _inventory.Count("travel_ration") == had + 1, "une pile se vend sans demander combien");
        Probe(_villageMenu.Answer(1) && _inventory.Count("travel_ration") == had, "Alt + clic dans le sac ne vend pas");
        int after = _purse.Copper;
        Probe(Store.Undo(_inventory, _purse, Market) && _inventory.Count("travel_ration") == had + 1 && _purse.Copper < after, "la dernière vente ne se reprend pas");
        Probe(_villageMenu.TryClick("sell:travel_ration", sells: false, many: false) && _inventory.Count("travel_ration") == had + 1, "un simple clic dans le sac vend l'objet");
        _villageMenu.Close();
    }

    /// <summary>Retours du 29/12 : les fenêtres gardent leur taille, le double clic habille, le surpoids se voit.</summary>
    private async Task ProbeWindows()
    {
        string clothes = _itemsById.Keys.First(i => _outfit.CanWear(i) && !_outfit.Worn.Values.Contains(i));
        _inventory.Add(clothes, 1);
        _inventory.Add("vital_herb", 1);
        _inventory.Add("wolf_pelt", 1);
        _villageMenu.Open(this, MerchantTab, Village!.Villagers.First(v => v.SellsEverythingElse));
        await Frames(3);
        Vector2 size = _villageMenu.WindowSize;
        foreach (string id in _itemsById.Keys.Where((_, i) => i % 9 == 0).Concat(new[] { "vital_herb", "wolf_pelt" }))
        {
            _villageMenu.PointAt((_inventory.Count(id) > 0 ? "sell:" : "buy:") + id);
            await Frames(1);
            Probe(_villageMenu.WindowSize == size, $"la fenêtre du marchand change de taille sur {id} ({_villageMenu.WindowSize} au lieu de {size})");
        }

        // Toute la camelote part d'un coup, et rien d'autre.
        int kept = _inventory.Count("wolf_pelt"), purse = _purse.Copper;
        string[] junk = _itemsById.Values.Where(i => i.IsJunk).Select(i => i.Id).ToArray();
        junk.ToList().ForEach(id => _inventory.Add(id, 2));
        int paid = _villageMenu.SellJunk();
        Probe(junk.Length == 11 && paid > 0 && _purse.Copper == purse + paid && junk.All(id => _inventory.Count(id) == 0) && _inventory.Count("wolf_pelt") == kept, $"la camelote ne se vend pas d'un coup ({paid} cuivre, bourse {purse} → {_purse.Copper}, reste {string.Join(", ", junk.Where(id => _inventory.Count(id) > 0))}, peaux {kept} → {_inventory.Count("wolf_pelt")})");
        _villageMenu.Close();
        _inventory.Add("vital_herb", 12);
        _bagMenu.Open(this);
        await Frames(3);
        size = _bagMenu.WindowSize;
        _bagMenu.Pick("vital_herb", split: true);
        await Frames(2);
        Probe(_bagMenu.QuestionFits && _bagMenu.WindowSize == size, "« combien ? » déborde du sac");
        _bagMenu.Answer(1);
        _bagMenu.Stack();
        foreach (string id in _inventory.Items.Keys.ToList())
        {
            _bagMenu.PointAt($"item:{ItemText.PileKey(id, 0)}");
            await Frames(1);
            Probe(_bagMenu.WindowSize == size, $"la fenêtre du sac change de taille sur {id}");
        }

        _bagMenu.Quick($"item:{ItemText.PileKey(clothes, _bagLayout.Piles(_inventory).ToList().FindIndex(p => p.ItemId == clothes))}");
        Probe(_outfit.Worn.Values.Contains(clothes), $"le double clic ne fait pas porter {clothes}");
        Input.ParseInputEvent(new InputEventAction { Action = InputActions.Cancel, Pressed = true });
        Input.FlushBufferedEvents();
        Hud.UpdateBurden(SackCapacity * 1.1, SackCapacity);
        Probe(Hud.ShowsBurden, "le surpoids ne se voit pas");
        Hud.UpdateBurden(SackCapacity, SackCapacity);
        Probe(!Hud.ShowsBurden, "le surpoids s'affiche sans raison");
    }

    /// <summary>Le sac se coupe, se réunit et se range sans jamais rien perdre.</summary>
    private void ProbePiles()
    {
        _inventory.Add("vital_herb", 9);
        _bagMenu.Open(this);
        int herbs = _inventory.Count("vital_herb");
        int Piles() => _bagLayout.Piles(_inventory).Count(p => p.ItemId == "vital_herb");
        _bagMenu.Pick("vital_herb", split: true);
        Probe(_bagMenu.Answer(4) && Piles() == 2, "une pile ne se sépare pas");
        _bagMenu.Sort();
        Probe(Piles() == 2 && _bagLayout.Piles(_inventory).Select(p => ItemText.SortKind(_itemsById[p.ItemId])).ToList() is var kinds && kinds.SequenceEqual(kinds.Order()), "le sac n'est pas rangé par type");
        _bagMenu.Stack();
        Probe(Piles() == 1 && _inventory.Count("vital_herb") == herbs, "les piles ne se réunissent pas");
        Input.ParseInputEvent(new InputEventAction { Action = InputActions.Cancel, Pressed = true });
        Input.FlushBufferedEvents();
        Probe(!_bagMenu.IsOpen, "le sac ne se ferme pas après un rangement");
    }

    /// <summary>Chaque métier a de quoi s'occuper : du travail dès le début, un maître à rencontrer, et du nouveau à chaque niveau.</summary>
    private void ProbeTrades()
    {
        foreach (IGrouping<Profession, RecipeResource> trade in Catalog.Recipes.GroupBy(r => r.Profession))
        {
            string name = ItemText.Profession(trade.Key);
            for (int level = 1; level <= 5; level++)
            {
                Probe(trade.Any(r => r.MinLevel == level || r.MeritLevel == level), $"{name} : rien de neuf au niveau {level}");
            }

            MasterTrialResource? trial = Catalog.Trials.FirstOrDefault(t => t.Profession == trade.Key);
            Probe(trial is not null && _settlements.Any(s => s.Data.Villagers.Any(v => v.Teaches.Contains(trade.Key))), $"{name} : aucun maître à rencontrer");
            if (trial is null)
            {
                continue;
            }

            Probe(trial.ChoreItems.Length == trial.ChoreCounts.Length && trial.ChoreItems.Length > 0 && trial.ChoreItems.All(_itemsById.ContainsKey) && trial.Thanks.Length > 0, $"{name} : coups de main mal décrits");
            Probe(trade.Count(r => r.MinLevel <= trial.MinLevel && !r.NeedsMaster && !r.Secret) >= 1, $"{name} : rien à pratiquer avant d'avoir un maître");

            // Combien de pièces pour passer chaque niveau, en faisant toujours la meilleure ?
            for (int level = 1; level <= 5; level++)
            {
                int gap = Crafts.LevelThresholds[level - 1] - (level > 1 ? Crafts.LevelThresholds[level - 2] : 0);
                int best = trade.Where(r => r.MinLevel <= level && !r.Secret).Max(r => r.Xp);
                Probe(gap / best <= 12, $"{name} : {gap / best} pièces pour quitter le niveau {level}, c'est trop");
            }
        }

        foreach (RecipeResource recipe in Catalog.Recipes)
        {
            Probe(recipe.Ingredients.Keys.All(_itemsById.ContainsKey) && (recipe.IsWeapon ? _weaponsById.ContainsKey(recipe.ResultId) : _itemsById.ContainsKey(recipe.ResultId)), $"recette {recipe.Id} : objet inconnu");
            if (!recipe.IsWeapon)
            {
                // Un savoir-faire se paie, et les cours baissent à chaque vente : on veut seulement éviter la planche à billets.
                int spent = recipe.Ingredients.Sum(i => MerchantStore.PriceOf(_itemsById[i.Key].BuyPrice, _itemsById[i.Key].Price) * i.Value);
                Probe(_itemsById[recipe.ResultId].Price * recipe.Count * Trader.ExpertBonus <= spent * 4, $"recette {recipe.Id} : on s'enrichit trop vite en achetant tout à l'étal");
            }
        }

        // Le coup de main du jour : une fois, pas deux.
        MasterTrial cook = Catalog.Trials.First(t => t.Profession == Profession.Cook).ToTrial();
        int day = DayClock.Day(PlaySeconds);
        (string item, int count) = cook.ChoreOf(day)!.Value;
        _inventory.Add(item, count * 2);
        int xp = _crafts.Xp(Profession.Cook);
        Probe(HelpMaster(Catalog.Trials.First(t => t.Profession == Profession.Cook), cook, day, (item, count)).Length > 0 && _crafts.Xp(Profession.Cook) > xp && !_crafts.CanHelp(cook, day), "le coup de main ne compte pas, ou compte deux fois");
    }

    /// <summary>La forge : du travail à froid d'abord, puis le maître, puis le feu.</summary>
    private void ProbeForge()
    {
        RecipeResource Find(string id) => Catalog.Recipes.First(r => r.Id == id);
        MasterTrialResource trial = Catalog.Trials.First(t => t.Profession == Profession.Blacksmith);
        Probe(Catalog.Recipes.Any(r => r.Profession == Profession.Blacksmith && r.MinLevel == 1 && !r.NeedsMaster && r.Station == CraftStation.Anywhere), "rien à forger à froid pour débuter");
        Probe(Catalog.Recipes.Where(r => r.IsWeapon && r.Ingredients.ContainsKey("iron_ingot")).All(r => r.NeedsMaster && r.Station == CraftStation.Workshop), "une arme de fer se forge sans forge");
        _inventory.Add("iron_ore", 2);
        Probe(_crafts.Check(Find("iron_ingot").ToRecipe(), _inventory, CraftStation.Workshop) == CraftStatus.NeedsMaster, "la forge est ouverte sans l'accord du maître");
        for (int i = 0; i < 3; i++)
        {
            _inventory.Add("flat_stone", 2);
            _inventory.Add("bent_blade", 1);
            Probe(Craft(Find("whetstone")) is not null && Craft(Find("mended_blade")) is not null, "le travail à froid échoue");
        }

        Probe(Join(trial) is { Length: > 0 }, "le maître refuse une lame redressée");
        Probe(Craft(Find("iron_ingot")) is not null, "l'élève du maître ne peut pas fondre un lingot");
        Probe(new Crafts(_crafts.Capture(), _crafts.Learned).IsAdmitted(Profession.Blacksmith), "l'accord du maître se perd à la sauvegarde");
    }

    /// <summary>L'aide d'un groupe : refusée, elle ne vient pas ; sans réponse, elle vient. Puis l'écran de mort.</summary>
    private async Task ProbeHelp()
    {
        _deathScreen.Close();
        _awaitingReturn = false;
        _heroHp = MaxHeroHp;
        _stamina.RestFully();
        _helpChanceOverride = 100;
        _probeByHand = true;
        for (int round = 0; round < 2; round++)
        {
            bool accept = round == 1;
            await ToSignal(GetTree().CreateTimer(1.6), SceneTreeTimer.SignalName.Timeout);
            WorldMonster? foe = _monsters.FirstOrDefault(m => !m.Busy && m.Data.Id != "training_dummy" && !InCampZone(m.Cell) && CellBeside(m) is not null);
            WorldParty? party = _parties.FirstOrDefault(p => !p.Busy && p.Members.Count > 0);
            if (foe is null || party is null)
            {
                Probe(false, "ni monstre ni groupe pour essayer l'entraide");
                return;
            }

            _heroCell = CellBeside(foe)!.Value;
            party.Cell = _heroCell;
            party.Members.ForEach(m => m.Hp = m.Data.MaxHp);
            Probe(TryEngage(heroHasInitiative: true, foe), "le combat ne s'engage pas (entraide)");
            if (_combat is not { } combat)
            {
                return;
            }

            for (int i = 0; i < 600 && !combat.HasOffer; i++)
            {
                await Frames(1);
            }

            Probe(combat.HasOffer, "le groupe voisin ne propose rien");
            if (!accept)
            {
                combat.AnswerOffer(false);
            }

            // Sans réponse, le lancement vaut acceptation.
            combat.SkipPreparation();
            await Frames(2);
            int allies = combat.Session.Combatants.Count(c => c.Team == Team.Players) - 1;
            Probe(accept ? allies == party.Members.Count : allies == 0, $"renfort {(accept ? "accepté" : "refusé")} : {allies} allié(s)");
            Combatant hero = combat.Session.Combatants.First(c => c.Ai is null);
            combat.Session.DealDamage(combat.Session.Combatants.First(c => c.Team == Team.Monsters), hero, 9999, ignoresBlock: true);
            combat.Wake();
            for (int i = 0; i < 900 && (_combat is not null || !_awaitingReturn); i++)
            {
                await Frames(1);
            }

            Probe(_combat is null && _deathScreen.IsOpen, "l'écran de mort ne suit pas la défaite");
            WakeUp(DeathReturn.Options(_purse.Copper, _progress.Level, 0, healerHelps: true)[0], _heroCell);
            _deathScreen.Close();
            _heroHp = MaxHeroHp;
            _engageAllowedAt = 0;
        }

        _helpChanceOverride = null;
        _probeByHand = false;
    }

    /// <summary>La file se réordonne à la souris et au clavier, et le deck se relit en plein tour.</summary>
    private async Task ProbeQueue(Combat.CombatController combat)
    {
        ulong patience = Time.GetTicksMsec() + 15000;
        while ((!combat.IsComposing || _deathScreen.Visible) && Time.GetTicksMsec() < patience)
        {
            await Frames(1);
        }

        if (combat.ComposeTrial() is not { } trial || trial.Actions.Count < 2)
        {
            Probe(false, "pas assez d'actions dans la file pour en changer l'ordre");
            return;
        }

        // La dernière action, saisie et lâchée devant la première. Un ordre impossible doit laisser la file telle quelle.
        int last = trial.Actions.Count - 1;
        // La main remonte au début du tour : on attend que les tuiles soient en place pour les viser.
        await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);
        Vector2 from = Hud.PlanTiles[last].GetGlobalRect().GetCenter();
        Vector2 to = Hud.PlanTiles[0].GetGlobalRect().Position + new Vector2(4f, 20f);
        Mouse(from, down: true);
        for (int i = 1; i <= 6; i++)
        {
            Glide(from.Lerp(to, i / 6f), (to - from) / 6f);
            await Frames(1);
        }

        Mouse(to, down: false);
        await Frames(2);
        bool dragged = trial.Reorder(last, 0) is null;
        Probe(SameQueue(), $"glisser une action {(dragged ? "ne change pas" : "abîme")} la file ({string.Join(" › ", combat.Queued.Select(Label))} au lieu de {string.Join(" › ", trial.Actions.Select(Label))})");

        // Maj + 2 : la deuxième passe devant.
        GetViewport().PushInput(new InputEventKey { PhysicalKeycode = Key.Key2, Keycode = Key.Key2, ShiftPressed = true, Pressed = true });
        await Frames(2);
        bool swapped = trial.Reorder(1, 0) is null;
        Probe(SameQueue(), "Maj + 2 ne fait pas passer la deuxième action devant");
        Probe(dragged || swapped, "aucun changement d'ordre n'était possible : rien n'est prouvé");

        combat.OpenDeck();
        await Frames(2);
        Probe(combat.DeckOpen && ComboLines(_loadout, _progress.Deck).Count > 0, "le deck ne s'ouvre pas en combat, ou sans enchaînement");
        GetViewport().PushInput(new InputEventAction { Action = InputActions.Cancel, Pressed = true });
        await Frames(2);
        Probe(!combat.DeckOpen && combat.Queued.Count == trial.Actions.Count, "Échap ne referme pas que le deck");
        // L'arme du dos passe par la file comme le reste, et on y renonce en appuyant encore.
        if (combat.Session.Combatants.FirstOrDefault(c => c.Reserve is not null && c.Ai is null) is not null)
        {
            int queued = combat.Queued.Count;
            combat.ClearQueue();
            GetViewport().PushInput(new InputEventKey { PhysicalKeycode = Key.R, Keycode = Key.R, Pressed = true });
            await Frames(2);
            Probe(queued > 0 && combat.Queued is [PlannedSwap], "la touche ne prévoit pas le changement d'arme");
            GetViewport().PushInput(new InputEventKey { PhysicalKeycode = Key.R, Keycode = Key.R, Pressed = true });
            await Frames(2);
            Probe(combat.Queued.Count == 0, "la même touche n'y renonce pas");
            combat.ComposeTrial();
        }
        else
        {
            Probe(false, "le héros n'a rien dans le dos pour ce combat");
        }

        await ProbePadFight(combat);

        bool SameQueue() => combat.Queued.Select(Label).SequenceEqual(trial.Actions.Select(Label));
        static string Label(PlannedAction action) => action switch
        {
            PlannedMove move => move.Destination.ToString(),
            PlannedCard card => card.Card.Definition.Id,
            PlannedSwap => "arme",
            _ => "fuite",
        };
        void Mouse(Vector2 at, bool down) => GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Left : 0 }, inLocalCoords: true);
        void Glide(Vector2 at, Vector2 step) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = step, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
    }

    /// <summary>Un groupe attend de l'aide face à une bête ; le héros se tient à cette distance (m) d'eux.</summary>
    private PendingFight? StageFight(float distance)
    {
        WorldMonster? foe = _monsters.FirstOrDefault(m => !m.Busy && !m.IsMoving && m.Data.Id != "training_dummy" && !InCampZone(m.Cell) && !InVillage(m.Cell) && CellBeside(m) is not null);
        WorldParty? party = _parties.FirstOrDefault(p => !p.Busy && p.Members.Count > 0 && p.RemotePeer is null);
        if (foe is null || party is null)
        {
            return null;
        }

        party.Cell = CellBeside(foe)!.Value;
        foreach (PartyMember member in party.Members)
        {
            member.Hp = member.Data.MaxHp;
            member.View.SnapTo(Grid.OnGround(Grid.CellToWorld(party.Cell) + member.Offset));
        }

        // Le monde vit : un autre combat ouvert à côté répondrait à la place de celui-ci.
        foreach (PendingFight other in _pendingFights)
        {
            other.Party.Busy = false;
            other.Pack.ForEach(m => m.Busy = false);
        }

        _pendingFights.Clear();
        PreparePartyHunt(party, foe, PackOf(foe));
        PendingFight fight = _pendingFights[^1];
        Vector3 away = (Grid.CellToWorld(party.Cell) - Grid.CellToWorld(foe.Cell)) with { Y = 0f };
        _heroView.SnapTo(Grid.OnGround(fight.At + (away.Normalized() * distance)));
        _heroCell = Grid.WorldToCell(_heroView.GlobalPosition);
        RefreshFog(force: true);
        return fight;
    }

    /// <summary>Entrer dans le combat d'un groupe : l'icône dit vrai, la préparation est entière, les gains se partagent.</summary>
    private async Task ProbeJoin()
    {
        WearForTest("hunting_bow", "worn_sword");
        _heroHp = MaxHeroHp;
        _stamina.RestFully();
        _engageAllowedAt = double.MaxValue;
        if (StageFight(6f) is not { } fight)
        {
            Probe(false, "ni monstre ni groupe pour rejoindre un combat");
            return;
        }

        Vector3 near = _heroView.GlobalPosition;
        string name = fight.Party.Data.Name;
        int mood = _partyMoods.GetValueOrDefault(name);
        Probe(fight.StartsAt - _time is > 40 and <= PartyStandby + 0.001, "le groupe n'attend pas assez longtemps");
        Probe(AccessTo(fight, near) == FightAccess.Open && JoinOffer(near) is not null, "on ne peut pas rejoindre un combat ouvert");
        Vector3 far = near + new Vector3(60f, 0f, 0f);
        Probe(AccessTo(fight, far) == FightAccess.TooFar && JoinOffer(far) is null, "on rejoint un combat de trop loin");
        _partyMoods[name] = -PartyHelp.MoodLimit;
        Probe(AccessTo(fight, near) == FightAccess.Refused && JoinOffer(near) is null, "un groupe fâché accepte le héros");
        _partyMoods[name] = mood;
        _stamina.Tire(_stamina.Max);
        Probe(AccessTo(fight, near) == FightAccess.Exhausted && JoinOffer(near) is null, "on se bat épuisé");
        _stamina.RestFully();

        int members = fight.Party.Members.Count;
        _engageAllowedAt = 0;
        _probeByHand = true;
        JoinFight(fight);
        Probe(_pendingFights.All(f => f != fight), "le combat rejoint attend encore");
        if (_combat is not { } combat)
        {
            Probe(false, "rejoindre n'engage pas le combat");
            _probeByHand = false;
            return;
        }

        await Frames(3);
        Probe(combat.PreparationSeconds is PartyPreparation, "la préparation n'est pas entière");
        Combatant hero = combat.Session.Combatants.First(c => c.Ai is null);
        Probe(XpShares(combat.Session, hero) == members + 1, $"{XpShares(combat.Session, hero)} parts pour {members} compagnon(s)");
        combat.SkipPreparation();
        await Frames(2);
        await ProbeQueue(combat);

        // Ce qui traîne ne vient en main qu'en passant sur sa case.
        int atHand = hero.Cards.Belt.Count, lying = combat.Session.Litter.Count;
        combat.ClearQueue();
        if (combat.WalkToFind() is not null)
        {
            ulong gone = Time.GetTicksMsec() + 10000;
            do
            {
                await Frames(2);
            }
            while (!combat.IsComposing && Time.GetTicksMsec() < gone);
            Probe(combat.Session.Litter.Count < lying && hero.Cards.Belt.Count == atHand + lying - combat.Session.Litter.Count, "passer sur une chose qui traîne ne la met pas en main");
        }

        // FUIR n'existe que sur une sortie ; il se paie, laisse se couvrir, et un second appui y renonce.
        combat.ClearQueue();
        combat.PressFlee();
        bool onExit = combat.Session.ExitCells.Contains(hero.Position);
        Probe(combat.Queued.Count == (onExit ? 1 : 0), "on fuit loin d'une sortie, ou pas depuis une sortie");
        if (!onExit && combat.WalkToExit())
        {
            ulong run = Time.GetTicksMsec() + 10000;
            do
            {
                await Frames(2);
            }
            while (!combat.IsComposing && Time.GetTicksMsec() < run);
            combat.PressFlee();
            Probe(hero.DecisionPoints < CombatSession.FleeCost || combat.Queued is [PlannedFlee], "sur la sortie, FUIR ne s'ajoute pas");
            combat.PressFlee();
            Probe(combat.Queued.Count is 0 or 1 && !combat.Queued.Any(a => a is PlannedFlee), "un second appui ne renonce pas à la fuite");
        }

        combat.ClearQueue();
        int bond = _living?.Companies.All.FirstOrDefault(c => c.Name == name)?.Reputation ?? 0;
        foreach (Combatant foe in combat.Session.Combatants.Where(c => c.Team == Team.Monsters).ToList())
        {
            combat.Session.DealDamage(hero, foe, 9999, ignoresBlock: true);
        }

        // Une victoire attend un clic sur « Continuer » : le mode automatique le fait au bout de deux secondes.
        combat.Autoplay = true;
        combat.Wake();
        ulong patience = Time.GetTicksMsec() + 20000;
        while (_combat is not null && Time.GetTicksMsec() < patience)
        {
            await Frames(1);
        }

        Probe(_combat is null, "le combat rejoint ne se termine pas");
        Probe((_living?.Companies.All.FirstOrDefault(c => c.Name == name)?.Reputation ?? 0) > bond, "aider un groupe ne rapproche pas de lui");
        ProbeBonds(name);
        _probeByHand = false;
        _engageAllowedAt = 0;
    }

    /// <summary>Le lien avec une compagnie : il se dégrade, change ce qu'elle accepte, et se lit dans le carnet.</summary>
    private void ProbeBonds(string name)
    {
        if (_living?.Companies is not { } companies || _parties.FirstOrDefault(p => p.Data.Name == name) is not { } party)
        {
            Probe(false, "la compagnie aidée n'existe plus");
            return;
        }

        Probe(companies.All.First(c => c.Name == name) is { Memories.Count: > 0 } state && state.Memories[^1].Kind == CompanyDeed.CameToHelp && state.Memories[^1].Day == Today, "la compagnie ne se souvient pas de l'aide reçue");
        Probe(ReadCompanies().All(e => e.State.Bond != Affiliation.Neutral), "le carnet montre une compagnie neutre");
        int full = EscortPrice(party);
        for (int i = 0; i < 6; i++)
        {
            companies.Live(name, CompanyDeed.CameToHelp, Today);
        }

        Probe(ReadCompanies().Any(e => e.State.Name == name) && EscortPrice(party) <= full && EscortPrice(party) == party.Members.Count * EscortPricePerMember / 2, "une compagnie alliée ne fait pas de prix");
        int trust = MoodOf(party);
        RememberFight(new[] { party }, System.Array.Empty<(WorldParty, string)>(), CombatOutcome.Fled, "Essai");
        Probe(MoodOf(party) == trust, "fuir son propre combat fâche les autres");
        while (BondWith(name) != Affiliation.Rival)
        {
            _helped = party;
            RememberFight(new[] { party }, System.Array.Empty<(WorldParty, string)>(), CombatOutcome.Fled, "Essai");
        }

        int purse = _purse.Copper;
        Probe(MoodOf(party) < trust && HireParty(name) is null && _purse.Copper == purse && HireableParties().All(p => p.Name != name), "une compagnie fâchée voyage encore avec le héros");
        OpenJournal(JournalPage.Companies);
        Probe(_journalMenu.IsOpen, "la page des rencontres ne s'ouvre pas");
        _journalMenu.Close();
    }

    /// <summary>Après une défaite, chaque lieu de retour rend la main au joueur, vivant.</summary>
    private async Task ProbeReturn()
    {
        _choiceMenu.Close();
        foreach (ReturnTerms terms in DeathReturn.Options(_purse.Copper, _progress.Level, InnPrice, healerHelps: true))
        {
            ChooseReturn(_heroCell);
            await Frames(2);
            Probe(_deathScreen.IsOpen, "le choix du retour ne s'ouvre pas");
            WakeUp(terms, _heroCell);
            _deathScreen.Close();
            await Frames(3);
            Probe(_heroHp > 0 && !MenuOpen, $"retour impossible : {terms.Place}");
        }
    }

    /// <summary>Une arme de fortune sur la route : elle va dans le dos, sort d'une touche avec son deck, s'use et se répare.</summary>
    private void ProbeSecondWeapon()
    {
        void Give(RecipeResource recipe)
        {
            foreach ((string item, int count) in recipe.Ingredients)
            {
                _inventory.Add(item, count);
            }
        }

        // « Aux poings » n'a pas de dos : on part de l'épée usée.
        _loadout = NewLoadout(new[] { "worn_sword" }, "worn_sword", null);
        DrawDeck();
        foreach (RecipeResource recipe in Catalog.Recipes.Where(r => r.IsWeapon && r.Station == CraftStation.Anywhere))
        {
            Give(recipe);
            Probe(_crafts.Check(recipe.ToRecipe(), _inventory, CraftStation.Anywhere) == CraftStatus.Ready, $"{recipe.Id} ne se fabrique pas sur la route");
            Probe(Craft(recipe) is not null && _loadout.Owned.Contains(recipe.ResultId), $"{recipe.Id} : fabriqué, mais pas reçu");
        }

        foreach (string weapon in _loadout.Owned.Where(id => _weaponsById[id].Slot == EquipSlot.MainHand && id != _loadout.MainHand!.Id).ToList())
        {
            if (_loadout.BackMain?.Id != weapon)
            {
                StowWeapon(weapon);
            }

            List<string> before = _progress.Deck.ToList();
            SwapWeapons();
            Probe(_loadout.MainHand!.Id == weapon && _progress.Deck.Count > 0, $"{weapon} ne sort pas du dos");
            Probe(_progress.Deck.All(id => !_loadout.IsDead(FamilyOf(id))), $"{weapon} : le deck garde des cartes d'une autre arme");
            Probe(_progress.Deck.Any(IsAttack), $"{weapon} : un deck sans attaque");
            SwapWeapons();
            Probe(before.SequenceEqual(_progress.Deck), $"{weapon} : le deck de la première arme n'est pas revenu");
            StowWeapon(weapon);
        }

        foreach (WeaponResource weapon in Catalog.Weapons.Where(w => w.Durability > 0))
        {
            Probe(weapon.FullRepairPrice > 0, $"{weapon.Id} s'use et ne se répare pas");
            Probe(weapon.BuyPrice == 0 || weapon.FullRepairPrice * 4 <= weapon.BuyPrice, $"{weapon.Id} : réparer coûte presque un achat");
        }

        string worn = _loadout.MainHand!.Id;
        int full = SolidityOf(worn);
        _upkeep.Use(worn, full, full);
        Probe(PowerOf(_weaponsById[worn]) == _weaponsById[worn].Power - Upkeep.SpentPenalty, "une arme hors d'usage frappe comme une neuve");
        _inventory.Add("mending_kit", 1);
        int kits = _inventory.Count("mending_kit");
        Probe(UseItem("mending_kit") is not null && _upkeep.Left(worn, full) > 0 && _inventory.Count("mending_kit") == kits - 1, "la trousse d'entretien ne répare rien");
        _purse.Earn(1000);
        int purse = _purse.Copper;
        Probe(RepairLines(1f).FirstOrDefault(l => l.Label.StartsWith(NameOfGear(worn).ToUpperInvariant(), System.StringComparison.Ordinal)) is { } line && line.Action() is not null
            && _upkeep.Left(worn, full) == full && _purse.Copper < purse, "le forgeron ne remet pas l'arme à neuf, ou travaille pour rien");
        Probe(new[] { "garrun", "ferrand", "garin" }.All(id => Catalog.Living is null || VillagerData(id) is { Mends: > 0f, MendsLine.Length: > 0 }), "personne ne répare là où il le faudrait");
    }

    private VillagerResource? VillagerData(string id) => Villages.SelectMany(v => v.Villagers).FirstOrDefault(v => v.Id == id);

    /// <summary>Donne et porte ces armes, avec un deck fait de leurs cartes (essais, « --equip »).</summary>
    private void WearForTest(params string[] weaponIds)
    {
        _levelFree = true;
        foreach (string weaponId in weaponIds)
        {
            if (_itemsById.ContainsKey(weaponId))
            {
                _inventory.Add(weaponId, 1);
                _outfit.Equip(weaponId, _inventory);
                continue;
            }

            if (_weaponsById.TryGetValue(weaponId, out WeaponResource? weapon) && _loadout.Acquire(weaponId))
            {
                foreach (CardResource card in weapon.Cards)
                {
                    _progress.TryAddToCollection(card.Id);
                }
            }

            _loadout.Equip(weaponId);
        }

        // Deck refait avec les cartes de l'équipement porté.
        var deck = new List<string>();
        foreach (string id in _progress.Collection.Where(id => _loadout.CanAddToDeck(FamilyOf(id), deck.Select(FamilyOf))).Reverse())
        {
            if (deck.Count < _progress.DeckSlots && _loadout.CanAddToDeck(FamilyOf(id), deck.Select(FamilyOf)))
            {
                deck.Add(id);
            }
        }

        _progress.TrySetDeck(deck);
        RefreshExplorationHud();

        ShowHeldItems();
    }

    /// <summary>Contrôle à l'image d'une espèce (« --parade=… --perform ») : allures, garde, gestes de son jeu, coups reçus, mort.</summary>
    private async void Perform(UnitView view, MonsterResource species)
    {
        async Task Rest(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

        Vector3 at = view.GlobalPosition;
        await Rest(3);
        foreach (float speed in new[] { 1.6f, 4.5f })
        {
            await view.MoveAlong(new[] { at + new Vector3(0f, 0f, speed * 1.4f) }, speed);
            await view.MoveAlong(new[] { at }, speed);
        }

        view.FaceTowards(at + new Vector3(0.6f, 0f, 2f));
        view.Armed = true;
        await Rest(1.2);
        foreach (string gesture in species.Deck.OfType<CardResource>().SelectMany(c => new[] { c.AnimationName, c.DelayedAnimationName }).Where(g => g.Length > 0).Distinct())
        {
            await view.PlayAction(gesture);
            await Rest(0.25);
        }

        foreach ((float side, float severity) in new[] { (0f, 0.2f), (3f, 0.3f), (-3f, 0.3f), (0f, 0.8f) })
        {
            view.PlayImpact(view.ToGlobal(new Vector3(side, 0f, 1f)), severity);
            await Rest(1);
        }

        await view.Die();
    }

    /// <summary>Chaque geste nommé par les données existe dans le modèle qui doit le faire.</summary>
    private void ProbeGestures()
    {
        foreach (MonsterResource monster in Species)
        {
            UnitView view = UnitView.Create(monster.Visual!, "Probe");
            AddChild(view);
            foreach (string gesture in monster.Deck.OfType<CardResource>().SelectMany(c => new[] { c.AnimationName, c.DelayedAnimationName })
                .Concat(new[] { monster.Visual!.IdleAnimation, monster.Visual.WalkAnimation, monster.Visual.HitAnimation, monster.Visual.DeathAnimation }).Where(g => g.Length > 0).Distinct())
            {
                Probe(view.ActionLength(gesture) > 0f, $"{monster.Id} ne connaît pas le geste « {gesture} »");
            }

            Probe(monster.Visual.Voice.Length > 0, $"{monster.Id} n'a pas de voix");
            Probe(monster.Portrait is not null, $"{monster.Id} n'a pas de portrait");
            view.QueueFree();
        }

        foreach (CardResource card in Catalog.Weapons.SelectMany(w => w.Cards).SelectMany(c => c.WithEvolutions()).Distinct())
        {
            Probe(_heroView.ActionLength(card.AnimationName) > 0f, $"{card.Id} : geste inconnu « {card.AnimationName} »");
            Probe(card.DelayedAnimationName.Length == 0 || _heroView.ActionLength(card.DelayedAnimationName) > 0f, $"{card.Id} : geste inconnu « {card.DelayedAnimationName} »");
        }

        foreach (WeaponResource weapon in Catalog.Weapons)
        {
            Probe(weapon.Look is not null && (weapon.Cards.Count > 0 || weapon.SpellPower > 0), $"arme incomplète : {weapon.Id}");
        }
    }

    /// <summary>Un combat entier par famille d'armes, contre une espèce différente à chaque fois.</summary>
    private async Task ProbeWeapons()
    {
        foreach ((string[] weapons, string foeId) in new[]
        {
            (new[] { "apprentice_staff" }, "goblin_archer"),
            (new[] { "battle_axe" }, "goblin_raider"),
            (new[] { "guard_spear" }, "lean_wolf"),
            (new[] { "hunter_dagger", "left_dagger" }, "blade_claw_stalker"),
            (new[] { "worn_sword", "grimoire" }, "goblin_shaman"),
        })
        {
            _deathScreen.Close();
            _awaitingReturn = false;
            _heroHp = MaxHeroHp;
            _stamina.RestFully();
            _engageAllowedAt = 0;
            WearForTest(weapons);
            string name = string.Join(" et ", weapons);
            Probe(weapons.All(id => Held.Any(w => w.Id == id)), $"{name} : pas en main");
            Probe(_progress.Deck.Any(id => Held.Any(w => w.Cards.Any(c => c.Id == id))), $"{name} : aucune carte dans le deck");
            // Un ennemi seul peut s'enfuir avant la première carte : ce n'est pas la faute de l'arme, on en cherche un autre.
            int played = 0;
            bool over = false;
            for (int tries = 0; tries < 3 && played == 0; tries++)
            {
                // Perdu sans une carte jouée : l'écran de mort est encore là, et le héros à terre.
                _deathScreen.Close();
                _awaitingReturn = false;
                _heroHp = MaxHeroHp;
                _engageAllowedAt = 0;
                // Un combat précédent a pu l'emporter : on en remet un. Un vétéran, lui, abattrait le héros avant sa première carte.
                WorldMonster? foe = _monsters.FirstOrDefault(m => m.Data.Id == foeId && m.LevelBonus == 0 && !m.Busy && CellBeside(m) is not null);
                if (foe is null)
                {
                    HexCoord free = Isekai.Simulation.Hex.HexCoord.Range(_heroCell, 6).First(c => c != _heroCell && _map.IsWalkable(c) && !InCampZone(c) && _monsters.All(m => m.Cell != c) && c.Neighbors().Any(n => _map.IsWalkable(n) && !InCampZone(n)));
                    SpawnMonster(Species.First(m => m.Id == foeId), free);
                    foe = _monsters.Last(m => m.Data.Id == foeId && !m.Busy && CellBeside(m) is not null);
                }

                _heroCell = CellBeside(foe)!.Value;
                _heroView.SnapTo(Grid.CellToWorld(_heroCell));
                Probe(TryEngage(heroHasInitiative: true, foe), $"{name} : le combat contre {foeId} ne s'engage pas");
                if (_combat?.Session is not { } session)
                {
                    break;
                }

                session.Events.Subscribe<CardPlayedEvent>(e => played += e.Source.Team == Team.Players ? 1 : 0);
                await PlayFight(40);
                over = session.IsOver;
            }

            Probe(over && played > 0, $"{name} : {played} carte(s) jouée(s), combat {(over ? "fini" : "inachevé")}");
        }

        ProbeTwoBlades();
    }

    /// <summary>Une arme dans chaque main : il faut l'avoir appris, les deux donnent leurs cartes, et la sauvegarde s'en souvient.</summary>
    private void ProbeTwoBlades()
    {
        if (_combat is not null)
        {
            return;
        }

        WearForTest("worn_sword", "hunter_dagger");
        EquipLeft("worn_sword");
        Probe(IsAmbidextrous || !_loadout.HasTwoBlades, "on tient deux armes sans l'avoir appris");
        _progress.LearnSkill("ambidextre");
        ApplyAmbidexterity();
        EquipLeft("worn_sword");
        string cards = string.Join(" ", _progress.Deck);
        Probe(_loadout.HasTwoBlades && _loadout.MainHand?.Id == "hunter_dagger", "la seconde arme ne va pas dans la main gauche");
        Probe(Held.All(w => _progress.Deck.Any(id => FamilyOf(id) == w.Family)), $"une des deux armes ne donne pas de carte : {cards}");
        Probe(NewLoadout(_loadout.Owned, "hunter_dagger", "worn_sword").HasTwoBlades, "la sauvegarde oublie l'arme de la main gauche");
        WearForTest("worn_sword");
    }

    /// <summary>Où poser le héros pour attaquer ce monstre. Aucune case s'il est collé au camp : le monde bouge, ça arrive.</summary>
    private HexCoord? CellBeside(WorldMonster monster)
        => monster.Cell.Neighbors().Where(c => _map.IsWalkable(c) && !InCampZone(c)).Cast<HexCoord?>().FirstOrDefault();

    private static IEnumerable<string> ResourcesIn(string folder)
        => DirAccess.GetFilesAt(folder).Where(f => f.EndsWith(".tres", StringComparison.Ordinal)).Select(f => $"{folder}/{f}")
            .Concat(DirAccess.GetDirectoriesAt(folder).SelectMany(d => ResourcesIn($"{folder}/{d}")));

    // ───────────────────────────── Menus ─────────────────────────────

    /// <summary>Chaque fenêtre s'ouvre, tient dans l'écran à tous les formats, et se referme avec Échap.</summary>
    private async Task ProbeMenus()
    {
        var menus = new List<(string Name, Action Open, CanvasLayer Layer)>
        {
            ("sac", OpenBag, _bagMenu),
            ("métiers", OpenTrades, _craftMenu),
            ("carnet", OpenJournal, _journalMenu),
            ("deck", OpenDeck, _campMenu),
            ("camp", OpenCamp, _campMenu),
            ("pause", () => _pauseMenu.Open(), _pauseMenu),
            ("options", () => _pauseMenu.OpenOptions(), _pauseMenu),
            ("amis", _pauseMenu.OpenFriends, _pauseMenu),
            ("sons", () => _pauseMenu.OpenOptions(OptionsPage.Sound), _pauseMenu),
            ("affichage", () => _pauseMenu.OpenOptions(OptionsPage.Display), _pauseMenu),
            ("confort", () => _pauseMenu.OpenOptions(OptionsPage.Comfort), _pauseMenu),
            ("commandes", () => _pauseMenu.OpenOptions(OptionsPage.Keys), _pauseMenu),
        };
        foreach (int tab in new[] { 0, 2, 4, WorkshopTab })
        {
            menus.Add(($"service {tab}", () => _villageMenu.Open(this, tab), _villageMenu));
        }

        foreach (VillagerResource trader in Village!.Villagers.Where(v => v.IsTrader))
        {
            menus.Add(($"étal de {trader.Name}", () => _villageMenu.Open(this, MerchantTab, trader), _villageMenu));
        }

        foreach (Villager master in Villagers.Where(v => v.Data.Teaches.Count > 0))
        {
            MasterTrialResource trial = Catalog.Trials.First(t => t.Profession == master.Data.Teaches[0]);
            menus.Add(($"maître {master.Data.Name}", () => OpenMaster(master, trial), _choiceMenu));
        }

        foreach (string id in _itemsById.Keys)
        {
            _inventory.Add(id, 2);
        }

        Window window = GetWindow();
        Window.ContentScaleModeEnum mode = window.ContentScaleMode;
        float textSize = window.ContentScaleFactor;
        // Les plus grands textes sont aussi essayés : tout doit rester à l'écran (réglage non enregistré).
        foreach ((string screen, Vector2I size, int text) in ProbeScreens.Select(p => (p.Item1, p.Item2, 100)).Concat(Readability.TextSizes.Skip(1).Select(t => ($"textes à {t} %", new Vector2I(1600, 900), t))))
        {
            window.Size = size;
            Readability.ApplyTextSize(window, text);
            await Frames(2);
            foreach ((string name, Action open, CanvasLayer layer) in menus)
            {
                open();
                await Frames(3);
                Probe(layer.Visible, $"{name} ne s'ouvre pas");
                Rect2 view = GetViewport().GetVisibleRect();
                foreach (Control control in Shown(layer).Where(c => c is Button or PanelContainer { ThemeTypeVariation: { } } && !InsideScroll(c)))
                {
                    Rect2 rect = control.GetGlobalRect();
                    Probe(view.Grow(1f).Encloses(rect), $"{name} en {screen} : {control.GetType().Name} « {(control as Button)?.Text} » sort de l'écran ({rect} dans {view})");
                }

                for (int press = 0; press < 3 && layer.Visible; press++)
                {
                    Input.ParseInputEvent(new InputEventAction { Action = InputActions.Cancel, Pressed = true });
                    await Frames(2);
                }

                Probe(!layer.Visible, $"{name} ne se ferme pas avec Échap");
            }
        }

        window.ContentScaleMode = mode;
        window.ContentScaleFactor = textSize;
        await ProbeRackHeight();
    }

    /// <summary>D'une arme à l'autre, la fenêtre du râtelier garde sa taille (retour de l'auteur, 30/12/2026).</summary>
    private async Task ProbeRackHeight()
    {
        OpenRack();
        await Frames(3);
        PanelContainer rack = Shown(_choiceMenu).OfType<PanelContainer>().First(p => p.ThemeTypeVariation == "SystemWindow");
        var sizes = new HashSet<Vector2>();
        List<Button> arms = Shown(_choiceMenu).OfType<Button>().ToList();
        foreach (Button arm in arms)
        {
            arm.GrabFocus();
            await Frames(3);
            sizes.Add(rack.Size.Round());
        }

        Log.Info(LogCategory, $"Râtelier : {arms.Count} choix, {string.Join(" / ", sizes)}.");
        Probe(arms.Count > 3 && sizes.Count == 1, $"la fenêtre du râtelier change de taille : {string.Join(" / ", sizes)}");
        _choiceMenu.Close();
    }

    private static IEnumerable<Control> Shown(Node root)
        => root.GetChildren().SelectMany(child => child is CanvasItem { Visible: false } || child.IsQueuedForDeletion()
            ? Enumerable.Empty<Control>()
            : (child is Control control ? Shown(child).Prepend(control) : Shown(child)));

    private static bool InsideScroll(Node node)
    {
        for (Node? parent = node.GetParent(); parent is not null; parent = parent.GetParent())
        {
            if (parent is ScrollContainer)
            {
                return true;
            }
        }

        return false;
    }

    // ───────────────────────────── Marche et combat ─────────────────────────────

    private void EmptySack()
    {
        foreach ((string id, int count) in _inventory.Items.ToList())
        {
            _inventory.TryRemove(id, count);
        }

        FeelBurden();
    }

    private async Task ProbeWalk()
    {
        // Les sondes d'avant ont rempli le sac : écrasé dessous, il ne bougerait pas (c'est la règle).
        Probe(HeroSpeed < WalkSpeed, "un sac plein à craquer ne ralentit pas le héros");
        EmptySack();
        Vector3 from = _heroView.GlobalPosition;
        Input.ActionPress(InputActions.MoveBack);
        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        Input.ActionRelease(InputActions.MoveBack);
        Probe(_heroView.GlobalPosition.DistanceTo(from) > 1.5f, "le héros n'avance pas au clavier");

        // Vers la caméra : au bout d'un moment elle repasse derrière, et le héros garde son cap.
        await Frames(5);
        float yaw = CameraRig.Yaw;
        Input.ActionPress(InputActions.MoveBack);
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        Vector3 heading = _heroVelocity;
        await ToSignal(GetTree().CreateTimer(3.5), SceneTreeTimer.SignalName.Timeout);
        Vector3 after = _heroVelocity;
        Input.ActionRelease(InputActions.MoveBack);
        Probe(Mathf.Abs(Mathf.AngleDifference(yaw, CameraRig.Yaw)) > 2.4f, $"la caméra ne repasse pas derrière ({Mathf.AngleDifference(yaw, CameraRig.Yaw):0.0} rad)");
        Probe(heading.Length() < 0.5f || after.Length() < 0.5f || heading.Normalized().Dot(after.Normalized()) > 0.8f, "le héros change de cap quand la caméra tourne");
    }

    /// <summary>Appuie sur un bouton de manette, comme un doigt : enfoncé trois images, puis relâché.</summary>
    private async Task Tap(JoyButton button)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        await Frames(3);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
        await Frames(3);
    }

    private static void Tilt(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });

    /// <summary>Le jeu s'ouvre, se marche et se referme à la manette, et les aides nomment ses boutons.</summary>
    private async Task ProbePad()
    {
        string keyboard = InputActions.KeyOf(InputActions.Bag);
        Vector3 from = _heroView.GlobalPosition;
        float yaw = CameraRig.Yaw;
        Tilt(JoyAxis.LeftY, -1f);
        Tilt(JoyAxis.RightX, 1f);
        await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
        Tilt(JoyAxis.LeftY, 0f);
        Tilt(JoyAxis.RightX, 0f);
        await Frames(3);
        Probe(_heroView.GlobalPosition.DistanceTo(from) > 1.2f, "le stick gauche ne fait pas marcher le héros");
        Probe(Mathf.Abs(Mathf.AngleDifference(yaw, CameraRig.Yaw)) > 0.5f, "le stick droit ne tourne pas la vue");
        Probe(!Input.IsActionPressed(InputActions.MoveForward), "le héros continue seul quand on lâche le stick");
        Probe(InputActions.OnPad && InputActions.KeyOf(InputActions.Bag) == "Y" && keyboard != "Y", "les aides ne nomment pas les boutons de la manette");

        // Chaque fenêtre s'ouvre par son bouton et se ferme par B.
        foreach ((JoyButton button, System.Func<bool> open, string name) in new (JoyButton, System.Func<bool>, string)[]
        {
            (JoyButton.Y, () => _bagMenu.IsOpen, "le sac"),
            (JoyButton.LeftShoulder, () => _journalMenu.IsOpen, "le carnet"),
            (JoyButton.RightShoulder, () => _craftMenu.IsOpen, "les métiers"),
            (JoyButton.DpadLeft, () => _bestiaryMenu.IsOpen, "le bestiaire"),
            (JoyButton.Back, () => _worldMap?.IsOpen == true, "la carte"),
            (JoyButton.Start, () => _pauseMenu.IsOpen, "la pause"),
        })
        {
            await Tap(button);
            Probe(open(), $"la manette n'ouvre pas {name}");
            await Tap(JoyButton.B);
            for (int i = 0; i < 90 && MenuOpen; i++)
            {
                await Frames(1);
            }

            Probe(!MenuOpen, $"B ne referme pas {name}");
        }

        // Dans une fenêtre, la croix choisit et A valide.
        await Tap(JoyButton.Start);
        Control? first = GetViewport().GuiGetFocusOwner();
        await Tap(JoyButton.DpadDown);
        Control? second = GetViewport().GuiGetFocusOwner();
        Probe(first is not null && second is not null && second != first, "la croix ne descend pas dans la fenêtre");
        await Tap(JoyButton.DpadUp);
        Probe(GetViewport().GuiGetFocusOwner() == first, "la croix ne remonte pas dans la fenêtre");
        await Tap(JoyButton.A);
        Probe(!_pauseMenu.IsOpen, "A ne valide pas « reprendre »");

        // Une touche du clavier, et les aides reviennent au clavier.
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.F9, Keycode = Key.F9, Pressed = true });
        await Frames(2);
        Probe(!InputActions.OnPad && InputActions.KeyOf(InputActions.Bag) == keyboard, "les aides restent à la manette quand on reprend le clavier");
    }

    /// <summary>Un tour composé à la manette : une carte, sa cible, puis la dernière action retirée.</summary>
    private async Task ProbePadFight(Combat.CombatController combat)
    {
        if (!combat.IsComposing)
        {
            Probe(false, "le tour n'attend pas la manette");
            return;
        }

        while (combat.Queued.Count > 0)
        {
            int before = combat.Queued.Count;
            await Tap(JoyButton.B);
            if (combat.Queued.Count >= before)
            {
                break;
            }
        }

        Probe(combat.Queued.Count == 0, "B ne retire pas les actions de la file");
        for (int i = 0; i < 8 && combat.Queued.Count == 0; i++)
        {
            await Tap(JoyButton.RightShoulder);
            await Tap(JoyButton.A);
        }

        Probe(combat.Queued.Count > 0, "aucune carte ne se joue à la manette");
        await Tap(JoyButton.X);
        Probe(combat.DeckOpen, "X n'ouvre pas le deck en combat");
        await Tap(JoyButton.B);
        Probe(!combat.DeckOpen, "B ne referme pas le deck en combat");
    }

    /// <summary>Un combat mené par l'IA des deux côtés : il finit, et aucun monstre ne tourne en rond.</summary>
    /// <summary>La carte se déplie, se déplace et se range ; ce qu'on a vu est sauvegardé.</summary>
    private async Task ProbeMap()
    {
        OpenWorldMap();
        Probe(_worldMap?.IsOpen == true && MenuOpen && !_heroView.Visible, "la carte ne se déplie pas");
        if (_worldMap is not { } map)
        {
            return;
        }

        Probe(map.Sheet.Known == _fog.Explored.Count && map.Sheet.Known > 20, "la carte ne montre pas ce qui a été exploré");
        map.Sheet.Zoom(2f);
        map.Sheet.Pan(new Vector2(200f, 50f));
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        map.Close();
        await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        Probe(!MenuOpen && _heroView.Visible && Camera.Current, "la vue ne revient pas après la carte");
        Probe(Isekai.Simulation.World.CellRuns.Decode(CaptureSave().World.Explored).ToHashSet().SetEquals(_fog.Explored), "la carte explorée n'est pas sauvegardée");
    }

    private async Task ProbeCombat()
    {
        // Pas un loup qui se bat déjà au loin : la fin de ce combat-là l'enterrerait au milieu de celui-ci.
        for (int i = 0; i < 1200 && !_monsters.Any(m => m.Data.Id == "iron_fang_wolf" && !m.Busy && CellBeside(m) is not null); i++)
        {
            await Frames(1);
        }

        WorldMonster? foe = _monsters.FirstOrDefault(m => m.Data.Id == "iron_fang_wolf" && !m.Busy && CellBeside(m) is not null);
        Probe(foe is not null, "aucun loup croc-de-fer dans la zone");
        if (foe is null)
        {
            return;
        }

        _heroCell = CellBeside(foe)!.Value;
        _heroView.SnapTo(Grid.CellToWorld(_heroCell));
        Probe(TryEngage(heroHasInitiative: true, foe) || _combat is not null, "le combat ne s'engage pas");
        if (_combat?.Session is not { } session)
        {
            Probe(false, "pas de combat en cours");
            return;
        }

        _combat.AnimationSpeed = 6;
        int moves = 0;
        session.Events.Subscribe<TurnStartedEvent>(_ => moves = 0);
        session.Events.Subscribe<CombatantMovedEvent>(e =>
        {
            moves++;
            Probe(moves <= 2, $"{e.Combatant.Name} a bougé {moves} fois dans le même tour");
        });
        await PlayFight(60);
        Probe(session.IsOver, "le combat s'arrête avant la fin");
    }
}
