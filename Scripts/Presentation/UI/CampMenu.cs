using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>
/// Fenêtre du feu de camp, le lieu sûr de la vertical slice (notes de conception §7.1, §7.2) :
/// se reposer, composer son deck parmi les cartes disponibles, et choisir la branche
/// d'évolution des cartes prêtes à évoluer. Construite en code, aux couleurs de la charte.
/// </summary>
/// <remarks>
/// La fenêtre ne garde aucun état : elle lit la progression du héros et se reconstruit après
/// chaque action. Les règles (emplacements, unicité, niveau requis) sont celles de
/// <see cref="HeroProgress"/> ; un refus joue simplement le son d'erreur.
/// </remarks>
public partial class CampMenu : CanvasLayer
{
    private const float CardWidth = 158f;
    private const float CardHeight = 250f;

    private static readonly Color XpColor = new(0.247f, 0.663f, 1f);
    private static readonly Color ReadyColor = new(1f, 0.78f, 0.3f);

    private HeroProgress _progress = null!;
    private IReadOnlyDictionary<string, CardResource> _cards = null!;
    private Func<(int Hp, int MaxHp)> _health = null!;
    private Stamina _stamina = null!;
    private Func<string?> _rest = null!;
    private Func<string, string?> _canAdd = _ => null;
    private Label _notice = null!;
    private Label _title = null!;
    private Label _help = null!;
    private Button _leaveButton = null!;

    // Consultation seule (écran Deck, §7.12) : on voit ses cartes partout, on ne compose le deck
    // qu'au feu de camp.
    private bool _readOnly;

    private Label _summary = null!;
    private GridContainer _grid = null!;
    private VBoxContainer _evolutionBox = null!;
    private Button _restButton = null!;
    private HBoxContainer _bag = null!;
    private Inventory _inventory = new();
    private IReadOnlyDictionary<string, ItemResource> _items = new Dictionary<string, ItemResource>();

