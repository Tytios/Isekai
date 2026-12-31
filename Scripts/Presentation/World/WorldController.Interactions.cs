using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Feel;
using Isekai.Simulation.Town;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.AI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Living;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Interactions de l'exploration : quand le héros est près de quelque chose, la touche
/// se pose dessus, avec un mot ; la touche (ou un clic) ouvre un petit menu de choix, utilisable au clavier.
/// </summary>
public partial class WorldController
{
    private const float TalkReach = 3.6f;

    /// <summary>D'aussi près, « attaquer » lance le combat sans qu'il faille se coller au monstre.</summary>
    private const float AttackReach = 7f;

    /// <summary>Accroupi, on frappe dans le dos : il faut y être.</summary>
    private const float SneakReach = 2.6f;

    /// <summary>D'aussi loin, un contour signale ce qu'on peut ramasser ou utiliser.</summary>
    private const float ContourReach = 14f;

    /// <summary>Ce que fait la touche « interagir » à cet instant, et sur quoi.</summary>
    private sealed record Offer(string Text, System.Action Open, ContourKind Kind, params Node3D[] Targets)
    {
        /// <summary>Secondes à garder la touche appuyée. Parler ou ouvrir un choix : un simple appui suffit.</summary>
        public float Hold { get; init; } = Kind switch { ContourKind.Attack => HoldGauge.Attack, ContourKind.Collect => HoldGauge.Collect, _ => 0f };

        /// <summary>Le seul mot affiché à côté de la touche, tant qu'on n'a pas l'habitude.</summary>
        public string Word { get; init; } = ActionHabits.WordOf(Text);

        /// <summary>Un nom qui reste affiché : une bête et son niveau, un donjon.</summary>
        public string Detail { get; init; } = string.Empty;

        /// <summary>Un nom qui part avec l'habitude : la plante qu'on a déjà cueillie dix fois.</summary>
        public string Lesson { get; init; } = string.Empty;

        /// <summary>Plus fort que soi : le nom s'écrit en rouge.</summary>
        public bool Danger { get; init; }

        /// <summary>Ce qu'on apprend en le faisant : la cueillette s'apprend plante par plante.</summary>
        public string Habit => Lesson.Length > 0 ? $"{Word} {Lesson}" : Word;

        /// <summary>De quoi reconnaître la même proposition d'une image à l'autre.</summary>
        public object Subject => Targets.Length > 0 ? Targets[0] : Text;
    }

    private readonly HoldGauge _hold = new();
    private KeyBadge _keyBadge = null!;

    /// <summary>Les gestes que le héros connaît : leur mot ne s'affiche plus.</summary>
    private readonly ActionHabits _habits = new();

    /// <summary>Touche relâchée trop tôt : on dit de la garder, jusqu'à cette heure.</summary>
    private double _holdTipUntil;

    private readonly Contour _contour = new();
    private ChoiceMenu _choiceMenu = null!;
    private DeathScreen _deathScreen = null!;
    private Offer? _offer;

    private void SetUpInteractions()
    {
        _shownHold = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--hold-ring=", System.StringComparison.Ordinal)) is { } hold ? float.Parse(hold["--hold-ring=".Length..], System.Globalization.CultureInfo.InvariantCulture) : null;
        _choiceMenu = new ChoiceMenu { Name = "ChoiceMenu" };
        AddChild(_choiceMenu);
        _deathScreen = new DeathScreen { Name = "DeathScreen" };
        AddChild(_deathScreen);

        var layer = new CanvasLayer { Name = "WorldPrompt", Layer = 4 };
        AddChild(layer);
        _fightSigns = new FightSigns { Name = "FightSigns" };
        layer.AddChild(_fightSigns);
        _keyBadge = new KeyBadge { Name = "KeyBadge" };
        layer.AddChild(_keyBadge);
        _gauge = new FishingGauge { Name = "FishingGauge" };
        layer.AddChild(_gauge);
        SetUpCompass();
    }

