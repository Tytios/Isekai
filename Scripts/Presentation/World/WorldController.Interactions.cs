using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Town;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.AI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Interactions de l'exploration : quand le héros est près de quelque chose, une invite « E : … »
/// apparaît ; la touche (ou un clic) ouvre un petit menu de choix, utilisable au clavier.
/// </summary>
public partial class WorldController
{
    private const float TalkReach = 3.6f;

    /// <summary>D'aussi près, « attaquer » lance le combat sans qu'il faille se coller au monstre.</summary>
    private const float AttackReach = 7f;

    /// <summary>D'aussi loin, un contour signale ce qu'on peut ramasser ou utiliser.</summary>
    private const float ContourReach = 14f;

    /// <summary>Ce que fait la touche « interagir » à cet instant, et sur quoi.</summary>
    private sealed record Offer(string Text, System.Action Open, ContourKind Kind, params Node3D[] Targets);

    private readonly Contour _contour = new();
    private ChoiceMenu _choiceMenu = null!;
    private DeathScreen _deathScreen = null!;
    private Label _worldPrompt = null!;
    private Offer? _offer;

    private void SetUpInteractions()
    {
        _choiceMenu = new ChoiceMenu { Name = "ChoiceMenu" };
        AddChild(_choiceMenu);
        _deathScreen = new DeathScreen { Name = "DeathScreen" };
        AddChild(_deathScreen);

        var layer = new CanvasLayer { Name = "WorldPrompt", Layer = 4 };
        AddChild(layer);
        _worldPrompt = new Label { HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
        _worldPrompt.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _worldPrompt.OffsetTop = -130f;
        _worldPrompt.OffsetBottom = -90f;
        _worldPrompt.AddThemeFontSizeOverride("font_size", 26);
        _worldPrompt.AddThemeColorOverride("font_color", UI.Inks.Gold);
        _worldPrompt.AddThemeColorOverride("font_outline_color", UI.Inks.Outline);
        _worldPrompt.AddThemeConstantOverride("outline_size", 10);
        layer.AddChild(_worldPrompt);
    }

    /// <summary>Une fenêtre est ouverte : le monde attend.</summary>
    private bool MenuOpen => _campMenu.IsOpen || _villageMenu.IsOpen || _bagMenu.IsOpen || _pauseMenu.IsOpen || _choiceMenu.IsOpen || _craftMenu.IsOpen || _journalMenu.IsOpen || _meditationMenu.IsOpen || _bestiaryMenu.IsOpen || _cardMenu.IsOpen || _requestsMenu.IsOpen || _deathScreen.IsOpen || _diceMenu?.IsOpen == true || Hall?.Board.IsOpen == true || _stage?.IsOpen == true || _worldMap?.IsOpen == true;

    /// <summary>Met à jour l'invite selon ce qui est à portée.</summary>
    private void RefreshOffer()
    {
        _offer = MenuOpen || _gathering || _combat is not null || InHamlet ? null : FindOffer();
        _worldPrompt.Visible = _offer is not null;
        _worldPrompt.Text = _offer is { } offer ? $"{InputActions.KeyOf(InputActions.Interact)} : {offer.Text.ToUpperInvariant()}" : string.Empty;
        // E sert alors à interagir : la caméra ne tourne plus sur cette touche.
        CameraRig.InteractKeyTaken = _offer is not null;
        RefreshContours();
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

        if (GatherOffer(hero) is { } harvest)
        {
            return harvest;
        }

        WorldMonster? prey = _monsters
            .Where(m => m.View.Visible && !m.Busy && m.Cell.DistanceTo(_heroCell) <= 2)
            .OrderBy(m => Gap(m.View.GlobalPosition))
            .FirstOrDefault();
        return prey is null || InCampZone(_heroCell) ? null : new Offer(AttackText(prey), () => Attack(prey), ContourKind.Attack, prey.View);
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
            int price = party.Members.Count * EscortPricePerMember;
            bool escorting = Escorts(party);
            var choices = new List<MenuChoice>
            {
                new MenuChoice("DEMANDER DES NOUVELLES", () => PartyNews(party)),
                new MenuChoice(
                    escorting ? "ILS VOYAGENT DÉJÀ AVEC TOI" : $"VOYAGER ENSEMBLE  ·  {Coins.Text(price).ToUpperInvariant()}",
                    () => HireParty(party.Data.Name) ?? "« Reviens quand ta bourse sera plus lourde. »",
                    !escorting && !party.Busy && !IsGuest && _purse.Copper >= price,
                    "Le groupe marche derrière toi et combat à tes côtés pendant dix minutes."),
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
        return $"{names[index]}, à {Mathf.RoundToInt(way.Length() / 10f) * 10} pas";
    }

    /// <summary>« attaquer Loup · niv. 3 · plus fort que toi » : tout ce qu'il faut savoir avant de frapper.</summary>
    private string AttackText(WorldMonster monster)
    {
        if (!_stamina.CanEngage)
        {
            return $"{monster.DisplayName} : tu es trop épuisé pour attaquer";
        }

        int gap = monster.Level - _progress.Level;
        string danger = gap >= 3 ? "danger mortel" : gap >= 1 ? "plus fort que toi" : gap <= -2 ? "facile" : "à ta mesure";
        return $"attaquer {monster.DisplayName}  ·  niv. {monster.Level}  ·  {danger}";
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
        if (Flat2(monster.View.GlobalPosition - _heroView.GlobalPosition).Length() < AttackReach && TryEngage(heroHasInitiative: true, monster))
        {
            return;
        }

        WalkTo(monster.View.GlobalPosition, null, monster);
        MarkGround(monster.View.GlobalPosition, hostile: true);
    }
}
