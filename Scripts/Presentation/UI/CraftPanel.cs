using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Ce dont l'atelier a besoin (fourni par le contrôleur du monde).</summary>
public interface ICraftHost
{
    Crafts Crafts { get; }

    Inventory Inventory { get; }

    Purse Purse { get; }

    IReadOnlyList<RecipeResource> Recipes { get; }

    IReadOnlyDictionary<string, ItemResource> Items { get; }

    IReadOnlyDictionary<string, WeaponResource> Weapons { get; }

    /// <summary>Ce que les maîtres demandent.</summary>
    IReadOnlyList<MasterTrialResource> Trials { get; }

    /// <summary>Meilleur équipement disponible ici.</summary>
    CraftStation Station { get; }

    /// <summary>Réalise une recette, puis rend le message (null si refusé).</summary>
    /// <param name="recipe">La recette.</param>
    /// <param name="byHand">Avec le petit jeu, donc une chance de pièce parfaite ; sinon, une pièce normale, tout de suite.</param>
    /// <param name="done">Reçoit le message.</param>
    void Craft(RecipeResource recipe, bool byHand, Action<string?> done);

    /// <summary>Qui enseigne ce métier, et où (vide : personne de connu).</summary>
    string MastersOf(Profession profession);
}

/// <summary>
/// Métiers et recettes : à gauche le métier choisi et sa progression, à droite ses recettes en
/// icônes. Sert à la fois à la fenêtre « Métiers » et à l'onglet « Atelier » du village.
/// </summary>
public partial class CraftPanel : VBoxContainer
{
    private static readonly Color ReadyColor = Inks.Good;
    private static readonly Color MissingColor = new(1f, 0.45f, 0.5f);

    private readonly ICraftHost _host;
    private readonly Action<bool, string> _after;
    private static Profession _profession = Profession.Alchemist;

    /// <param name="host">Le contrôleur du monde.</param>
    /// <param name="after">Appelé après une action : réussie ou non, et le message.</param>
    public CraftPanel(ICraftHost host, Action<bool, string> after)
    {
        _host = host;
        _after = after;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", 10);
        Build();
    }

