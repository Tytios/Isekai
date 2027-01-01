using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.World;

/// <summary>
/// Le centre de formation des aventuriers, au point de départ : la maîtresse d'armes y apprend les
/// gestes du jeu, un par un, puis remet une vraie épée. L'ordre des étapes est dans
/// <see cref="Tutorial"/> ; ici, le lieu, les paroles et l'objectif affiché.
/// </summary>
public partial class WorldController
{
    private const string InstructorName = "Hilda";
    private static readonly Vector3 HallOffset = new(0f, 0f, -11f);
    private static readonly Vector3[] DummySpots = { new(-5.4f, 0f, -4.4f), new(-7.2f, 0f, -2.2f), new(-6.6f, 0f, 0.4f) };

    private static readonly Vector3 InstructorSpot = new(1.6f, 0f, -4.6f), RackSpot = new(-2.3f, 0f, -5.9f);

    private Vector3 InstructorOffset => AsInMirror(InstructorSpot);

    private Vector3 RackOffset => AsInMirror(RackSpot);

    /// <summary>L'autre Hilda a tout rangé de l'autre côté de la cour, et trouve que c'était déjà comme ça.</summary>
    private Vector3 AsInMirror(Vector3 offset) => IsOtherHilda ? offset with { X = -offset.X } : offset;

    private readonly List<Node3D> _centre = new();
    private readonly List<(Vector2, float)> _centreObstacles = new();

    /// <summary>Marge des quêtes et des consignes, alignées sous le cadre du héros.</summary>
    private const float QuestLeft = 34f;

    /// <summary>La copie de l'auteur remontre la formation quand elle a changé (« Tools/version-jouable.bat »).</summary>
    internal const string ReviewArgument = "--review-lessons";

    private Tutorial _tutorial = new(TutorialStep.Done);
    private readonly List<Node3D> _trainingDummies = new();
    private UnitView? _instructor;
    private Label3D? _instructorMark;
    private ObjectiveLine _objective = null!;
    private bool _sparring;
    private Node3D? _weaponRack;

    /// <summary>L'arme du râtelier à l'essai, le temps d'un combat contre un mannequin.</summary>
    private WeaponResource? _trialWeapon;

    /// <summary>Le combat en cours est celui du terrain d'essai de Hilda, avec ou sans vagues.</summary>
    private FightPlan? _trialPlan;

    /// <summary>L'équipement du joueur, mis de côté pendant un essai (c'est lui que l'on sauvegarde).</summary>
    private Loadout? _ownLoadout;

    /// <summary>Le centre existe toujours ; la formation ne commence que pour une nouvelle partie (ou « --tutorial »).</summary>
    private void SetUpTraining(bool newGame)
    {
        BuildTrainingCentre();
        var layer = new CanvasLayer { Name = "Objective", Layer = 3 };
        AddChild(layer);
        _objective = new ObjectiveLine { Name = "Line", Visible = false, Position = new Vector2(QuestLeft, 262f) };
        layer.AddChild(_objective);
        _questPanel = new QuestPanel { Name = "Quests", Visible = false, Position = new Vector2(QuestLeft, 262f) };
        layer.AddChild(_questPanel);

        string[] args = OS.GetCmdlineUserArgs();
        if (newGame)
        {
            if (!IsGuest && (args.Contains("--tutorial") || _saves.IsReview || (_saves.IsActive && args.All(a => a == ReviewArgument))))
            {
                _tutorial = new Tutorial();
                _led = true;
                _loadout = NewLoadout(System.Array.Empty<string>(), null, null);
                _heroView.SnapTo(Grid.OnGround(Grid.CellToWorld(HexCoord.Zero) + new Vector3(0f, 0f, 1.5f)));
                _heroView.FaceNow(Grid.CellToWorld(HexCoord.Zero) + InstructorOffset);
                Hud.Flash("CENTRE DE FORMATION", $"Bienvenue, recrue. La maîtresse d'armes {InstructorName} t'attend devant la halle.", 3.2);
            }
            else
            {
                GiveStartingGear(wear: true);
            }
        }

        // Au-dessus des fenêtres : une leçon de métier se dit pendant le geste.
        var speech = new CanvasLayer { Name = "Voice", Layer = 21 };
        AddChild(speech);
        _voice.Portrait = HildaFace;
        speech.AddChild(_voice);
        ShowHeldItems();
        RefreshObjective();
    }