    /// <summary>Une fenêtre est ouverte : le monde attend.</summary>
    private bool MenuOpen => _campMenu.IsOpen || _villageMenu.IsOpen || _bagMenu.IsOpen || _chestMenu?.IsOpen == true || _lootMenu?.IsOpen == true || _pauseMenu.IsOpen || _choiceMenu.IsOpen || _craftMenu.IsOpen || _journalMenu.IsOpen || _meditationMenu.IsOpen || _bestiaryMenu.IsOpen || _skillMenu.IsOpen || _cardMenu.IsOpen || _requestsMenu.IsOpen || _deathScreen.IsOpen || _diceMenu?.IsOpen == true || _fairMenu?.IsOpen == true || Hall?.Board.IsOpen == true || _stage?.IsOpen == true || _worldMap?.IsOpen == true;

    /// <summary>Met à jour l'invite selon ce qui est à portée.</summary>
    private void RefreshOffer()
    {
        if (IsFishing && (_combat is not null || InHamlet || InDen || _riding))
        {
            StopFishing();
        }

        _offer = MenuOpen || _gathering || _waking || _combat is not null || InHamlet ? null : FindOffer();
        // E sert alors à interagir : la caméra ne tourne plus sur cette touche.
        RefreshContours();
        RefreshFightSigns();
        TickHold((float)GetProcessDeltaTime());
        ShowFishingPrompt();
    }

    /// <summary>Option de développement « --hold-ring=0.6 » : le cercle reste rempli jusque-là (captures).</summary>
    private float? _shownHold;

    /// <summary>
    /// La touche gardée appuyée : le cercle se remplit sur la cible. Le monde continue pendant ce temps, et un loup peut
    /// très bien se retourner avant la fin.
    /// </summary>
    private void TickHold(float delta)
    {
        Offer? offer = _offer is { Hold: > 0f } ? _offer : null;
        float before = _hold.Level;
        bool done = _hold.Tick(offer is not null && Input.IsActionPressed(InputActions.Interact), offer?.Subject, offer?.Hold ?? 1f, delta);
        if (offer is not null && !done && before > 0f && before < 0.6f && Input.IsActionJustReleased(InputActions.Interact))
        {
            _holdTipUntil = _time + 2.0;
        }

        if (_offer is not { } shown)
        {
            _keyBadge.Visible = false;
            return;
        }

        Node3D on = shown.Targets.Length > 0 ? shown.Targets[0] : _heroView;
        Vector3 at = on.GlobalPosition + (Vector3.Up * (shown.Kind == ContourKind.Collect ? 0.75f : 1.35f));
        bool known = _habits.Knows(shown.Habit), hasty = shown.Hold > 0f && _time < _holdTipUntil;
        _keyBadge.PlaceOn(Camera, at, _heroView.GlobalPosition, new BadgeLook(
            InputActions.KeyOf(InputActions.Interact),
            hasty ? "Garde la touche" : known ? string.Empty : shown.Word,
            shown.Detail.Length > 0 ? shown.Detail : known ? string.Empty : shown.Lesson,
            shown.Kind switch { ContourKind.Attack => UI.Inks.Ember, ContourKind.Collect => UI.Inks.Gold, _ => UI.Inks.Halo },
            shown.Danger ? UI.Inks.Ember.Lerp(Colors.White, 0.3f) : UI.Inks.Faded.Lerp(Colors.White, 0.35f),
            shown.Hold > 0f ? _shownHold ?? _hold.Level : 0f,
            shown.Hold > 0f));
        if (done && offer is not null)
        {
            _keyBadge.Pop();
            Accept(offer);
        }
    }

    /// <summary>La touche a servi : on retient le geste, puis on le fait.</summary>
    private void Accept(Offer offer)
    {
        _habits.Did(offer.Habit);
        offer.Open();
    }