    /// <summary>Le joueur quitte le camp.</summary>
    public event Action? Closed;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 5;
        Visible = false;

        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.08f, 0.72f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(1080, 0) };
        center.AddChild(window);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        window.AddChild(box);

        _title = new Label { Text = "[ FEU DE CAMP ]", ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_title);
        box.AddChild(new HSeparator());

        _summary = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_summary);
        _help = new Label
        {
            ThemeTypeVariation = "MutedLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        box.AddChild(_help);

        var gridCenter = new CenterContainer();
        _grid = new GridContainer { Columns = 6 };
        _grid.AddThemeConstantOverride("h_separation", 12);
        _grid.AddThemeConstantOverride("v_separation", 12);
        gridCenter.AddChild(_grid);
        box.AddChild(gridCenter);

        _evolutionBox = new VBoxContainer { Visible = false };
        _evolutionBox.AddThemeConstantOverride("separation", 10);
        box.AddChild(_evolutionBox);

        // Sac : le butin rapporté des combats (sans usage pour l'instant, §10).
        _bag = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _bag.AddThemeConstantOverride("separation", 18);
        box.AddChild(_bag);

        _notice = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, Modulate = ReadyColor, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_notice);

        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        actions.AddThemeConstantOverride("separation", 24);
        _restButton = new Button { Text = "SE REPOSER", CustomMinimumSize = new Vector2(240, 0), FocusMode = Control.FocusModeEnum.None };
        _restButton.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Confirm);
            _notice.Text = _rest() ?? string.Empty;
            Refresh();
        };
        _leaveButton = new Button { Text = "PARTIR", CustomMinimumSize = new Vector2(240, 0), FocusMode = Control.FocusModeEnum.None };
        _leaveButton.Pressed += Close;
        actions.AddChild(_restButton);
        actions.AddChild(_leaveButton);
        box.AddChild(actions);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && inputEvent.IsActionPressed(InputActions.Cancel))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <param name="progress">Progression du héros (deck, cartes, niveau).</param>
    /// <param name="cards">Toutes les cartes connues, par identifiant (évolutions comprises).</param>
    /// <param name="health">PV actuels et maximum du héros.</param>
    /// <param name="stamina">Endurance du héros (fatigue, §7.8).</param>
    /// <param name="rest">Action de repos (soigne le héros et récupère de la fatigue) ; renvoie un message éventuel (attaque nocturne).</param>
    /// <param name="inventory">Sac du héros.</param>
    /// <param name="items">Objets connus, par identifiant (nom, icône).</param>
    /// <param name="canAdd">Motif du refus d'ajouter une carte au deck (équipement), ou <c>null</c>.</param>
    /// <param name="readOnly">Écran Deck : consultation seule, hors du feu de camp.</param>
    public void Open(HeroProgress progress, IReadOnlyDictionary<string, CardResource> cards, Func<(int Hp, int MaxHp)> health, Stamina stamina, Func<string?> rest, Inventory inventory, IReadOnlyDictionary<string, ItemResource> items, Func<string, string?>? canAdd = null, bool readOnly = false)
    {
        _readOnly = readOnly;
        _title.Text = readOnly ? "[ DECK ]" : "[ FEU DE CAMP ]";
        _help.Text = readOnly
            ? "Consultation : ton deck se compose au feu de camp (clique sur le feu, sur la carte du monde). La jauge bleue montre l'XP de chaque carte."
            : "Clique une carte pour l'ajouter au deck ou l'en retirer. Seules les cartes emportées gagnent de l'expérience.";
        _restButton.Visible = !readOnly;
        _leaveButton.Text = readOnly ? "FERMER" : "PARTIR";
        _canAdd = canAdd ?? (_ => null);
        _inventory = inventory;
        _items = items;
        _progress = progress;
        _cards = cards;
        _health = health;
        _stamina = stamina;
        _rest = rest;
        _notice.Text = string.Empty;
        _evolutionBox.Visible = false;
        Visible = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Refresh();
    }

    private void Close()
    {
        if (!Visible)
        {
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        Visible = false;
        Closed?.Invoke();
    }

    private void Refresh()
    {
        (int hp, int maxHp) = _health();
        string xp = _progress.NextLevelXp is { } next ? $"XP {_progress.Xp} / {next}" : "XP max";
        _summary.Text = $"NIVEAU {_progress.Level}  ·  {xp}  ·  PV {hp} / {maxHp}  ·  ENDURANCE {_stamina.Current} / {_stamina.Max}  ·  DECK {_progress.Deck.Count} / {_progress.DeckSlots}";
        // Le campement ne remonte l'endurance que jusqu'à son plafond (moins bien que l'auberge).
        bool rested = hp >= maxHp && _stamina.Current >= System.Math.Min(_stamina.Max, _stamina.Rules.CampRestStamina);
        _restButton.Disabled = rested;
        _restButton.Text = rested ? "REPOSÉ" : "SE REPOSER";

        RefreshBag();

        foreach (Node child in _grid.GetChildren())
        {
            child.QueueFree();
        }

        foreach (string cardId in _progress.Collection)
        {
            if (_cards.TryGetValue(cardId, out CardResource? card))
            {
                _grid.AddChild(BuildCardEntry(card));
            }
        }
    }

    /// <summary>Ligne du sac : icône et quantité de chaque objet (nom et description en infobulle).</summary>
    private void RefreshBag()
    {
        foreach (Node child in _bag.GetChildren())
        {
            child.QueueFree();
        }

        _bag.AddChild(new Label { Text = "SAC", ThemeTypeVariation = "MutedLabel", VerticalAlignment = VerticalAlignment.Center });
        if (_inventory.Items.Count == 0)
        {
            _bag.AddChild(new Label { Text = "vide : les monstres vaincus laissent parfois un butin", ThemeTypeVariation = "MutedLabel", VerticalAlignment = VerticalAlignment.Center });
            return;
        }

        foreach ((string id, int count) in _inventory.Items)
        {
            _items.TryGetValue(id, out ItemResource? item);
            var entry = new HBoxContainer { TooltipText = item is null ? id : $"{item.Name}\n{item.Description}", MouseFilter = Control.MouseFilterEnum.Pass };
            entry.AddThemeConstantOverride("separation", 6);
            if (item?.Icon is { } icon)
            {
                entry.AddChild(new TextureRect
                {
                    Texture = icon,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    CustomMinimumSize = new Vector2(40, 40),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                });
            }

            entry.AddChild(new Label { Text = $"{item?.Name ?? id} ×{count}", ThemeTypeVariation = "NoticeLabel", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore });
            _bag.AddChild(entry);
        }
    }

    private Control BuildCardEntry(CardResource card)
    {
        CardProgress progress = _progress.Card(card.Id);
        bool inDeck = _progress.Deck.Contains(card.Id);
        var definition = card.ToDefinition(progress.Level);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);

        var button = new Button
        {
            CustomMinimumSize = new Vector2(CardWidth, CardHeight),
            ThemeTypeVariation = "CardButton",
            ToggleMode = true,
            ButtonPressed = inDeck,
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = inDeck ? "Dans le deck : clique pour la retirer." : "Clique pour l'ajouter au deck.",
        };
        // Carte d'une arme non portée : grisée (on peut la retirer, pas l'ajouter).
        if (!inDeck && _canAdd(card.Id) is { } why)
        {
            button.Modulate = new Color(1f, 1f, 1f, 0.45f);
            button.TooltipText = why;
        }

        CombatHud.DecorateCard(button, card.Illustration, card.Name.ToUpperInvariant(), $"NIV. {progress.Level}  ·  {definition.Cost} PD\n{definition.Description}", XpGauge.Fill(progress.Xp, _progress.Rules.CardLevelThresholds));
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += () =>
        {
            if (_readOnly)
            {
                _notice.Text = "Le deck se compose au feu de camp : clique sur le feu, sur la carte du monde.";
                Game.Instance.Audio.PlayUi(UiSound.Error);
                button.SetPressedNoSignal(inDeck);
                return;
            }

            if (!inDeck && _canAdd(card.Id) is { } refusal)
            {
                _notice.Text = refusal;
                Game.Instance.Audio.PlayUi(UiSound.Error);
                Refresh();
                return;
            }

            bool done = _progress.ToggleInDeck(card.Id);
            Game.Instance.Audio.PlayUi(done ? UiSound.Select : UiSound.Error);
            _notice.Text = done ? string.Empty : "Le deck est plein (ou ne peut pas être vide).";
            Refresh();
        };
        box.AddChild(button);

        int? next = ProgressionRules.NextThreshold(progress.Level, _progress.Rules.CardLevelThresholds);
        var xp = new Label
        {
            // Largeur fixe : sans elle, la grille élargit les colonnes au texte le plus long.
            Text = (inDeck ? "◆ " : string.Empty) + (next is { } n ? $"XP {progress.Xp}/{n}" : "NIV. MAX"),
            ThemeTypeVariation = "MutedLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(CardWidth, 0),
            ClipText = true,
            Modulate = inDeck ? XpColor.Lightened(0.3f) : Colors.White,
        };
        box.AddChild(xp);

        if (card.CanEvolve(progress.Level) && _readOnly)
        {
            var ready = new Label { Text = "PRÊTE À ÉVOLUER (AU CAMP)", HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(CardWidth, 0), Modulate = ReadyColor };
            ready.AddThemeFontSizeOverride("font_size", 12);
            box.AddChild(ready);
        }
        else if (card.CanEvolve(progress.Level))
        {
            var evolve = new Button { Text = "ÉVOLUER", FocusMode = Control.FocusModeEnum.None, Modulate = ReadyColor };
            evolve.Pressed += () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Click);
                ShowEvolutions(card);
            };
            box.AddChild(evolve);
        }
        else if (card.EvolutionLevel > 0 && card.EvolutionCards.Any())
        {
            var hint = new Label { Text = $"ÉVOLUE AU NIV. {card.EvolutionLevel}", HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(CardWidth, 0), Modulate = new Color(0.549f, 0.608f, 0.69f) };
            hint.AddThemeFontSizeOverride("font_size", 12);
            box.AddChild(hint);
        }

        return box;
    }

    /// <summary>Affiche les branches d'évolution d'une carte : le choix est définitif.</summary>
    private void ShowEvolutions(CardResource card)
    {
        foreach (Node child in _evolutionBox.GetChildren())
        {
            child.QueueFree();
        }

        _evolutionBox.AddChild(new HSeparator());
        _evolutionBox.AddChild(new Label
        {
            Text = $"{card.Name} est prête à évoluer. Choisis sa voie : elle remplacera la carte, et repartira du niveau 1.",
            ThemeTypeVariation = "NoticeLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 16);
        foreach (CardResource evolution in card.EvolutionCards)
        {
            var definition = evolution.ToDefinition();
            var choice = new Button
            {
                CustomMinimumSize = new Vector2(CardWidth * 1.25f, CardHeight),
                ThemeTypeVariation = "CardButton",
                FocusMode = Control.FocusModeEnum.None,
            };
            CombatHud.DecorateCard(choice, evolution.Illustration, evolution.Name.ToUpperInvariant(), $"{definition.Cost} PD\n{definition.Description}");
            // Branche conditionnelle : verrouillée tant que la condition d'usage n'est pas remplie.
            int high = _progress.Card(card.Id).HighUses;
            if (evolution.RequiredHighUses > high)
            {
                choice.Disabled = true;
                choice.Modulate = new Color(1f, 1f, 1f, 0.5f);
                choice.TooltipText = $"Branche cachée : joue {card.Name} depuis une hauteur sur une cible en contrebas ({high} / {evolution.RequiredHighUses}).";
            }

            choice.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
            choice.Pressed += () =>
            {
                bool done = _progress.TryEvolve(card.Id, evolution.Id, card.EvolutionLevel, evolution.RequiredHighUses);
                Game.Instance.Audio.PlayUi(done ? UiSound.Victory : UiSound.Error);
                _evolutionBox.Visible = false;
                Refresh();
            };
            row.AddChild(choice);
        }

        var cancel = new Button { Text = "PLUS TARD", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(160, 0) };
        cancel.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            _evolutionBox.Visible = false;
        };
        row.AddChild(cancel);
        _evolutionBox.AddChild(row);
        _evolutionBox.Visible = true;
    }
}