    /// <summary>Emprise au sol du centre de formation, préau et ballots de paille compris : rien n'y pousse.</summary>
    private Rect2 TrainingFloor()
    {
        Vector3 hall = Grid.CellToWorld(HexCoord.Zero) + HallOffset;
        return new Rect2(hall.X - 7.2f, hall.Z - 4.6f, 14.4f, 9.2f);
    }

    private void ClearTrainingCentre()
    {
        _centre.ForEach(n => n.QueueFree());
        _centre.Clear();
        _centreObstacles.ForEach(o => _obstacles.Remove(o));
        _centreObstacles.Clear();
        _trainingDummies.Clear();
        (_instructor, _instructorMark, _weaponRack) = (null, null, null);
    }

    private void Block(Vector3 at, float radius)
    {
        (Vector2, float) obstacle = (new Vector2(at.X, at.Z), radius);
        _obstacles.Add(obstacle);
        _centreObstacles.Add(obstacle);
    }

    private void BuildTrainingCentre()
    {
        Vector3 start = Grid.CellToWorld(HexCoord.Zero);
        Node3D? Place(PackedScene? scene, Vector3 offset, float scale, float yaw, float radius)
        {
            if (scene?.Instantiate<Node3D>() is not { } view)
            {
                return null;
            }

            // Enfant de la grille : le décor disparaît avec le monde pendant un combat.
            Grid.AddChild(view);
            view.GlobalPosition = Grid.OnGround(start + offset);
            view.Scale = Vector3.One * scale;
            view.RotationDegrees = new Vector3(0f, yaw, 0f);
            Block(start + offset, radius);
            _centre.Add(view);
            Grid.LetSnowOn(view);
            return view;
        }

        Place(Catalog.TrainingHall, HallOffset, 7f, 180f, 0.5f);
        // Le bâtiment est large : une rangée de cercles suit ses murs, le préau reste ouvert.
        for (float x = -5f; x <= 5f; x += 1.25f)
        {
            Block(start + HallOffset + new Vector3(x, 0f, -2.2f), 1.9f);
        }

        foreach (Vector3 offset in DummySpots.Select(AsInMirror))
        {
            if (Place(Catalog.TrainingDummy?.Visual?.Model, offset, 2.6f, Mathf.RadToDeg(Mathf.Atan2(-offset.X, -offset.Z)), 0.7f) is { } dummy)
            {
                _trainingDummies.Add(dummy);
            }
        }

        if (Catalog.TrialWeapons.Count > 0)
        {
            _weaponRack = Place(Catalog.WeaponRack, RackOffset, 1f, 0f, 1f);
            ArrangeRack();
        }

        if (Catalog.Instructor is { } visual)
        {
            _instructor = UnitView.Create(IsOtherHilda && Catalog.InstructorOther is { } other ? OtherSelf(visual, other) : visual, "Instructor");
            Grid.AddChild(_instructor);
            _centre.Add(_instructor);
            _instructor.GlobalPosition = Grid.OnGround(start + InstructorOffset);
            _instructor.SetLabel(InstructorName, VillageLabelColor);
            _instructor.FaceNow(start);
            Block(_instructor.GlobalPosition, 0.6f);
            _instructorMark = NoticeMark();
            _instructor.AddChild(_instructorMark);
        }
    }

    /// <summary>« ! » au-dessus de quelqu'un qui attend le héros.</summary>
    private static Label3D NoticeMark()
        => new() { Text = "!", FontSize = 110, OutlineSize = 22, PixelSize = 0.008f, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, Modulate = GainColor, Position = new Vector3(0f, 3f, 0f) };

