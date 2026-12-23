using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.AI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Interactions de l'exploration : quand le héros est près de quelque chose, une invite « E : … »
/// apparaît ; la touche (ou un clic) ouvre un petit menu de choix, utilisable au clavier.
/// </summary>
public partial class WorldController
{
    private const float TalkReach = 3.6f;

    private ChoiceMenu _choiceMenu = null!;
    private Label _worldPrompt = null!;
    private (string Text, System.Action Open)? _offer;

    private void SetUpInteractions()
    {
        _choiceMenu = new ChoiceMenu { Name = "ChoiceMenu" };
        AddChild(_choiceMenu);

        var layer = new CanvasLayer { Name = "WorldPrompt", Layer = 4 };
        AddChild(layer);
        _worldPrompt = new Label { HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
        _worldPrompt.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _worldPrompt.OffsetTop = -130f;
        _worldPrompt.OffsetBottom = -90f;
        _worldPrompt.AddThemeFontSizeOverride("font_size", 26);
        _worldPrompt.AddThemeColorOverride("font_color", new Color(1f, 0.86f, 0.5f));
        _worldPrompt.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.04f, 0.07f));
        _worldPrompt.AddThemeConstantOverride("outline_size", 10);
        layer.AddChild(_worldPrompt);
    }

    /// <summary>Une fenêtre est ouverte : le monde attend.</summary>
    private bool MenuOpen => _campMenu.IsOpen || _villageMenu.IsOpen || _bagMenu.IsOpen || _pauseMenu.IsOpen || _choiceMenu.IsOpen || _craftMenu.IsOpen;

    /// <summary>Met à jour l'invite selon ce qui est à portée.</summary>
    private void RefreshOffer()
    {
        _offer = MenuOpen || _combat is not null || InHamlet ? null : FindOffer();
        _worldPrompt.Visible = _offer is not null;
        _worldPrompt.Text = _offer is { } offer ? $"{InputActions.KeyOf(InputActions.Interact)} : {offer.Text.ToUpperInvariant()}" : string.Empty;
        // E sert alors à interagir : la caméra ne tourne plus sur cette touche.
        CameraRig.InteractKeyTaken = _offer is not null;
    }

    private (string Text, System.Action Open)? FindOffer()
    {
        Vector3 hero = _heroView.GlobalPosition;
        float Gap(Vector3 point) => new Vector2(point.X - hero.X, point.Z - hero.Z).Length();
        if (TrainingOffer(hero) is { } lesson)
        {
            return lesson;
        }

        WorldParty? party = _parties
            .Where(p => p.RemotePeer is null && p.Members.Any(m => m.View.Visible && Gap(m.View.GlobalPosition) <= TalkReach))
            .OrderBy(p => Escorts(p) ? 1 : 0)
            .FirstOrDefault();
        if (party is not null && !(Escorts(party) && HeroMoving))
        {
            return ($"parler à {party.Data.Name}", () => OpenPartyMenu(party));
        }

        if (Gap(Grid.CellToWorld(_camp)) <= CampObstacleRadius + 2f)
        {
            return ("s'arrêter au feu de camp", OpenCamp);
        }

        if (GatherOffer(hero) is { } harvest)
        {
            return harvest;
        }

        WorldMonster? prey = _monsters
            .Where(m => m.View.Visible && !m.Busy && m.Cell.DistanceTo(_heroCell) <= 2)
            .OrderBy(m => Gap(m.View.GlobalPosition))
            .FirstOrDefault();
        return prey is null || InCampZone(_heroCell) ? null : ($"observer {prey.DisplayName}", () => OpenMonsterMenu(prey));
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
        _choiceMenu.Open(party.Data.Name, $"{members}\n{Greeting(party)}", () =>
        {
            int price = party.Members.Count * EscortPricePerMember;
            bool escorting = Escorts(party);
            return new[]
            {
                new MenuChoice("DEMANDER DES NOUVELLES", () => PartyNews(party)),
                new MenuChoice(
                    escorting ? "ILS VOYAGENT DÉJÀ AVEC TOI" : $"VOYAGER ENSEMBLE  ·  {price} COURONNES",
                    () => HireParty(party.Data.Name) ?? "« Reviens quand ta bourse sera plus lourde. »",
                    !escorting && !party.Busy && !IsGuest && _purse.Gold >= price,
                    "Le groupe marche derrière toi et combat à tes côtés pendant dix minutes."),
            };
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
    private string Heading(HexCoord cell)
    {
        Vector3 way = Grid.CellToWorld(cell) - _heroView.GlobalPosition;
        string[] names = { "à l'est", "au sud-est", "au sud", "au sud-ouest", "à l'ouest", "au nord-ouest", "au nord", "au nord-est" };
        int index = Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(way.Z, way.X) / (Mathf.Tau / 8f)), 8);
        return $"{names[index]}, à {Mathf.RoundToInt(way.Length() / 10f) * 10} pas";
    }

    private void OpenMonsterMenu(WorldMonster monster)
    {
        StopWalking();
        _heroView.FaceTowards(monster.View.GlobalPosition);
        int gap = monster.Level - _progress.Level;
        string danger = gap >= 3 ? "Bien plus fort que toi : tu risques la mort." : gap >= 1 ? "Plus fort que toi : prudence." : gap <= -2 ? "Il n'a aucune chance." : "Un adversaire à ta mesure.";
        string mood = TemperOf(monster) switch
        {
            Temperament.Timid => "Craintif : il détalera s'il te voit. Approche-le par derrière, sans courir.",
            Temperament.Placid => "Paisible : il t'ignore tant que tu le laisses en paix.",
            _ => "Agressif : il te chargera s'il te repère. Par derrière, tu frappes le premier.",
        };
        bool close = Flat2(monster.View.GlobalPosition - _heroView.GlobalPosition).Length() < ContactReach * 1.6f;
        _choiceMenu.Open($"{monster.DisplayName} · niv. {monster.Level}", $"PV {monster.Hp} / {monster.MaxHp}. {danger}\n{mood}", () => new[]
        {
            new MenuChoice(close ? "ATTAQUER" : "ALLER L'ATTAQUER", () =>
            {
                if (close)
                {
                    TryEngage(heroHasInitiative: true, monster);
                }
                else
                {
                    WalkTo(monster.View.GlobalPosition, null, monster);
                }

                return null;
            }, !IsGuest && _stamina.CanEngage, close ? "Tu gardes l'initiative." : "Tu marches droit sur lui : gare à son regard."),
        });
    }
}
