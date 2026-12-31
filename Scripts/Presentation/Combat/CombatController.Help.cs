using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Presentation.World;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Controls;
using Isekai.Simulation.Network;

namespace Isekai.Presentation.Combat;

/// <summary>Un groupe voisin propose de se joindre au combat.</summary>
/// <param name="Party">Nom du groupe.</param>
/// <param name="Text">Qui ils sont, et ce qu'ils attendent en retour.</param>
/// <param name="Join">Les fait entrer dans le combat ; renvoie les nouveaux combattants.</param>
/// <param name="Refuse">Le joueur décline.</param>
public sealed record HelpOffer(string Party, string Text, Func<IReadOnlyList<Combatant>> Join, Action Refuse);

/// <summary>
/// Renforts pendant la préparation (§8.1, §10) : tant que le combat n'est pas lancé, des groupes
/// peuvent proposer leur aide. Sans réponse du joueur, elle est acceptée au lancement.
/// </summary>
public partial class CombatController
{
    /// <summary>Temps (s) entre le début de la préparation et la première proposition, puis entre deux.</summary>
    private const double OfferDelay = 1.6;

    private readonly Queue<HelpOffer> _comingOffers = new();
    private HelpOffer? _offer;
    private double _nextOfferIn = OfferDelay;
    private PanelContainer? _offerPanel;
    private Label _offerTitle = null!;
    private Label _offerText = null!;
    private Label _offerDefault = null!;

    /// <summary>Une proposition attend la réponse du joueur.</summary>
    public bool HasOffer => _offer is not null;

    /// <summary>Sondes : lance le combat sans attendre, comme la fin du sablier.</summary>
    public void SkipPreparation() => FinishPreparation(force: true);

    /// <summary>Sondes : anime ce qui vient d'arriver dans le combat.</summary>
    public void Wake()
    {
        _awaitingPlayer = false;
        Pump();
    }

    /// <summary>Durée de la préparation (null : celle des règles).</summary>
    public double? PreparationSeconds { get; set; }

    /// <summary>Propositions d'aide, présentées une à une pendant la préparation.</summary>
    public IEnumerable<HelpOffer> HelpOffers
    {
        init
        {
            foreach (HelpOffer offer in value)
            {
                _comingOffers.Enqueue(offer);
            }
        }
    }

    private void TickOffers(double delta)
    {
        if (_offer is not null)
        {
            _offerDefault.Text = $"Sans réponse, ils viendront dans {Math.Max(0, Math.Ceiling(_preparationLeft)):0} s.";
            return;
        }

        _nextOfferIn -= delta;
        if (_comingOffers.Count > 0 && _nextOfferIn <= 0)
        {
            _offer = _comingOffers.Dequeue();
            ShowOffer(_offer);
        }
    }

    private void ShowOffer(HelpOffer offer)
    {
        if (_offerPanel is null)
        {
            BuildOfferPanel();
        }

        _offerTitle.Text = $"{offer.Party.ToUpperInvariant()} PROPOSE SON AIDE";
        NameOfferButtons();
        _offerText.Text = offer.Text;
        _offerPanel!.Visible = true;
        _offerPanel.Modulate = Colors.White with { A = 0f };
        _offerPanel.CreateTween().TweenProperty(_offerPanel, "modulate:a", 1f, 0.2);
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Log.Info(LogCategory, $"{offer.Party} propose son aide.");
    }

    private readonly List<(Button Button, bool Accept)> _offerButtons = new();

    /// <summary>Les deux réponses, avec la touche ou le bouton qui les donne.</summary>
    private void NameOfferButtons()
    {
        foreach ((Button button, bool accept) in _offerButtons)
        {
            string key = InputActions.OnPad ? Game.Instance.Pad.NameOf(Isekai.Simulation.Controls.PadContext.Offer, accept ? PadOrder.Accept : PadOrder.Refuse) : accept ? "1" : "2";
            button.Text = $"{key} : {(accept ? "ACCEPTER" : "REFUSER")}";
        }
    }

    private void BuildOfferPanel()
    {
        var layer = new CanvasLayer { Name = "HelpOffer", Layer = 5 };
        AddChild(layer);
        var place = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        place.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        place.AddThemeConstantOverride("margin_top", 128);
        layer.AddChild(place);
        _offerPanel = new PanelContainer
        {
            ThemeTypeVariation = "SystemWindow",
            CustomMinimumSize = new Vector2(620, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
        };
        place.AddChild(_offerPanel);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        _offerPanel.AddChild(box);
        _offerTitle = new Label { ThemeTypeVariation = "SectionLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _offerText = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _offerDefault = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_offerTitle);
        box.AddChild(_offerText);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 14);
        box.AddChild(row);
        box.AddChild(_offerDefault);
        _offerButtons.Clear();
        foreach ((string text, bool accept) in new[] { ("1 : ACCEPTER", true), ("2 : REFUSER", false) })
        {
            // Sans focus : Entrée et Espace gardent leur rôle dans le combat.
            var button = new Button { Text = text, CustomMinimumSize = new Vector2(220, 44), FocusMode = Control.FocusModeEnum.None }.WithGlyph();
            button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
            button.Pressed += () => AnswerOffer(accept);
            row.AddChild(button);
            _offerButtons.Add((button, accept));
        }

        WindowDressing.Dress(_offerPanel, WindowDressing.Look.Note);
    }

    private bool HandleOfferKey(InputEvent inputEvent)
    {
        if (_offer is null || inputEvent is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return false;
        }

        bool? answer = key.PhysicalKeycode switch
        {
            Key.Key1 or Key.Kp1 => true,
            Key.Key2 or Key.Kp2 => false,
            _ => null,
        };
        if (answer is not { } accept)
        {
            return false;
        }

        AnswerOffer(accept);
        return true;
    }

    /// <summary>Réponse du joueur à la proposition affichée.</summary>
    public void AnswerOffer(bool accept)
    {
        if (_offer is not { } offer)
        {
            return;
        }

        _offer = null;
        _nextOfferIn = OfferDelay;
        if (_offerPanel is not null)
        {
            _offerPanel.Visible = false;
        }

        Log.Info(LogCategory, $"Aide de {offer.Party} {(accept ? "acceptée" : "refusée")}.");
        if (!accept)
        {
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            offer.Refuse();
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        foreach (Combatant newcomer in offer.Join())
        {
            // L'autre écran les voit arriver aussi (il sait déjà après qui ils jouent : juste avant eux dans l'ordre).
            Link?.Send(new FightJoinMessage(FighterSheet.Of(newcomer), _session.Combatants[IndexIn(_session, newcomer) - 1].Id));
            // Ils arrivent en courant depuis le bord du terrain, du côté du héros.
            UnitView view = _views[newcomer];
            Vector3 place = _grid.CellToWorld(newcomer.Position);
            Vector3 back = place - _grid.CellToWorld(_session.EnemiesOf(_hero).First().Position);
            view.SnapTo(place + (back.Normalized() * 5f));
            view.FaceNow(place);
            _ = view.MoveAlong(new[] { place }, WalkSpeed * 1.6f);
        }

        RefreshLabels();
        RefreshEnemies();
        RefreshInitiative(null);
    }

    /// <summary>Le combat se lance : une proposition restée sans réponse est acceptée.</summary>
    private void SettleOffers(bool all)
    {
        AnswerOffer(accept: true);
        while (all && _comingOffers.Count > 0)
        {
            _offer = _comingOffers.Dequeue();
            AnswerOffer(accept: true);
        }

        _comingOffers.Clear();
    }
}