    /// <summary>Pose sur le râtelier le modèle de chaque arme à essayer, debout et à intervalles réguliers.</summary>
    private void ArrangeRack()
    {
        const float width = 1.9f;
        int count = Catalog.TrialWeapons.Count;
        for (int i = 0; i < count; i++)
        {
            if (_weaponRack is null || Catalog.TrialWeapons[i].Look?.Model?.Instantiate<Node3D>() is not { } model)
            {
                continue;
            }

            _weaponRack.AddChild(model);
            Aabb size = model.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
                .Select(m => m.GetAabb()).Aggregate((a, b) => a.Merge(b));
            // L'arc est modelé couché : on le redresse.
            bool lying = size.Size.Z > size.Size.Y;
            float bottom = lying ? -size.End.Z : size.Position.Y;
            float length = lying ? size.Size.Z : size.Size.Y;
            // Une arme longue repose sur le socle ; une courte est accrochée à la barre.
            float foot = length > 1f ? 0.14f : 0.68f;
            model.RotationDegrees = new Vector3(lying ? 90f : 0f, 0f, 0f);
            model.Position = new Vector3(width * (((i + 0.5f) / count) - 0.5f), foot - bottom, 0.12f);
        }
    }

    // ───────────────────────────── Déroulé ─────────────────────────────

    private void TutorialDid(TutorialAction action)
    {
        if (_tutorial.Record(action))
        {
            Game.Instance.Audio.PlayUi(UiSound.Confirm);
            RefreshObjective();
            SaveNow();
        }
    }

    /// <summary>Un débutant en piteux état : on lui dit où dormir (il enchaînait les combats à dix PV, vu dans le journal de partie).</summary>
    private bool IsBattered => _progress.Level <= 3 && _heroHp * 5 < MaxHeroHp * 2;

    private bool _seemsBattered;

    /// <summary>Le rappel tient compte du départ du rôdeur.</summary>
    private bool _seemsAlone;

    private void RefreshObjective()
    {
        _seemsBattered = IsBattered;
        _seemsAlone = IsWatchOver;
        string text = _tutorial.Step switch
        {
            not TutorialStep.Meet when IsBattered => "Tu tiens à peine debout : dors au feu de camp, ou chez toi",
            TutorialStep.Meet => $"Rejoins {InstructorName} [{InputActions.MoveKeys}] et cours [{InputActions.KeyOf(InputActions.Sprint)}]",
            TutorialStep.Spar => $"Frappe un mannequin [{InputActions.KeyOf(InputActions.Interact)}]",
            TutorialStep.Report => $"Retourne voir {InstructorName}",
            TutorialStep.Dress => $"Mets ta ceinture et garnis-la [{InputActions.KeyOf(InputActions.Bag)}]",
            TutorialStep.Graduate => $"{InstructorName} a quelque chose pour toi",
            _ when IsWatchOver => $"{WatchClerk} a des nouvelles de ton rôdeur, à la guilde",
            _ when InGuild && _guild.RankPoints == 0 && !_guild.ActiveQuests.Any() => $"Prends une quête au tableau, au fond",
            _ => FirstDayText() is { Length: > 0 } day ? day : ChapterText(),
        };
        _objective.Text = text;
        _objective.Visible = text.Length > 0 && Hall?.Board.IsOpen != true && _counterView?.Current != true;
        if (_instructorMark is not null)
        {
            _instructorMark.Visible = _tutorial.Step is TutorialStep.Meet or TutorialStep.Report or TutorialStep.Graduate || (FirstStep?.Person == HildaId && _firstDays.IsReady) || Stories.Any(s => !_stories.IsStarted(s.Id) && CurrentStep(s)?.Villager == HildaId);
        }

        RefreshFirstDayMark();
    }

    /// <summary>Le sac se ferme : la leçon d'équipement est-elle acquise ?</summary>
    private void CheckDressed()
    {
        if (_outfit.Belt.Any(b => b is not null))
        {
            TutorialDid(TutorialAction.Dressed);
        }
    }