    private void Build()
    {
        ItemText.Clear(this);
        var trades = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center };
        trades.AddThemeConstantOverride("h_separation", 8);
        foreach (Profession profession in Enum.GetValues<Profession>())
        {
            var button = new Button { Text = $"{ItemText.Profession(profession)}  {_host.Crafts.Level(profession)}", ToggleMode = true, ButtonPressed = profession == _profession, CustomMinimumSize = new Vector2(150, 0) }.WithGlyph();
            button.Pressed += () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Click);
                _profession = profession;
                Build();
            };
            trades.AddChild(button);
        }

        AddChild(trades);
        int xp = _host.Crafts.Xp(_profession);
        string progress = _host.Crafts.NextLevelXp(_profession) is { } next ? $"XP {xp} / {next}" : "MAÎTRE DU MÉTIER";
        MasterTrialResource? trial = _host.Trials.FirstOrDefault(t => t.Profession == _profession);
        AddChild(new SectionTitle($"{ItemText.Profession(_profession)}  ·  {ItemText.Rank(_host.Crafts.Rank(_profession, trial is not null))}, NIVEAU {_host.Crafts.Level(_profession)}  ·  {progress}"));

        List<RecipeResource> recipes = _host.Recipes.Where(r => r.Profession == _profession).OrderBy(r => r.MinLevel).ToList();
        if (recipes.Count == 0)
        {
            AddChild(ItemText.Muted(_profession switch
            {
                Profession.Woodcutter => "Le bois mort, au pied des arbres. Niveau 3 : cœur de tamarin, pour les arcs et les cannes à pêche. Niveau 5 : vieux tamarins.",
                Profession.Butcher => "Les grosses bêtes se débitent sur place, les énormes à la guilde. Elle garde un cinquième ; au niveau 3, tu commences à te passer d'elle.",
                Profession.Miner => "Les filons, contre les rochers et les collines. Niveau 3 : pierre de lune. Niveau 4 : éclats de mana. Niveau 5 : filons profonds.",
                _ => "Niveau 2 : curcuma, géranium, combava. Niveau 3 : faham. Niveau 4 : vanille. Niveau 5 : letchis.",
            }));
            return;
        }

        if (trial is not null && !_host.Crafts.IsAdmitted(_profession))
        {
            AddChild(MasterRow(trial));
        }

        foreach (RecipeResource recipe in recipes)
        {
            AddChild(Row(recipe));
        }
    }

    /// <summary>Le maître attend une pièce : ce qu'il dit, ce qu'il demande, et où l'on en est.</summary>
    private Control MasterRow(MasterTrialResource data)
    {
        bool ready = _host.Crafts.CanJoin(data.ToTrial(), _host.Inventory);
        string masters = _host.MastersOf(data.Profession);
        ItemResource? piece = _host.Items.GetValueOrDefault(data.ItemId);
        int owned = _host.Inventory.Count(data.ItemId);
        var panel = new PanelContainer { ThemeTypeVariation = ready ? "ActiveRow" : "Row" };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        panel.AddChild(row);
        var texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = AlignmentMode.Center };
        texts.AddChild(new Label { Text = masters.Length > 0 ? $"UN MAÎTRE  ·  {masters.ToUpperInvariant()}" : "UN MAÎTRE, QUELQUE PART", ThemeTypeVariation = "NoticeLabel" });
        Label words = ItemText.Muted($"« {data.Refusal} »");
        words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        texts.AddChild(words);
        string demand = $"Il demande : niveau {data.MinLevel} du métier et {data.Count} × {piece?.Name ?? data.ItemId}";
        Label state = ItemText.Muted(ready ? $"{demand}. Tu as tout : va lui parler." : $"{demand}.");
        state.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        state.Tint(ready ? ReadyColor : Inks.Faded);
        texts.AddChild(state);
        row.AddChild(texts);
        row.AddChild(new ItemSlot(piece?.Icon, $"{piece?.Name ?? data.ItemId} : {owned} / {data.Count}", $"{owned}/{data.Count}", size: 60f) { FocusMode = FocusModeEnum.None, Modulate = owned >= data.Count ? Colors.White : MissingColor });
        return panel;
    }

    private Control Row(RecipeResource data)
    {
        Recipe recipe = data.ToRecipe();
        CraftStatus status = _host.Crafts.Check(recipe, _host.Inventory, _host.Station);
        ItemResource? item = _host.Items.GetValueOrDefault(data.ResultId);
        WeaponResource? weapon = _host.Weapons.GetValueOrDefault(data.ResultId);
        string name = item?.Name ?? weapon?.Name ?? data.ResultId;
        bool known = status != CraftStatus.Unknown;

        var panel = new PanelContainer { ThemeTypeVariation = status == CraftStatus.Ready ? "ActiveRow" : "Row" };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        panel.AddChild(row);
        row.AddChild(new ItemSlot(item?.Icon ?? weapon?.Icon, item?.Description ?? weapon?.Description ?? string.Empty, data.Count > 1 ? $"×{data.Count}" : string.Empty, size: 64f) { FocusMode = FocusModeEnum.None, Modulate = known ? Colors.White : new Color(0.40f, 0.36f, 0.32f) });

        var texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = AlignmentMode.Center };
        texts.AddChild(new Label { Text = name.ToUpperInvariant() + (known ? string.Empty : "   ·   RECETTE SECRÈTE"), ThemeTypeVariation = "NoticeLabel" });
        Label state = ItemText.Muted(StateText(data, status));
        state.Tint(status == CraftStatus.Ready ? ReadyColor : Inks.Faded);
        texts.AddChild(state);
        row.AddChild(texts);

        foreach ((string id, int count) in data.Ingredients)
        {
            ItemResource? needed = _host.Items.GetValueOrDefault(id);
            int owned = _host.Inventory.Count(id);
            row.AddChild(new ItemSlot(needed?.Icon, $"{needed?.Name ?? id} : {owned} / {count}", $"{owned}/{count}", size: 60f) { FocusMode = FocusModeEnum.None, Modulate = owned >= count ? Colors.White : MissingColor });
        }

        var ways = new VBoxContainer { Alignment = AlignmentMode.Center };
        ways.AddThemeConstantOverride("separation", 4);
        ways.AddChild(ItemText.Action("FABRIQUER", () => _host.Craft(data, true, Finish), status == CraftStatus.Ready));
        if (status == CraftStatus.Ready && data.HasHandGame && data.Station != CraftStation.Workshop)
        {
            // Hors de l'atelier, on n'a pas toujours envie de s'appliquer.
            Button quick = ItemText.Action("AU PLUS VITE", () => _host.Craft(data, false, Finish));
            quick.TooltipText = "Sans le petit jeu : une pièce normale, jamais parfaite.";
            ways.AddChild(quick);
        }

        row.AddChild(ways);
        return panel;
    }

    private string StateText(RecipeResource data, CraftStatus status) => status switch
    {
        CraftStatus.Ready => $"Prêt à fabriquer  ·  +{_host.Crafts.XpFor(data.ToRecipe())} XP de métier{(_host.Crafts.IsFirst(data.Id) ? "  ·  PREMIÈRE FOIS !" : _host.Crafts.XpFor(data.ToRecipe()) < data.Xp ? "  ·  trop facile pour toi" : string.Empty)}",
        CraftStatus.NeedsMaster => "Travail d'atelier : il faut l'accord d'un maître",
        CraftStatus.LevelTooLow => $"Demande le niveau {data.MinLevel} du métier",
        CraftStatus.WrongPlace => data.Station == CraftStation.Camp ? "À faire près d'un feu de camp ou à l'atelier" : "À faire à l'atelier du hameau",
        CraftStatus.MissingIngredients => "Il manque des ingrédients",
        _ => $"À découvrir : niveau {data.MeritLevel} du métier, recette rare des ruines, ou un maître du métier (niveau {data.ApprenticeLevel})",
    };

    private void Finish(string? message)
    {
        if (!IsInstanceValid(this))
        {
            return;
        }

        _after(message is not null, message ?? "Impossible pour l'instant.");
        if (IsInsideTree())
        {
            Build();
        }
    }
}

