using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.World;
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
    internal const float CardWidth = 158f;
    internal const float CardHeight = 250f;

    private static readonly Color XpColor = Inks.Awakening;
    private static readonly Color ReadyColor = Inks.Good;

    private HeroProgress _progress = null!;
    private IReadOnlyDictionary<string, CardResource> _cards = null!;

    /// <summary>Le trait gravé dans une carte.</summary>
    private Func<string, Simulation.Cards.CardTrait?> _traitOf = _ => null;
    private Func<(int Hp, int MaxHp)> _health = null!;
    private Stamina _stamina = null!;
    private Action _sleep = null!;
    private Func<BivouacView>? _night;
    private HBoxContainer _evening = null!;
    private Button _supperButton = null!;
    private Button _careButton = null!;
    private Label _mood = null!;
    private Func<string, string?> _canAdd = _ => null;
    private Label _notice = null!;
    private MenuBanner _title = null!;
    private Label _help = null!;
    private Button _tradesButton = null!;
    private Button _leaveButton = null!;

    // Consultation seule (écran Deck, §7.12) : on voit ses cartes partout, on ne compose le deck
    // qu'au feu de camp.
    private bool _readOnly;

    private VitalRow _summary = null!;
    private GridContainer _grid = null!;
    private VBoxContainer _evolutionBox = null!;
    private Button _restButton = null!;
    private Inventory _inventory = new();
    private IReadOnlyDictionary<string, ItemResource> _items = new Dictionary<string, ItemResource>();

    /// <summary>Le joueur quitte le camp.</summary>
    public event Action? Closed;

    /// <summary>Cuisiner, préparer des fioles… près du feu.</summary>
    public event Action? TradesRequested;

    /// <summary>Autre chose à manger, autre chose à entretenir.</summary>
    public event Action? SupperTurned;

    public event Action? CareTurned;

    private ScrollContainer _comboPage = null!;
    private VBoxContainer _comboBox = null!;
    private Button _comboButton = null!;
    private bool _showCombos;
    private Func<IReadOnlyList<ComboLine>> _combos = Array.Empty<ComboLine>;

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

        _title = new MenuBanner("banner_camp", "FEU DE CAMP", 104f);
        box.AddChild(_title);

        _summary = new VitalRow();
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
        // Les enchaînements prennent la place des cartes quand on les demande : les deux ensemble débordaient.
        _comboPage = new ScrollContainer { CustomMinimumSize = new Vector2(0, 470), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Visible = false };
        var comboCenter = new CenterContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _comboBox = new VBoxContainer();
        _comboBox.AddThemeConstantOverride("separation", 8);
        comboCenter.AddChild(_comboBox);
        _comboPage.AddChild(comboCenter);
        box.AddChild(_comboPage);

        _evolutionBox = new VBoxContainer { Visible = false };
        _evolutionBox.AddThemeConstantOverride("separation", 10);
        box.AddChild(_evolutionBox);

        _notice = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart }.Tint(ReadyColor);
        box.AddChild(_notice);

        // La soirée : deux choix, faits d'avance, qu'un clic change. On peut dormir sans les lire.
        _mood = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_mood);
        _evening = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _evening.AddThemeConstantOverride("separation", 10);
        _supperButton = Turn("MANGER", "food", () => SupperTurned?.Invoke());
        _careButton = Turn("ENTRETENIR", "repair", () =>
        {
            Tell(string.Empty);
            CareTurned?.Invoke();
        });
        _evening.AddChild(_supperButton);
        _evening.AddChild(_careButton);

        // Une seule barre : la soirée à gauche, dormir au milieu, le reste à droite.
        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        actions.AddThemeConstantOverride("separation", 10);
        actions.AddChild(_evening);
        _restButton = new Button { Text = "DORMIR", CustomMinimumSize = new Vector2(230, 78) }.WithGlyph();
        _restButton.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Confirm);
            Close();
            _sleep();
        };
        _tradesButton = Glyphs.Tile("MÉTIERS", "craft", "Cuisiner, préparer des fioles, bricoler.", () =>
        {
            Close();
            TradesRequested?.Invoke();
        });
        _leaveButton = Glyphs.Tile("PARTIR", "leave", string.Empty, Close);
        actions.AddChild(_restButton);
        actions.AddChild(_tradesButton);
        _comboButton = Glyphs.Tile("COMBOS", "chain", "Les enchaînements de ton arme.", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _showCombos = !_showCombos;
            _evolutionBox.Visible = false;
            Refresh();
        });
        actions.AddChild(_comboButton);
        actions.AddChild(_leaveButton);
        box.AddChild(actions);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window, _restButton));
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
    /// <param name="sleep">Passer la nuit ici.</param>
    /// <param name="canAdd">Motif du refus d'ajouter une carte au deck (équipement), ou <c>null</c>.</param>
    /// <param name="readOnly">Écran Deck : consultation seule, hors du feu de camp.</param>
    /// <param name="combos">Enchaînements des armes portées (relus à chaque changement du deck).</param>
    /// <param name="night">Ce que promet la nuit (repas, entretien, danger).</param>
    /// <param name="traitOf">Trait gravé dans une carte (par identifiant).</param>
    public void Open(HeroProgress progress, IReadOnlyDictionary<string, CardResource> cards, Func<(int Hp, int MaxHp)> health, Stamina stamina, Action sleep, Func<string, string?>? canAdd = null, bool readOnly = false, Func<string, Simulation.Cards.CardTrait?>? traitOf = null, Func<IReadOnlyList<ComboLine>>? combos = null, Func<BivouacView>? night = null)
    {
        _night = night;
        _combos = combos ?? Array.Empty<ComboLine>;
        _showCombos = Array.IndexOf(OS.GetCmdlineUserArgs(), "--combos") >= 0;
        _traitOf = traitOf ?? (_ => null);
        _readOnly = readOnly;
        _title.Title = readOnly ? "DECK" : "FEU DE CAMP";
        _title.Show(readOnly ? "banner_deck" : "banner_camp");
        _help.Text = readOnly
            ? "Ton deck se change au feu de camp."
            : "Clique une carte : dans le deck, ou dehors. Seules les cartes emportées progressent.";
        _restButton.Visible = !readOnly;
        _tradesButton.Visible = !readOnly;
        _leaveButton.Text = readOnly ? "FERMER" : "PARTIR";
        _canAdd = canAdd ?? (_ => null);
        _progress = progress;
        _cards = cards;
        _health = health;
        _stamina = stamina;
        _sleep = sleep;
        _notice.Text = string.Empty;
        _evolutionBox.Visible = false;
        Visible = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Refresh();
    }

    /// <summary>Un mot au bas de la fenêtre.</summary>
    public void Tell(string text) => _notice.Text = text;

    private Button Turn(string word, string glyph, Action turned) => Glyphs.Tile(word, glyph, string.Empty, () =>
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        turned();
        Refresh();
    });

    private void ShowEvening()
    {
        BivouacView? night = _night?.Invoke();
        _evening.Visible = night is { Supper: not null } or { Care: not null };
        _mood.Visible = night is not null;
        if (night is null)
        {
            return;
        }

        _supperButton.Visible = night.Supper is not null;
        bool eats = night.Supper is { Length: > 0 };
        _supperButton.Picture(eats ? night.SupperIcon : null, eats ? "food" : "fasting");
        _supperButton.Text = eats ? "MANGER" : "À JEUN";
        _supperButton.TooltipText = (eats ? $"{GameTranslation.Say(night.Supper!)}\n" : string.Empty) + GameTranslation.Say("Bien nourri, on se réveille avec tous ses PV. Clique pour changer.");
        _careButton.Visible = night.Care is not null;
        _careButton.Disabled = !night.CanCare;
        _careButton.Text = night.CanCare ? "ENTRETENIR" : "ENTRETENU";
        _careButton.TooltipText = $"{night.Care}\n{GameTranslation.Say(night.CanCare ? "Rend un quart de sa solidité, tout de suite. Une seule chose par soirée." : "La suite après une nuit de sommeil.")}";
        _mood.Text = night.Mood;
        _mood.Tint(night.Danger switch { 0 => Inks.Good, 1 => Inks.Text, 2 => Inks.Gold, _ => Inks.Ember });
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
        _summary.Show(new Vital[]
        {
            new("PV", Inks.Ember, hp, maxHp),
            new("ENDURANCE", Inks.Stamina, _stamina.Current, _stamina.Max),
            World.WorldController.ExperienceOf(_progress),
            new("DECK", Inks.Gold, _progress.Deck.Count, _progress.DeckSlots),
        });
        ShowEvening();

        foreach (Node child in _grid.GetChildren())
        {
            child.QueueFree();
        }

        foreach (string cardId in _progress.Collection.OrderBy(id => _cards.TryGetValue(id, out CardResource? c) && c.IsStance))
        {
            if (_cards.TryGetValue(cardId, out CardResource? card))
            {
                _grid.AddChild(BuildCardEntry(card));
            }
        }

        IReadOnlyList<ComboLine> combos = _combos();
        ComboList.Fill(_comboBox, combos, 700f);
        _comboButton.Visible = combos.Count > 0;
        _comboButton.Text = _showCombos ? "CARTES" : "COMBOS";
        _comboButton.Picture(null, _showCombos ? "cards" : "chain");
        _comboPage.Visible = _showCombos && combos.Count > 0;
        _grid.GetParent<Control>().Visible = !_comboPage.Visible;
    }

    /// <summary>Une garde ou un coup préparé suit l'arme : on ne le met pas dans le deck, on ne l'en retire pas.</summary>
    private const string AlwaysReady = "Elle va avec l’arme : à chaque tour, sans prendre de place dans le deck.";

    private Control BuildCardEntry(CardResource card)
    {
        CardProgress progress = _progress.Card(card.Id);
        bool inDeck = _progress.Deck.Contains(card.Id);
        var definition = card.ToDefinition(progress.Level, trait: _traitOf(card.Id));

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);

        var button = new Button
        {
            CustomMinimumSize = new Vector2(CardWidth, CardHeight),
            ThemeTypeVariation = "CardButton",
            ToggleMode = true,
            ButtonPressed = inDeck || card.IsStance,
            TooltipText = card.IsStance ? AlwaysReady : inDeck ? "Dans le deck : clique pour la retirer." : "Clique pour l'ajouter au deck.",
        };
        // Carte d'une arme non portée : grisée (on peut la retirer, pas l'ajouter).
        if (!inDeck && !card.IsStance && _canAdd(card.Id) is { } why)
        {
            button.Modulate = new Color(1f, 1f, 1f, 0.45f);
            button.TooltipText = why;
        }

        CombatHud.DecorateCard(button, card.Illustration, card.Name.ToUpperInvariant(), $"NIV. {progress.Level}  ·  {card.CostText(definition.Cost)}\n{definition.Description}", XpGauge.Fill(progress.Xp, _progress.Rules.CardLevelThresholds), path: card.Path);
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += () =>
        {
            if (card.IsStance)
            {
                _notice.Text = AlwaysReady;
                Game.Instance.Audio.PlayUi(UiSound.Hover);
                button.SetPressedNoSignal(true);
                return;
            }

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
            Text = (card.IsStance ? "TOUJOURS PRÊTE · " : inDeck ? "◆ " : string.Empty) + (next is { } n ? $"XP {progress.Xp}/{n}" : "NIV. MAX"),
            ThemeTypeVariation = "MutedLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(CardWidth, 0),
            ClipText = true,
            Modulate = Colors.White,
        };
        box.AddChild(xp);

        if (card.CanEvolve(progress.Level) && _readOnly)
        {
            var ready = new Label { Text = "PRÊTE À ÉVOLUER (AU CAMP)", HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(CardWidth, 0) }.Tint(ReadyColor);
            ready.AddThemeFontSizeOverride("font_size", 16);
            box.AddChild(ready);
        }
        else if (card.CanEvolve(progress.Level))
        {
            var evolve = new Button { Text = "ÉVOLUER" }.WithGlyph();
            evolve.Pressed += () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Click);
                ShowEvolutions(card);
            };
            box.AddChild(evolve);
        }
        else if (card.EvolutionLevel > 0 && card.EvolutionCards.Any())
        {
            var hint = new Label { Text = $"ÉVOLUE AU NIV. {card.EvolutionLevel}", HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(CardWidth, 0) }.Tint(Inks.Faded);
            hint.AddThemeFontSizeOverride("font_size", 16);
            box.AddChild(hint);
        }

        return box;
    }

    /// <summary>Affiche les branches d'évolution d'une carte : le choix est définitif.</summary>
    internal void ShowEvolutions(CardResource card)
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
            };
            CombatHud.DecorateCard(choice, evolution.Illustration, evolution.Name.ToUpperInvariant(), $"{evolution.CostText(definition.Cost)}\n{definition.Description}", path: evolution.Path);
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

        var cancel = new Button { Text = "PLUS TARD", CustomMinimumSize = new Vector2(160, 0) }.WithGlyph();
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