    private Offer? TrainingOffer(Vector3 hero)
    {
        if (_instructor is not null && Flat2(_instructor.GlobalPosition - hero).Length() <= 2.8f)
        {
            return new Offer($"parler à {InstructorName}", TalkToInstructor, ContourKind.Use, _instructor);
        }

        if (_weaponRack is not null && _tutorial.HasPassed(TutorialStep.Report) && Flat2(_weaponRack.GlobalPosition - hero).Length() <= 2.4f)
        {
            return new Offer("essayer une arme", OpenRack, ContourKind.Use, _weaponRack);
        }

        Node3D? dummy = _trainingDummies.Where(d => Flat2(d.GlobalPosition - hero).Length() <= 2.4f).OrderBy(d => Flat2(d.GlobalPosition - hero).Length()).FirstOrDefault();
        return _loadout.MainHand is not null && dummy is not null
            ? new Offer("s'entraîner au mannequin", SparWithDummy, ContourKind.Use, dummy)
            : null;
    }

    private void TalkToInstructor()
    {
        StopWalking();
        Hud.HideNotice();
        _instructor!.FaceTowards(_heroView.GlobalPosition);
        _heroView.FaceTowards(_instructor.GlobalPosition);
        string text;
        switch (_tutorial.Step)
        {
            case TutorialStep.Meet:
                LendTrainingSword();
                text = "« Ton père m'a demandé de ne pas te ménager. Ta mère aussi, mais elle, elle souriait. Prends cette épée de bois. On commence tout de suite. »";
                TutorialDid(TutorialAction.Talked);
                break;
            case TutorialStep.Spar:
                text = "« Les mannequins, à gauche de la cour. Ils ne mordent pas. Enfin, presque. »";
                break;
            case TutorialStep.Report:
                GiveStartingGear(wear: false);
                Game.Instance.Audio.Play(Sfx.Equip);
                Catalog.StartingGear.ToList().ForEach(i => _toasts.Show(i.Icon, i.Name));
                text = "« Pas mal. Voilà ta tenue : ouvre ton sac et mets-la. Et accroche le bandage à ta ceinture : en combat, tu l'auras sous la main. »";
                TutorialDid(TutorialAction.Talked);
                break;
            case TutorialStep.Dress:
                text = "« Ouvre ton sac et habille-toi. Et accroche le bandage à ta ceinture : en combat, tu l'auras sous la main. »";
                break;
            case TutorialStep.Graduate:
                bool early = !Catalog.StartingGear.Any(i => _inventory.Count(i.Id) > 0 || _outfit.Worn.Values.Contains(i.Id));
                Graduate();
                if (early)
                {
                    GiveStartingGear(wear: false);
                    Catalog.StartingGear.ToList().ForEach(i => _toasts.Show(i.Icon, i.Name));
                }

                text = early ? "« De vraies bêtes, avec une épée en bois. Ta mère va me tuer. Tiens : une en acier, une tenue, et on dira que tu as suivi mes leçons. »" : $"« Celle-ci est en acier. Ébréchée, mais à toi. Une bête cernée de rouge est à ta portée : {InputActions.KeyOf(InputActions.Interact)} pour l'attaquer, de dos si tu peux. Un rôdeur te suivra trois jours. Tu ne le verras pas, je le paie pour ça. Après, ne tombe plus. »";
                Game.Instance.Settings.NoteTraining(Tutorial.Version);
                if (_saves.IsReview)
                {
                    TutorialDid(TutorialAction.Talked);
                    EndReview();
                    return;
                }

                TutorialDid(TutorialAction.Talked);
                _headToGuild = true;
                BeginFirstDays();
                Hud.Flash("FORMATION TERMINÉE", "Ton rang d'aventurier : F.", 2.6);
                break;
            default:
                text = FirstDayTalk(HildaId) ?? (IsOtherHilda ? "« Te revoilà ! Bravo d’être là. Vraiment. Le parchemin t’attend, et moi aussi. J’attendais déjà. »" : null) ?? "« De retour ? J'ai mieux que les mannequins, maintenant : un parchemin qui rejoue ce que tu as croisé dehors. »";
                break;
        }

        RefreshExplorationHud();
        _choiceMenu.Open($"{InstructorName} · maîtresse d'armes", text, () =>
        {
            // Le conseil d'abord : appuyer deux fois sur E ne doit pas passer la formation par mégarde.
            var choices = new List<MenuChoice> { _tutorial.Step == TutorialStep.Spar ? new("EN GARDE", () => Turn(BeginGuidedSpar)) : new("CONSEILS", Advice) };
            if (!_tutorial.IsDone && CanSkipTraining)
            {
                choices.Add(new MenuChoice("PASSER", () =>
                {
                    SkipTutorial();
                    return "« Comme tu voudras. Voilà ton équipement. Un rôdeur te suivra trois jours, sans se montrer. Après, ne tombe plus. Allez, au hall de la guilde. »";
                }, true, "Sauter la formation. Tu reçois tout de suite l'épée et la tenue de départ."));
            }
            else if (_tutorial.IsDone && !IsGuest)
            {
                choices.Add(new MenuChoice("S'ENTRAÎNER", () => Turn(() => OpenPractice()), true, "Le terrain d'essai : choisir une arme et un adversaire déjà croisé, sans rien risquer."));
                choices.Add(new MenuChoice("CHANGER D'ARME", () => Turn(BeginSwapLesson), _loadout.MainHand is not null, "En plein combat, contre un mannequin, avec une arme prêtée."));
                if (FirstStep is not null)
                {
                    choices.Add(GoAlone());
                }
            }

            if (_tutorial.IsDone)
            {
                choices.InsertRange(0, StoryChoices(HildaId, InstructorName));
            }

            return choices;
        }, "banner_training");
    }