/// <summary>Fenêtre « Métiers » (touche K) : les recettes réalisables là où se trouve le héros.</summary>
public partial class CraftMenu : CanvasLayer
{
    private VBoxContainer _content = null!;
    private Label _place = null!;
    private Label _message = null!;

    public event Action? Closed;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 5;
        Visible = false;
        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.08f, 0.6f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(1120, 820) };
        center.AddChild(window);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        window.AddChild(box);
        box.AddChild(new MenuBanner("banner_craft", "MÉTIERS", 104f, 0.55f));
        _place = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_place);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(_content);
        box.AddChild(scroll);
        _message = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart }.Tint(Inks.Gold);
        box.AddChild(_message);
        var close = new Button { Text = "FERMER", CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }.WithGlyph();
        close.Pressed += Close;
        box.AddChild(close);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && (inputEvent.IsActionPressed(InputActions.Cancel) || inputEvent.IsActionPressed(InputActions.Trades)))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open(ICraftHost host)
    {
        _place.Text = host.Station switch
        {
            CraftStation.Workshop => "TU ES À L'ATELIER : TOUT EST POSSIBLE",
            CraftStation.Camp => "TU ES PRÈS DU FEU : CUISINE, FIOLES ET SCULPTURE",
            _ => "EN PLEINE NATURE : SEULEMENT LES GESTES SIMPLES",
        };
        _message.Text = string.Empty;
        ItemText.Clear(_content);
        _content.AddChild(new CraftPanel(host, (done, message) =>
        {
            _message.Text = message;
            if (!done)
            {
                Game.Instance.Audio.PlayUi(UiSound.Error);
            }
        }));
        Visible = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
    }

    private void Close()
    {
        if (Visible)
        {
            Visible = false;
            ItemText.Clear(_content);
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            Closed?.Invoke();
        }
    }
}
