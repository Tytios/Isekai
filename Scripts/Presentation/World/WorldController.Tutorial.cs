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
    private static readonly Vector3 InstructorOffset = new(1.6f, 0f, -4.6f);
    private static readonly Vector3[] DummyOffsets = { new(-5.4f, 0f, -4.4f), new(-7.2f, 0f, -2.2f), new(-6.6f, 0f, 0.4f) };

    private static readonly Vector3 RackOffset = new(-2.3f, 0f, -5.9f);

    /// <summary>Recette de la leçon de fabrication.</summary>
    private const string LessonRecipe = "poultice";

    private Tutorial _tutorial = new(TutorialStep.Done);
    private readonly List<Node3D> _trainingDummies = new();
    private UnitView? _instructor;
    private Label3D? _instructorMark;
    private Label _objective = null!;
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
        _objective = new Label { ThemeTypeVariation = "NoticeLabel", Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _objective.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        // Sous le cadre du héros, comme un suivi de quête.
        _objective.OffsetLeft = 30f;
        _objective.OffsetRight = 590f;
        _objective.OffsetTop = 262f;
        _objective.AddThemeFontSizeOverride("font_size", 22);
        _objective.AddThemeColorOverride("font_color", new Color(1f, 0.86f, 0.5f));
        _objective.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.04f, 0.07f));
        _objective.AddThemeConstantOverride("outline_size", 10);
        layer.AddChild(_objective);

        string[] args = OS.GetCmdlineUserArgs();
        if (newGame)
        {
            if (!IsGuest && (args.Contains("--tutorial") || (_saves.IsActive && args.Length == 0)))
            {
                _tutorial = new Tutorial();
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

        ShowHeldItems();
        PlantLesson();
        RefreshObjective();
    }

    /// <summary>Emprise au sol du centre de formation, préau et ballots de paille compris : rien n'y pousse.</summary>
    private Rect2 TrainingFloor()
    {
        Vector3 hall = Grid.CellToWorld(HexCoord.Zero) + HallOffset;
        return new Rect2(hall.X - 7.2f, hall.Z - 4.6f, 14.4f, 9.2f);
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
            Vector3 at = start + offset;
            _obstacles.Add((new Vector2(at.X, at.Z), radius));
            return view;
        }

        Place(Catalog.TrainingHall, HallOffset, 7f, 180f, 0.5f);
        // Le bâtiment est large : une rangée de cercles suit ses murs, le préau reste ouvert.
        for (float x = -5f; x <= 5f; x += 1.25f)
        {
            Vector3 wall = start + HallOffset + new Vector3(x, 0f, -2.2f);
            _obstacles.Add((new Vector2(wall.X, wall.Z), 1.9f));
        }

        foreach (Vector3 offset in DummyOffsets)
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
            _instructor = UnitView.Create(visual, "Instructor");
            Grid.AddChild(_instructor);
            _instructor.GlobalPosition = Grid.OnGround(start + InstructorOffset);
            _instructor.SetLabel(InstructorName, VillageLabelColor);
            _instructor.FaceNow(start);
            _obstacles.Add((new Vector2(_instructor.GlobalPosition.X, _instructor.GlobalPosition.Z), 0.6f));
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

    /// <summary>Une herbe vitale pousse à coup sûr à côté de la cour, pour la leçon de cueillette.</summary>
    private void PlantLesson()
    {
        if (_tutorial.IsDone || _gatherSpots.ContainsKey(HexCoord.Zero) || Catalog.Gathering.FirstOrDefault(n => n.ItemId == "vital_herb") is not { } herb)
        {
            return;
        }

        PlantSpot(HexCoord.Zero, herb, Grid.OnGround(Grid.CellToWorld(HexCoord.Zero) + new Vector3(4.6f, 0f, 0.6f)));
    }

    // ───────────────────────────── Déroulé ─────────────────────────────

    private void TutorialDid(TutorialAction action)
    {
        if (_tutorial.Record(action))
        {
            Game.Instance.Audio.PlayUi(UiSound.Confirm);
            RefreshObjective();
            StockCraftLesson();
            SaveNow();
        }
    }

    /// <summary>Leçon de fabrication : Hilda complète ce qui manque pour la recette.</summary>
    private void StockCraftLesson()
    {
        if (_tutorial.Step != TutorialStep.Craft || Catalog.Recipes.FirstOrDefault(r => r.Id == LessonRecipe) is not { } recipe)
        {
            return;
        }

        foreach ((string id, int count) in recipe.ToRecipe().Ingredients)
        {
            int missing = count - _inventory.Count(id);
            if (missing > 0)
            {
                _inventory.Add(id, missing);
                _toasts.Show(_itemsById.GetValueOrDefault(id)?.Icon, $"{ItemName(id)}  +{missing}");
            }
        }
    }

    private void RefreshObjective()
    {
        string text = _tutorial.Step switch
        {
            TutorialStep.Meet => $"Rejoins {InstructorName} ({InputActions.MoveKeys} ou clic, {InputActions.KeyOf(InputActions.Sprint)} pour courir), puis {InputActions.KeyOf(InputActions.Interact)}",
            TutorialStep.Spar => $"Approche d'un mannequin et combats-le ({InputActions.KeyOf(InputActions.Interact)})",
            TutorialStep.Report => $"Retourne voir {InstructorName}",
            TutorialStep.TryWeapon => $"Essaie une arme du râtelier, devant la halle ({InputActions.KeyOf(InputActions.Interact)})",
            TutorialStep.Craft => $"Ouvre tes métiers ({InputActions.KeyOf(InputActions.Trades)}) et fabrique un cataplasme",
            TutorialStep.Gather => "Cueille l'herbe vitale, à droite de la cour",
            TutorialStep.Dress => $"Ouvre ton sac ({InputActions.KeyOf(InputActions.Bag)}) : porte la ceinture, puis accroches-y le bandage ou le cataplasme",
            TutorialStep.Graduate => $"{InstructorName} a quelque chose pour toi",
            _ when InGuild && _guild.ActiveQuests.Any(q => _guild.IsUnsigned(q.Id)) => $"Fais valider ton papier au comptoir, à droite du tableau ({InputActions.KeyOf(InputActions.Interact)})",
            _ when InGuild && _guild.RankPoints == 0 && !_guild.ActiveQuests.Any() => $"Va au tableau, au fond de la salle, et arrache ta première quête ({InputActions.KeyOf(InputActions.Interact)})",
            _ => FirstDayText(),
        };
        if (_tutorial.Step == TutorialStep.Gather && _gathered.Remove(HexCoord.Zero))
        {
            // Cueillie avant l'heure : l'herbe de la leçon a repoussé.
            RefreshGathering();
        }

        _objective.Text = text;
        _objective.Visible = text.Length > 0 && Hall?.Board.IsOpen != true && _counterView?.Current != true;
        if (_instructorMark is not null)
        {
            _instructorMark.Visible = _tutorial.Step is TutorialStep.Meet or TutorialStep.Report or TutorialStep.Graduate || (FirstStep?.Person == HildaId && _firstDays.IsReady);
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
                text = "« Te voilà enfin. Ton père m'a demandé de ne pas te ménager. Ta mère aussi, mais elle, elle souriait. Prends cette épée de bois. À chaque tour, tu dépenses des points de décision pour bouger et jouer tes cartes. Compose ton tour, puis valide. Va corriger un mannequin. »";
                TutorialDid(TutorialAction.Talked);
                break;
            case TutorialStep.Spar:
                text = "« Les mannequins, à gauche de la cour. Ils ne mordent pas. Enfin, presque. »";
                break;
            case TutorialStep.Report:
                GiveStartingGear(wear: false);
                Game.Instance.Audio.Play(Sfx.Equip);
                Catalog.StartingGear.ToList().ForEach(i => _toasts.Show(i.Icon, i.Name));
                text = "« Pas mal. Retiens ceci : personne ici ne t'enferme dans une voie. Tes cartes viennent des armes que tu portes ; change d'arme, change de style, mêle-les. Et on peut manier l'épée le matin et l'alambic le soir. Voilà ta tenue. Et ne me crois pas sur parole : prends une arme au râtelier, là, à côté, et essaie-la. »";
                TutorialDid(TutorialAction.Talked);
                break;
            case TutorialStep.TryWeapon:
                text = "« Le râtelier, devant la halle. Bâton, hache, dague, arc : prends ce qui t'attire, et rends-le après. »";
                break;
            case TutorialStep.Craft:
                StockCraftLesson();
                text = $"« Deux brins d'herbe vitale, un peu de fibre : de quoi faire un cataplasme. Ouvre tes métiers avec {InputActions.KeyOf(InputActions.Trades)}. Celui-ci se prépare n'importe où ; pour d'autres, il faudra un feu ou un atelier. »";
                break;
            case TutorialStep.Gather:
                text = "« Un aventurier qui sait se soigner vit plus longtemps. L'herbe vitale, à droite de la cour. C'est la seule plante que tu sauras reconnaître au début ; les autres viendront avec la pratique. »";
                break;
            case TutorialStep.Dress:
                text = "« Ouvre ton sac et habille-toi. Accroche le bandage à ta ceinture : en combat, il devient une carte, à part de ta main. Une seule sacoche pour l'instant… une meilleure ceinture en offrira plus. »";
                break;
            case TutorialStep.Graduate:
                Graduate();
                text = $"« Rends-moi ce bout de bois. Celle-ci est en acier : ébréchée, mal équilibrée, mais elle est à toi. Viens, je te mène au hall de la guilde : c'est là qu'on trouve du travail. Dehors, une bête cernée de rouge est à ta portée : {InputActions.KeyOf(InputActions.Interact)} pour l'attaquer, et de dos tu frapperas en premier. Et si tu tombes, quelqu'un te ramassera. En général. »";
                TutorialDid(TutorialAction.Talked);
                _headToGuild = true;
                BeginFirstDays();
                Hud.Flash("FORMATION TERMINÉE", "Tu es un aventurier de rang F.", 2.6);
                break;
            default:
                text = FirstDayTalk(HildaId) ?? "« De retour ? Les mannequins sont toujours là. Et j'ai mieux, maintenant : un parchemin qui rejoue ce que tu as croisé dehors. »";
                break;
        }

        RefreshExplorationHud();
        _choiceMenu.Open($"{InstructorName} · maîtresse d'armes", text, () =>
        {
            // Le conseil d'abord : appuyer deux fois sur E ne doit pas passer la formation par mégarde.
            var choices = new List<MenuChoice> { new("DES CONSEILS ?", Advice) };
            if (!_tutorial.IsDone)
            {
                choices.Add(new MenuChoice("JE CONNAIS DÉJÀ LE MÉTIER : PASSER LA FORMATION", () =>
                {
                    SkipTutorial();
                    return "« Comme tu voudras. Voilà ton équipement. Je te dépose au hall de la guilde ; ne me fais pas honte. »";
                }, true, "Tu reçois tout de suite l'épée et la tenue de départ."));
            }
            else if (!IsGuest)
            {
                choices.Add(new MenuChoice("LE TERRAIN D'ESSAI", () => Turn(() => OpenPractice()), true, "Choisir une arme et un adversaire déjà croisé, sans rien risquer."));
                choices.Add(new MenuChoice("MONTRE-MOI COMMENT CHANGER D'ARME EN PLEIN COMBAT", () => Turn(BeginSwapLesson), _loadout.MainHand is not null, "Contre un mannequin, avec une arme prêtée."));
                if (FirstStep is not null)
                {
                    choices.Add(GoAlone());
                }
            }

            return choices;
        }, "banner_training");
    }

    private int _advice;

    private string Advice()
    {
        string[] advice =
        {
            "« Approche une bête par derrière, sans courir : tu frapperas la première. »",
            "« Un coup préparé fait mal, mais l'ennemi peut s'écarter. Garde-le pour une proie acculée. »",
            $"« Tes métiers se consultent avec {InputActions.KeyOf(InputActions.Trades)}. Près d'un feu, tu peux cuisiner et préparer des fioles. »",
            "« La recette de la potion de soin se mérite : deviens bon alchimiste, trouve un maître à l'atelier, ou fouille les ruines. »",
            $"« Une arme en main, une autre dans le dos : {InputActions.KeyOf(InputActions.SwapWeapon)} les échange, même en plein combat. Le coup qui suit porte plus fort. »",
            "« Une pierre, une branche, une poignée de sable : on trouve toujours quelque chose par terre. Ça ne sert qu'une fois, mais ça sert. »",
            "« Le feu de camp te soigne, mais seule l'auberge efface toute la fatigue. »",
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
        if (Catalog.TrainingWeapon is { } wooden)
        {
            _loadout.Remove(wooden.Id);
        }

        foreach (WeaponResource weapon in Hero.Weapons)
        {
            _loadout.Acquire(weapon.Id);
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

        _objective.Text = $"À l'essai : {weapon.Name}. {weapon.Description}";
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

        UnitView view = UnitView.Create(visual, "TrainingDummy");
        AddChild(view);
        var dummy = new WorldMonster { Data = data, View = view, Home = _heroCell, Cell = _heroCell.Neighbor(HexDirection.West), NetId = _nextNetId++, Hp = data.MaxHp, DisplayName = data.Name };
        if (!TryEngage(heroHasInitiative: true, dummy, training: true))
        {
            view.QueueFree();
            return;
        }

        _objective.Text = "Clique une case pour bouger, une carte puis sa cible, et VALIDE ton tour";
    }

    /// <summary>Retour d'un combat d'entraînement : PV rendus, aucune conséquence.</summary>
    private void EndSparring(CombatSession session, Combatant hero, Dictionary<Combatant, WorldMonster> dummies)
    {
        _sparring = false;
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
            TutorialDid(trial ? TutorialAction.TriedWeapon : TutorialAction.WonFight);
        }

        RefreshObjective();
    }
}