    private int _advice;

    private string Advice()
    {
        string[] advice = IsOtherHilda ? new[]
        {
            "« Par-derrière, sans courir : tu frapperas en premier. Bravo d’avance. »",
            "« Un coup préparé, un ennemi coincé, et bravo ! »",
            $"« Une arme en main, l’autre dans le dos : {InputActions.KeyOf(InputActions.SwapWeapon)} les échange. Bravo pour les deux. »",
            "« Un vrai lit efface toute la fatigue. Dors bien. Tu dors très bien. »",
        } : new[]
        {
            "« Approche une bête par-derrière, sans courir : tu frapperas avant elle. »",
            "« Un coup préparé fait mal, mais l'ennemi peut s'écarter. Garde-le pour une proie acculée. »",
            $"« Tes métiers se consultent avec {InputActions.KeyOf(InputActions.Trades)}. Près d'un feu, tu peux cuisiner et préparer des fioles. »",
            "« La potion de soin ? Trouve un maître à l'atelier, ou fouille les ruines. »",
            $"« Une arme en main, une autre dans le dos : {InputActions.KeyOf(InputActions.SwapWeapon)} les échange, même en plein combat. Le coup qui suit porte plus fort. »",
            "« Une pierre, une branche, une poignée de sable : ça ne sert qu'une fois, mais ça sert. »",
            "« Le feu de camp te soigne, mais seul un vrai lit efface toute la fatigue. »",
        };
        return advice[_advice++ % advice.Length];
    }

    private void LendTrainingSword()
    {
        if (Catalog.TrainingWeapon is { } sword)
        {
            _loadout.Acquire(sword.Id);
            _loadout.Equip(sword.Id);
            ShowHeldItems();
            Game.Instance.Audio.Play(Sfx.Equip);
            _toasts.Show(sword.Icon, sword.Name);
        }
    }

    private void Graduate()
    {
        _watcher.Hire(PlaySeconds);
        if (Catalog.TrainingWeapon is { } wooden)
        {
            _loadout.Remove(wooden.Id);
        }

        foreach (WeaponResource weapon in Hero.Weapons)
        {
            _loadout.Acquire(weapon.Id);
            _upkeep.Use(weapon.Id, weapon.Durability, (int)(weapon.Durability * Hero.WeaponWear));
            _toasts.Show(weapon.Icon, weapon.Name, GainColor);
        }

        if (Hero.MainHand is { } main)
        {
            _loadout.Equip(main.Id);
        }

        Game.Instance.Audio.Play(Sfx.LevelUp);
        ShowHeldItems();
    }