    /// <summary>Souligne ce qui est à portée de regard, et plus fort ce sur quoi la touche agira.</summary>
    private void RefreshContours()
    {
        var wanted = new Dictionary<Node3D, (ContourKind Kind, bool Strong)>();
        if (_combat is null && !InHamlet)
        {
            Vector3 hero = _heroView.GlobalPosition;
            void Near(Node3D? node, ContourKind kind)
            {
                if (node is not null && node.Visible && Flat2(node.GlobalPosition - hero).Length() <= ContourReach)
                {
                    wanted[node] = (kind, false);
                }
            }

            foreach (GatherSpot spot in _gatherSpots.Values)
            {
                Near(spot.View, ContourKind.Collect);
            }

            Near(_campfire, ContourKind.Use);
            Near(_instructor, ContourKind.Use);
            if (_tutorial.HasPassed(TutorialStep.Report))
            {
                Near(_weaponRack, ContourKind.Use);
            }

            if (_loadout.MainHand is not null)
            {
                _trainingDummies.ForEach(d => Near(d, ContourKind.Use));
            }

            if (_offer is { } offer)
            {
                foreach (Node3D target in offer.Targets)
                {
                    wanted[target] = (offer.Kind, true);
                }
            }
        }

        _contour.Show(wanted);
    }

    private Offer? FindOffer()
    {
        Vector3 hero = _heroView.GlobalPosition;
        float Gap(Vector3 point) => new Vector2(point.X - hero.X, point.Z - hero.Z).Length();
        if (InDen)
        {
            return DenOffer(hero);
        }

        if (DescentOffer() is { } below)
        {
            return below;
        }

        if (InCart)
        {
            return CaravanOffer(hero);
        }

        if (TrainingOffer(hero) is { } lesson)
        {
            return lesson;
        }

        if (JoinOffer(hero) is { } fight)
        {
            return fight;
        }

        if (BrawlOffer(hero) is { } brawl)
        {
            return brawl;
        }

        if (GuestStrikeOffer(hero) is { } strike)
        {
            return strike;
        }

        WorldParty? party = _parties
            .Where(p => p.RemotePeer is null && !p.Busy && p.Members.Any(m => m.View.Visible && Gap(m.View.GlobalPosition) <= TalkReach))
            .OrderBy(p => Escorts(p) ? 1 : 0)
            .FirstOrDefault();
        if (party is not null && !(Escorts(party) && HeroMoving))
        {
            return new Offer($"parler à {party.Data.Name}", () => OpenPartyMenu(party), ContourKind.Use, party.Members.Select(m => m.View).ToArray<Node3D>());
        }

        if (CaravanOffer(hero) is { } caravan)
        {
            return caravan;
        }

        if (LairOffer(hero) is { } lair)
        {
            return lair;
        }

        if (StoryOffer(hero) is { } story)
        {
            return story;
        }

        if (EncounterOffer(hero) is { } encounter)
        {
            return encounter;
        }

        if (TraceOffer(hero) is { } trace)
        {
            return trace;
        }

        if (GateOffer(hero) is { } gate)
        {
            return gate;
        }

        if (HeapOffer(hero) is { } heap)
        {
            return heap;
        }

        if (CarcassOffer(hero) is { } carcass)
        {
            return carcass;
        }

        if (RuinOffer() is { } ruin)
        {
            return ruin;
        }

        if (Gap(Grid.CellToWorld(_camp)) <= CampObstacleRadius + 2f)
        {
            return new Offer("s'arrêter au feu de camp", OpenCamp, ContourKind.Use, _campfire);
        }

        if (ShrineOffer(hero) is { } shrine)
        {
            return shrine;
        }

        if (GatherOffer(hero) is { } harvest)
        {
            return harvest;
        }

        if (FishOffer(hero) is { } catchable)
        {
            return catchable;
        }

        WorldMonster? prey = _monsters
            .Where(m => m.View.Visible && !m.Busy && (!_crouching || Gap(m.View.GlobalPosition) < AttackReach) && m.Cell.DistanceTo(_heroCell) <= 2)
            .OrderBy(m => Gap(m.View.GlobalPosition))
            .FirstOrDefault();
        return prey is null || InCampZone(_heroCell) ? null : AttackOffer(prey, () => Attack(prey));
    }