    private void SkipTutorial()
    {
        bool dressed = _tutorial.HasPassed(TutorialStep.Report);
        Graduate();
        if (!dressed)
        {
            GiveStartingGear(wear: true);
        }

        _tutorial.Skip();
        _headToGuild = true;
        _heroHp = MaxHeroHp;
        RefreshObjective();
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Choix d'une arme à essayer : elle est prêtée pour un combat, avec toutes ses cartes.</summary>
    private void OpenRack()
    {
        StopWalking();
        Hud.HideNotice();
        _heroView.FaceTowards(_weaponRack!.GlobalPosition);
        _choiceMenu.Open("Râtelier d'essai", "Chaque arme a ses propres cartes et sa façon de jouer. Laquelle essayer sur un mannequin ?", () =>
            Catalog.TrialWeapons.Select(w => new MenuChoice(w.Name.ToUpper(System.Globalization.CultureInfo.CurrentCulture), () =>
            {
                TryWeapon(w);
                return null;
            }, true, w.Description)).ToList(), "banner_training");
    }

    private void TryWeapon(WeaponResource weapon)
    {
        if (_combat is not null)
        {
            return;
        }

        _ownLoadout = _loadout;
        _trialWeapon = weapon;
        _loadout = NewLoadout(new[] { weapon.Id }, weapon.Id, null);
        ShowHeldItems();
        SparWithDummy();
        if (_combat is null)
        {
            ReturnTrialWeapon();
            ShowHeldItems();
            return;
        }

        _objective.Text = $"À l'essai : {weapon.Name}";
        _objective.Visible = true;
    }

    /// <summary>Le joueur retrouve son équipement ; dit si une arme était à l'essai.</summary>
    private bool ReturnTrialWeapon()
    {
        if (_ownLoadout is null)
        {
            return false;
        }

        _loadout = _ownLoadout;
        _ownLoadout = null;
        _trialWeapon = null;
        return true;
    }

    /// <summary>Un combat d'entraînement : le mannequin naît pour l'occasion et disparaît après.</summary>
    private void SparWithDummy()
    {
        if (Catalog.TrainingDummy is not { Visual: { } visual } data || _combat is not null)
        {
            return;
        }

        if (_guidedSpar)
        {
            // Celui-là doit pouvoir rendre un coup avant de tomber.
            data = (MonsterResource)data.Duplicate();
            data.MaxHp = FightLesson.DummyHp;
        }

        UnitView view = UnitView.Create(visual, "TrainingDummy");
        AddChild(view);
        var dummy = new WorldMonster { Data = data, View = view, Home = _heroCell, Cell = _heroCell.Neighbor(HexDirection.West), NetId = _nextNetId++, Hp = data.MaxHp, DisplayName = data.Name };
        if (!TryEngage(heroHasInitiative: true, dummy, training: true))
        {
            view.QueueFree();
            return;
        }

        if (_guidedSpar)
        {
            _objective.Visible = false;
            return;
        }

        _objective.Text = $"Clique une case, ou une carte et sa cible, puis [{InputActions.KeyOf(InputActions.EndTurn)}]";
    }

    /// <summary>Retour d'un combat d'entraînement : PV rendus, aucune conséquence.</summary>
    private void EndSparring(CombatSession session, Combatant hero, Dictionary<Combatant, WorldMonster> dummies)
    {
        _sparring = false;
        _guidedSpar = false;
        // Avant de recréer le héros : il reprend ses propres armes en main.
        bool trial = ReturnTrialWeapon();
        foreach (WorldMonster dummy in dummies.Values)
        {
            dummy.View.QueueFree();
        }

        _heroView.QueueFree();
        _heroView = NewHeroView();
        if (_fistFight)
        {
            EndFistFight(session);
            return;
        }

        if (_duel is { } exam)
        {
            EndDuel(session, exam);
            return;
        }

        if (_trialPlan is not null)
        {
            BringHeroBack(Grid.OnGround(Grid.CellToWorld(HexCoord.Zero) + InstructorOffset + new Vector3(0f, 0f, 2f)));
            ReturnToWorld();
            RefreshObjective();
            EndPractice(session);
            return;
        }

        BringHeroBack(Grid.OnGround(Grid.CellToWorld(HexCoord.Zero) + new Vector3(-3f, 0f, 0.5f)));
        ReturnToWorld();
        if (session.Outcome == CombatOutcome.Victory)
        {
            if (!trial)
            {
                TutorialDid(TutorialAction.WonFight);
            }
        }

        RefreshObjective();
    }
}