    /// <summary>Marche jusqu'au groupe, puis engage la conversation.</summary>
    private void ApproachParty(WorldParty party)
    {
        Vector3 at = party.Members[0].View.GlobalPosition;
        Vector3 back = _heroView.GlobalPosition - at;
        back.Y = 0f;
        if (back.Length() <= TalkReach)
        {
            OpenPartyMenu(party);
            return;
        }

        WalkTo(at + back.Normalized() * 2f, () =>
        {
            if (party.Members.Count > 0 && party.Cell.DistanceTo(_heroCell) <= 1)
            {
                OpenPartyMenu(party);
            }
        });
    }

    private void OpenPartyMenu(WorldParty party)
    {
        if (party.Members.Count == 0)
        {
            return;
        }

        StopWalking();
        foreach (PartyMember member in party.Members)
        {
            member.View.FaceTowards(_heroView.GlobalPosition);
        }

        _heroView.FaceTowards(party.Members[0].View.GlobalPosition);
        string members = string.Join(", ", party.Members.Select(m => $"{m.Data.Name} (niv. {m.Data.Level})"));
        _choiceMenu.Open(party.Data.Name, $"{members}\nDes gens {PartyHelp.Describe(party.Data.Temper)} : {PartyHelp.DescribeMood(MoodOf(party))}.\n{Greeting(party)}", () =>
        {
            int price = EscortPrice(party);
            bool cross = BondWith(party.Data.Name) == Affiliation.Rival;
            bool escorting = Escorts(party);
            var choices = new List<MenuChoice>
            {
                new MenuChoice("DEMANDER DES NOUVELLES", () => PartyNews(party)),
                new MenuChoice(
                    escorting ? "ILS VOYAGENT DÉJÀ AVEC TOI" : cross ? "ILS NE VOYAGERONT PAS AVEC TOI" : $"VOYAGER ENSEMBLE  ·  {Coins.Text(price).ToUpperInvariant()}",
                    () => HireParty(party.Data.Name) ?? "« Reviens quand ta bourse sera plus lourde. »",
                    !escorting && !cross && !party.Busy && !IsGuest && _purse.Copper >= price,
                    cross ? "Ils n'ont pas oublié. Panser leurs blessés serait un début." : "Le groupe marche derrière toi et combat à tes côtés pendant dix minutes."),
            };
            if (IsHurt(party) && !party.Busy)
            {
                bool dressing = _itemsById.Values.Any(i => i.IsDressing && _inventory.Count(i.Id) > 0);
                choices.Add(new MenuChoice("PANSER LEURS BLESSÉS  ·  1 BANDAGE", () => TendParty(party), dressing, dressing ? "Ils se battront mieux, et se souviendront de toi." : "Il te faudrait un bandage."));
            }

            return choices;
        });
    }

    private static string Greeting(WorldParty party)
        => party.Busy ? "Ils sont en plein combat !"
            : party.Members.Any(m => m.Hp * 2 < m.Data.MaxHp) ? "« On rentre panser nos blessures. »"
            : "« Bonne chasse, voyageur ! »";

    /// <summary>Ce que le groupe a vu : le monstre le plus proche, ou une ruine pas encore fouillée.</summary>
    private string PartyNews(WorldParty party)
    {
        WorldMonster? near = _monsters.Where(m => !m.Busy).OrderBy(m => m.Cell.DistanceTo(party.Cell)).FirstOrDefault();
        if (near is not null && near.Cell.DistanceTo(party.Cell) <= 6)
        {
            return $"« On a vu {near.DisplayName} (niv. {near.Level}) {Heading(near.Cell)}. »";
        }

        return _ruins.Where(r => !_exploredRuins.Contains(r)).OrderBy(r => r.DistanceTo(_heroCell)).Cast<HexCoord?>().FirstOrDefault() is { } ruin
            ? $"« Il reste des ruines à fouiller {Heading(ruin)}. »"
            : "« Rien à signaler, la région est calme. »";
    }

    /// <summary>Direction d'une dalle vue du héros, en toutes lettres (le nord est en haut de la carte).</summary>
    private string Heading(HexCoord cell, Vector3? from = null)
    {
        Vector3 way = Grid.CellToWorld(cell) - (from ?? _heroView.GlobalPosition);
        string[] names = { "à l'est", "au sud-est", "au sud", "au sud-ouest", "à l'ouest", "au nord-ouest", "au nord", "au nord-est" };
        way.Y = 0f;
        int index = Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(way.Z, way.X) / (Mathf.Tau / 8f)), 8);
        return $"{names[index]}, à {Mathf.RoundToInt(way.Length() / 10f) * 10} m";
    }

    /// <summary>Frapper cette bête : son nom et son niveau restent affichés, en rouge si elle est plus forte.</summary>
    private Offer AttackOffer(WorldMonster prey, System.Action open)
    {
        int gap = prey.Level - _progress.Level;
        string name = $"{prey.DisplayName}  ·  niv. {prey.Level}";
        return new Offer(AttackText(prey), open, ContourKind.Attack, prey.View)
        {
            Word = !_stamina.CanEngage ? "Trop de fatigue" : _crouching && !prey.Awareness.Alerted ? "Surprendre" : "Attaquer",
            Detail = gap >= 3 ? $"{name}  ·  mortel" : name,
            Danger = gap >= 1,
        };
    }

    /// <summary>« attaquer Loup · niv. 3 · plus fort que toi » : tout ce qu'il faut savoir avant de frapper.</summary>
    private string AttackText(WorldMonster monster)
    {
        if (!_stamina.CanEngage)
        {
            return $"{monster.DisplayName} : trop de fatigue pour attaquer";
        }

        int gap = monster.Level - _progress.Level;
        string danger = gap >= 3 ? "danger mortel" : gap >= 1 ? "plus fort que toi" : gap <= -2 ? "facile" : "à ta mesure";
        string verb = _crouching && !monster.Awareness.Alerted ? "frapper par surprise" : "attaquer";
        string nose = _crouching && !monster.Awareness.Alerted && monster.Data.SmellRange > 0f ? "  ·  il a du flair" : string.Empty;
        return $"{verb} {monster.DisplayName}  ·  niv. {monster.Level}  ·  {danger}{nose}";
    }

    /// <summary>Attaque voulue par le joueur : au contact, le combat commence ; sinon le héros y court d'abord.</summary>
    private void Attack(WorldMonster monster)
    {
        if (IsGuest || !_stamina.CanEngage)
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            return;
        }

        _heroView.FaceTowards(monster.View.GlobalPosition);
        // Déjà repéré et chargé : c'est le contact qui décidera, et l'initiative est à qui s'est lancé le premier.
        bool hunted = monster.Awareness.Alerted && TemperOf(monster) == Temperament.Aggressive;
        if (!hunted && Flat2(monster.View.GlobalPosition - _heroView.GlobalPosition).Length() < (_crouching ? SneakReach : AttackReach) && Clash(monster, first: true))
        {
            return;
        }

        if (_crouching && !monster.Awareness.Alerted)
        {
            // La touche est l'attaque, pas une promenade : il bondit, et la bête n'a plus le temps de se retourner.
            _pounced = monster;
            _pounceUntil = _time + PounceSeconds;
        }

        WalkTo(monster.View.GlobalPosition, null, monster);
        MarkGround(monster.View.GlobalPosition, hostile: true);
    }

    /// <summary>Le bond couvre toute la portée où l'on propose de frapper.</summary>
    private const float PounceSpeed = 10f;
    private const double PounceSeconds = 1.2;
    private WorldMonster? _pounced;
    private double _pounceUntil;

    private bool Pouncing => _pounced is not null && _time < _pounceUntil && _chased == _pounced;
}
