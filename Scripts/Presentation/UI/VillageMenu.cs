using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Ce dont la fenêtre du village a besoin (fourni par le contrôleur du monde).</summary>
public interface IVillageHost : ICraftHost
{
    VillageResource Village { get; }

    /// <summary>Prix d'une nuit à l'auberge d'ici (0 : le héros y a sa chambre).</summary>
    int InnPrice { get; }

    /// <summary>D'où vient cette marchandise, si c'est un village relevé (vide : d'ici, ou de partout).</summary>
    string OriginOf(string itemId);

    Guild Guild { get; }

    /// <summary>Ce qu'une quête demande, en quelques mots (« Chasse : Loup »).</summary>
    string GoalOf(QuestDefinition quest);

    /// <summary>Étal du marchand : son propre inventaire.</summary>
    MerchantStore Store { get; }

    /// <summary>Rangement des piles du sac.</summary>
    BagLayout Layout { get; }

    /// <summary>Marché du village : prix selon l'offre et la demande.</summary>
    Market Market { get; }

    /// <summary>Temps de jeu cumulé (s), horloge des quêtes.</summary>
    double PlaySeconds { get; }

    (int Hp, int MaxHp) Health { get; }

    Stamina Stamina { get; }

    string MonsterName(string monsterId);

    bool OwnsWeapon(string weaponId);

    /// <summary>Achète une arme ; renvoie le texte à afficher (null si refusé).</summary>
    string? BuyWeapon(string weaponId);

    /// <summary>Groupes d'aventuriers qu'on peut engager (nom, membres, prix, escorte en cours).</summary>
    IReadOnlyList<(string Name, string Members, int Price, bool Escorting)> HireableParties { get; }

    /// <summary>Engage un groupe ; renvoie le texte à afficher (null si refusé).</summary>
    string? HireParty(string partyName);

    /// <summary>Heure du monde (0 à 24).</summary>
    double Hour { get; }

    /// <summary>Tous ceux qui vendent quelque chose dans ce village.</summary>
    IReadOnlyList<Trader> Traders { get; }

    /// <summary>Entraînements : données, déjà suivi, rang suffisant.</summary>
    IReadOnlyList<(TrainingResource Data, bool Learned, bool RankOk)> Trainings { get; }

    /// <summary>Suit un entraînement ; renvoie le texte à afficher (null si refusé).</summary>
    string? Learn(string trainingId);

    /// <summary>Nuit à l'auberge (paie, soigne, repose) ; faux si la bourse est trop légère.</summary>
    bool SleepAtInn();

    /// <summary>Lave la vaisselle contre quelques heures dans le foin ; faux si le héros n'en a pas besoin.</summary>
    bool SleepInHayloft();

    MagicPath Magic { get; }

    MagicRulesResource MagicRules { get; }

    /// <summary>Sorts du maître des arcanes, et s'ils sont déjà appris.</summary>
    IReadOnlyList<(SpellLessonResource Lesson, bool Learned)> SpellLessons { get; }

    string? LearnSpell(string cardId);

    /// <summary>Prime réellement versée : relevée par les échecs des autres, et par un mensonge découvert.</summary>
    int BountyOf(QuestDefinition quest);

    /// <summary>Quelque chose a changé (sauvegarde, interface d'exploration).</summary>
    void VillageChanged();
}

/// <summary>
/// Un service du village, rendu par quelqu'un (notes de conception §10) : le registre de la guilde, un marchand et ses
/// marchandises à lui, l'aubergiste, un entraînement, l'atelier. On n'y passe pas de l'un à l'autre : on va voir la
/// personne suivante. Construite en code, aux couleurs de la charte.
/// </summary>
/// <remarks>
/// Comme <see cref="CampMenu"/>, la fenêtre ne garde aucun état : elle relit l'hôte et se
/// reconstruit après chaque action. Les règles viennent de <c>Isekai.Simulation.Town</c>.
/// </remarks>
public partial class VillageMenu : CanvasLayer
{
    /// <summary>Les services ; leurs numéros sont ceux des données (<see cref="VillagerResource.ServiceTab"/>).</summary>
    private enum Tab
    {
        Guild = 0,
        Merchant = 1,
        Inn = 2,
        Training = 4,
        Workshop = 5,
    }

    private static readonly Color GoldColor = Inks.Gold;
    private static readonly Color ReadyColor = Inks.Good;
    private static readonly Color LockedColor = Inks.Faded;

    private IVillageHost _host = null!;
    private Tab _tab = Tab.Guild;
    private MenuBanner _title = null!;
    private VitalRow _summary = null!;
    private PurseView _coins = null!;
    private Label _message = null!;
    private VBoxContainer _content = null!;
    private VBoxContainer _footer = null!;
    /// <summary>Qui l'on a en face (<c>null</c> : personne, on est à l'atelier ou devant le mannequin).</summary>
    private VillagerResource? _person;

    /// <summary>Objet choisi chez le marchand : « buy:id », « sell:id#pile » ou « weapon:id ».</summary>
    private string _traded = string.Empty;

    /// <summary>Objet sous la souris : son détail passe devant celui de l'objet choisi.</summary>
    private string? _hovered;

    /// <summary>« Combien ? », tant que le joueur n'a pas répondu.</summary>
    private AmountPicker? _asking;

    private ScrollContainer? _stall;
    private ScrollContainer? _bag;

    /// <summary>Le joueur quitte le village.</summary>
    public event Action? Closed;

    public bool IsOpen => Visible;

    /// <summary>Taille de la fenêtre : elle ne doit pas bouger quand on parcourt les objets.</summary>
    public Vector2 WindowSize => _window.Size;

    private PanelContainer _window = null!;

    /// <summary>Montre le détail d'une case, comme d'un survol.</summary>
    public void PointAt(string key) => Hover(key);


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

        PanelContainer window = _window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(1180, 820) };
        center.AddChild(window);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        window.AddChild(box);

        _title = new MenuBanner("banner_village", string.Empty, 110f, 0.6f);
        box.AddChild(_title);
        _summary = new VitalRow();
        box.AddChild(_summary);
        _coins = new PurseView();
        box.AddChild(_coins);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _content.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(_content);
        box.AddChild(scroll);
        // Toujours visible sous la liste : le détail de l'objet choisi chez le marchand.
        _footer = new VBoxContainer();
        box.AddChild(_footer);

        _message = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0f, 30f) }.Tint(GoldColor);
        box.AddChild(_message);

        var leave = new Button { Text = "PARTIR", CustomMinimumSize = new Vector2(240, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }.WithGlyph();
        leave.Pressed += Close;
        box.AddChild(leave);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!Visible)
        {
            return;
        }

        if (inputEvent.IsActionPressed(InputActions.Cancel))
        {
            if (_asking is not null)
            {
                // Échap ne fait d'abord qu'oublier la question.
                Refresh();
            }
            else
            {
                Close();
            }
        }
        else if (_tab == Tab.Merchant && inputEvent.IsActionPressed(InputActions.SortBag))
        {
            _host.Layout.Piles(_host.Inventory);
            _host.Layout.Sort(id => ItemText.SortKind(_host.Items.GetValueOrDefault(id)), ItemName);
            Rearranged("Sac rangé par type.");
        }
        else if (_tab == Tab.Merchant && inputEvent.IsActionPressed(InputActions.StackPiles))
        {
            _host.Layout.Piles(_host.Inventory);
            Rearranged(_host.Layout.Stack() > 0 ? "Piles réunies." : "Rien à réunir.");
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <param name="host">Le contrôleur du monde.</param>
    /// <param name="tab">Service (0 guilde, 1 marchand, 2 auberge, 4 entraînement, 5 atelier).</param>
    /// <param name="person">Qui le rend.</param>
    public void Open(IVillageHost host, int tab, VillagerResource? person = null)
    {
        _host = host;
        _tab = Enum.IsDefined((Tab)tab) ? (Tab)tab : Tab.Guild;
        _person = person;
        _traded = string.Empty;
        _hovered = null;
        _stall = _bag = null;
        _message.Text = string.Empty;
        Visible = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Refresh();
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        Visible = false;
        Closed?.Invoke();
    }

    private void Rearranged(string message)
    {
        // Le rang des piles a changé : la case choisie ne désigne plus la même.
        _traded = string.Empty;
        After(true, message);
    }

    /// <summary>Après une action : message, son, sauvegarde, et la fenêtre se reconstruit.</summary>
    private void After(bool done, string message)
    {
        Game.Instance.Audio.PlayUi(done ? UiSound.Confirm : UiSound.Error);
        _message.Text = message;
        if (done)
        {
            _host.VillageChanged();
        }

        Refresh();
    }

    private void Refresh()
    {
        _asking = null;
        Guild guild = _host.Guild;
        (int hp, int maxHp) = _host.Health;
        _title.Title = _person is { } who ? $"{who.Name} · {who.Role}" : _tab switch { Tab.Workshop => "L'atelier", Tab.Training => "L'entraînement", _ => _host.Village.Name };
        _title.Show(_tab switch { Tab.Merchant => "banner_trade", Tab.Training => "banner_training", Tab.Workshop => "banner_craft", _ => "banner_village" }, 0.55f);
        _coins.Copper = _host.Purse.Copper;
        // Devant un étal, seule la bourse compte : la place va aux marchandises.
        _summary.Visible = _tab != Tab.Merchant;
        _summary.Show(new Vital[]
        {
            new("PV", Inks.Ember, hp, maxHp),
            new("ENDURANCE", Inks.Stamina, _host.Stamina.Current, _host.Stamina.Max),
            new($"RANG {guild.Rank}", Inks.Gold, guild.RankPoints, guild.NextRankPoints ?? 0, guild.NextRankPoints is null ? $"{guild.RankPoints}" : string.Empty),
            new("HEURE", Inks.Halo, _host.Hour, 24, Isekai.Simulation.Town.DayClock.Format(_host.Hour)),
        });

        // La liste reste où elle était : on achète trois choses de suite sans la redérouler.
        int stall = _stall?.ScrollVertical ?? 0, bag = _bag?.ScrollVertical ?? 0;
        _stall = _bag = null;
        ItemText.Clear(_footer);
        ItemText.Clear(_content);

        switch (_tab)
        {
            case Tab.Guild:
                BuildGuild();
                break;
            case Tab.Merchant:
                BuildMerchant();
                break;
            case Tab.Training:
                BuildTraining();
                break;
            case Tab.Workshop:
                BuildWorkshop();
                break;
            default:
                BuildInn();
                break;
        }

        if (_stall is { } left && _bag is { } right)
        {
            Callable.From(() =>
            {
                if (IsInstanceValid(left) && IsInstanceValid(right))
                {
                    left.ScrollVertical = stall;
                    right.ScrollVertical = bag;
                }
            }).CallDeferred();
        }
    }

    // ───────────────────────────── Guilde ─────────────────────────────

    private void BuildGuild()
    {
        Guild guild = _host.Guild;
        List<QuestDefinition> active = guild.ActiveQuests.ToList();
        _content.AddChild(Muted($"Quêtes en cours : {active.Count} sur {guild.MaxActive}. Elles se prennent au tableau et se rendent au comptoir."));
        foreach (QuestDefinition quest in active)
        {
            _content.AddChild(BuildQuestRow(quest));
        }

        // Groupes d'aventuriers à engager (§10) : ils escortent le héros et combattent avec lui.
        var parties = _host.HireableParties;
        if (parties.Count > 0)
        {
            _content.AddChild(new HSeparator());
            _content.AddChild(new SectionTitle("GROUPES D'AVENTURIERS"));
            _content.AddChild(Muted("Un groupe engagé t'escorte un moment et combat à tes côtés."));
            foreach ((string name, string members, int price, bool escorting) in parties)
            {
                var panel = new PanelContainer { ThemeTypeVariation = "Row" };
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 16);
                panel.AddChild(row);
                var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                text.AddChild(new Label { Text = name.ToUpperInvariant() + (escorting ? "   ·   T'ESCORTE" : string.Empty), ThemeTypeVariation = "NoticeLabel" });
                text.AddChild(Muted(members));
                row.AddChild(text);
                if (!escorting)
                {
                    Button hire = ActionButton($"ENGAGER  ·  {Coins.Text(price)}", () =>
                    {
                        string? result = _host.HireParty(name);
                        After(result is not null, result ?? "Ta bourse est trop légère.");
                    });
                    hire.Disabled = _host.Purse.Copper < price;
                    row.AddChild(hire);
                }

                _content.AddChild(panel);
            }
        }
    }

    private Control BuildQuestRow(QuestDefinition quest)
    {
        Guild guild = _host.Guild;
        QuestStatus status = guild.StatusOf(quest, _host.Inventory, _host.PlaySeconds);

        var panel = new PanelContainer { ThemeTypeVariation = "Row" };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        panel.AddChild(row);

        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 2);
        row.AddChild(text);

        string rank = $"RANG {quest.MinRank}";
        text.AddChild(new Label { Text = $"{quest.Title.ToUpperInvariant()}   ·   {rank}", ThemeTypeVariation = "NoticeLabel", });
        text.AddChild(Muted(quest.Description));

        string target = _host.GoalOf(quest);
        string progress = status is QuestStatus.Active or QuestStatus.Ready ? $"{guild.Progress(quest, _host.Inventory)} / {guild.CountOf(quest)}" : $"×{quest.Count}";
        text.AddChild(new Label { Text = $"{target} {progress}   ·   Récompense : {Coins.Text(_host.BountyOf(quest))}, {quest.RewardXp} XP, {quest.RankPoints} pts de rang" }.Tint(status == QuestStatus.Ready ? ReadyColor : GoldColor));

        string state = status == QuestStatus.Ready ? "À RENDRE AU COMPTOIR" : "EN COURS";
        row.AddChild(new Label { Text = state, CustomMinimumSize = new Vector2(230, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "MutedLabel" });
        return panel;
    }

    // ───────────────────────────── Marchand ─────────────────────────────

    private const int SlotColumns = 6;

    /// <summary>Le marchand d'en face. Sans personne (captures) : un bazar qui vend tout.</summary>
    private Trader Keeper => _person is { IsTrader: true } person ? person.ToTrader() : new Trader(string.Empty, Array.Empty<string>(), true, Array.Empty<string>());

    /// <summary>
    /// Ses marchandises à gauche, le sac à droite. À la souris, tout se fait d'un clic : gauche sur l'étal pour
    /// acheter, Alt + gauche (ou droit) dans le sac pour vendre. Dès qu'il y en a plusieurs, on choisit combien et on
    /// confirme. Au clavier, Entrée choisit une case, puis traite. Le survol montre le détail et le prix, et le dernier échange peut se reprendre.
    /// </summary>
    private void BuildMerchant()
    {
        var columns = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 26);
        _content.AddChild(columns);

        Trader keeper = Keeper;
        _content.AddChild(TradeSign(keeper));
        _content.MoveChild(columns, -1);
        IReadOnlyList<Trader> town = _host.Traders;
        IEnumerable<ItemSlot> weapons = _host.Weapons.Values
            .Where(w => w.BuyPrice > 0 && !_host.OwnsWeapon(w.Id) && _host.Market.Stock($"w:{w.Id}") > 0 && keeper.Carries($"w:{w.Id}", town))
            .OrderBy(w => w.BuyPrice)
            .Select(w => TradeSlot($"weapon:{w.Id}", w.Icon, Coins.Short(WeaponPrice(w)), WeaponPrice(w) <= _host.Purse.Copper));
        IEnumerable<ItemSlot> stall = _host.Store.Items.Items
            .Where(kv => _host.Items.ContainsKey(kv.Key) && keeper.Carries(kv.Key, town))
            .OrderBy(kv => _host.Items[kv.Key].Gear == GearKind.None ? 0 : 1)
            .ThenBy(kv => BuyPrice(_host.Items[kv.Key]))
            .Select(kv => TradeSlot($"buy:{kv.Key}", _host.Items[kv.Key].Icon, Coins.Short(BuyPrice(_host.Items[kv.Key])), BuyPrice(_host.Items[kv.Key]) <= _host.Purse.Copper));
        IReadOnlyList<Deal> sales = _host.Store.Sales;
        _buyingBack &= sales.Count > 0;
        IEnumerable<ItemSlot> sold = sales.Select((d, index) => TradeSlot(
            $"back:{index}",
            _host.Items.GetValueOrDefault(d.ItemId)?.Icon,
            Coins.Short(d.Total),
            d.Total <= _host.Purse.Copper && _host.Store.Items.Count(d.ItemId) >= d.Count,
            top: d.Count > 1 ? $"×{d.Count}" : string.Empty));
        string gesture = InputActions.OnPad ? "DEUX APPUIS" : "CLIC";
        Control wares = _buyingBack
            ? TradeColumn($"VENDU AUJOURD'HUI  ·  {gesture} : RACHETER", sold, out _stall)
            : TradeColumn($"{(_person?.Name ?? "L'étal").ToUpperInvariant()}  ·  {gesture} : ACHETER", weapons.Concat(stall), out _stall);
        wares.AddChild(StallTabs(sales.Count));
        wares.MoveChild(wares.GetChild(-1), 0);
        columns.AddChild(wares);

        // Ce qu'il reprend d'abord, chaque pile avec ce qu'elle rapporte ; le reste, terni, garde l'ordre du sac.
        IEnumerable<ItemSlot> mine = _host.Layout.Piles(_host.Inventory)
            .Select((pile, index) => (Pile: pile, Index: index, Price: SaleValue(pile.ItemId, pile.Count)))
            .OrderBy(e => e.Price > 0 ? 0 : 1)
            .Select(e => TradeSlot(
                $"sell:{ItemText.PileKey(e.Pile.ItemId, e.Index)}",
                _host.Items.GetValueOrDefault(e.Pile.ItemId)?.Icon,
                e.Price > 0 ? Coins.Short(e.Price) : string.Empty,
                e.Price > 0,
                Wanted(e.Pile.ItemId) ? "!" : string.Empty,
                e.Pile.Count > 1 ? $"×{e.Pile.Count}" : string.Empty));
        Control pack = TradeColumn($"TON SAC  ·  {(InputActions.OnPad ? "DEUX APPUIS" : "ALT + CLIC")} : VENDRE", mine, out _bag);
        // Toujours à sa place, grisé quand il n'y a rien : les deux colonnes gardent la même hauteur.
        int worth = JunkValue(out int pieces);
        Button junk = ItemText.Action(pieces > 0 ? $"CAMELOTE  ·  {Coins.Text(worth)}" : "CAMELOTE", () => SellJunk(), pieces > 0);
        junk.TooltipText = pieces > 0 ? $"Tout vendre d'un coup : {pieces} bricoles qui ne servent à rien d'autre." : keeper.General ? "Rien d'inutile dans ton sac. Bravo." : "Celui-ci n'en veut pas. Essaie un marchand qui achète de tout.";
        junk.CustomMinimumSize = new Vector2(330, 36);
        junk.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        pack.AddChild(junk);
        pack.MoveChild(junk, 0);
        columns.AddChild(pack);

        _detail = new HBoxContainer();
        _detail.AddThemeConstantOverride("separation", 14);
        _footer.AddChild(ItemText.Steady(_detail, 178f));
        BuildTradeDetail(_traded);
    }

    private HBoxContainer _detail = null!;

    /// <summary>L'étal montre ce que le héros a vendu, au lieu de ses marchandises.</summary>
    private bool _buyingBack;

    /// <summary>Les deux étals : ses marchandises, et ce qu'on lui a vendu aujourd'hui.</summary>
    private HBoxContainer StallTabs(int sales)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 8);
        foreach ((string text, bool back) in new[] { ("MARCHANDISES", false), ($"RACHETER ({sales})", true) })
        {
            var tab = new Button { Text = text, ToggleMode = true, ButtonPressed = _buyingBack == back, Disabled = back && sales == 0, CustomMinimumSize = new Vector2(190, 36) }.WithGlyph();
            tab.Pressed += () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Click);
                _buyingBack = back;
                _traded = string.Empty;
                Refresh();
            };
            row.AddChild(tab);
        }

        return row;
    }

    /// <summary>Rachète une vente du jour, au prix payé.</summary>
    private void BuyBack(string index)
    {
        if (_host.Store.Sales.ElementAtOrDefault(index.ToInt()) is not { } sale)
        {
            return;
        }

        bool done = _host.Store.BuyBack(sale, _host.Inventory, _host.Purse, _host.Market);
        Pay(done, done ? $"Racheté : {ItemName(sale.ItemId)} ×{sale.Count} pour {Coins.Text(sale.Total)}." : _host.Purse.Copper < sale.Total ? "Ta bourse est trop légère." : "Quelqu'un d'autre l'a emporté.");
    }

    /// <summary>Ce qu'il achète, en images : on le sait avant d'avoir vidé son sac sur le comptoir.</summary>
    private Control TradeSign(Trader keeper)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 5);
        if (keeper.General)
        {
            row.AddChild(new Label { Text = "ACHÈTE DE TOUT", ThemeTypeVariation = "NoticeLabel" }.Tint(GoldColor));
            return row;
        }

        row.AddChild(new Label { Text = "ACHÈTE SEULEMENT :", ThemeTypeVariation = "NoticeLabel" }.Tint(GoldColor));
        foreach (string id in keeper.Wares.Where(w => _host.Items.TryGetValue(w, out ItemResource? item) && item.Price > 0))
        {
            row.AddChild(new ItemSlot(_host.Items[id].Icon, ItemName(id), size: 38f) { FocusMode = Control.FocusModeEnum.None, Disabled = true });
        }

        return row;
    }

    private static Control TradeColumn(string title, IEnumerable<ItemSlot> slots, out ScrollContainer scroll)
    {
        var column = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 8);
        column.AddChild(new SectionTitle(title));
        scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, CustomMinimumSize = new Vector2(530, 250) };
        GridContainer grid = ItemSlot.Grid(slots, SlotColumns, minimum: SlotColumns * 4);
        scroll.AddChild(grid);
        column.AddChild(scroll);
        return column;
    }

    private ItemSlot TradeSlot(string key, Texture2D? icon, string corner, bool possible, string badge = "", string top = "")
    {
        var slot = new ItemSlot(icon, string.Empty, corner, _traded == key, badge: badge, top: top) { Modulate = possible ? Colors.White : new Color(0.62f, 0.58f, 0.54f) };
        slot.MouseEntered += () => Hover(key);
        slot.MouseExited += () =>
        {
            if (_hovered == key)
            {
                Hover(null);
            }
        };
        slot.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click)
            {
                return;
            }

            // Le clic est à nous, appui et relâché : le bouton ne réagit plus qu'au clavier.
            slot.AcceptEvent();
            if (click.Pressed)
            {
                // Plus tard dans l'image : la case cliquée va disparaître avec la reconstruction.
                Callable.From(() => Click(key, click.ButtonIndex == MouseButton.Right || click.AltPressed, click.ShiftPressed)).CallDeferred();
            }
        };
        slot.Pressed += () => Press(key);
        return slot;
    }

    private void Hover(string? key)
    {
        _hovered = key;
        if (_asking is null)
        {
            // Une question posée ne s'efface pas parce que la souris passe ailleurs.
            BuildTradeDetail(key ?? _traded);
        }
    }

    private void Choose(string key)
    {
        Game.Instance.Audio.PlayUi(UiSound.Click);
        _traded = key;
        _message.Text = string.Empty;
        Refresh();
    }

    /// <summary>Au clavier et à la manette : un premier appui choisit la case, un second traite.</summary>
    private void Press(string key)
    {
        if (_traded == key)
        {
            Click(key, sells: key.StartsWith("sell:", StringComparison.Ordinal), many: true);
        }
        else
        {
            Choose(key);
        }
    }

    /// <summary>Un clic sur une case : l'étal vend, le sac se choisit, et se vend avec Alt ou le bouton droit.</summary>
    private void Click(string key, bool sells, bool many)
    {
        if (!Visible || _tab != Tab.Merchant)
        {
            return;
        }

        string id = key[(key.IndexOf(':') + 1)..];
        bool mine = key.StartsWith("sell:", StringComparison.Ordinal);
        if (mine && !sells)
        {
            Choose(key);
        }
        else if (mine)
        {
            (string item, int pile) = ItemText.ReadPile(id);
            AskSale(item, pile);
        }
        else if (!sells)
        {
            _traded = key;
            if (key.StartsWith("back:", StringComparison.Ordinal))
            {
                BuyBack(id);
            }
            else if (key.StartsWith("weapon:", StringComparison.Ordinal))
            {
                BuyWeapon(id);
            }
            else if (many)
            {
                AskPurchase(id);
            }
            else
            {
                Buy(id, 1);
            }
        }
    }

    /// <summary>Un seul exemplaire se vend aussitôt ; une pile demande combien, et confirme.</summary>
    private void AskSale(string id, int pile)
    {
        IReadOnlyList<BagPile> piles = _host.Layout.Piles(_host.Inventory);
        int at = pile >= 0 ? pile : piles.ToList().FindIndex(p => p.ItemId == id);
        int count = piles.ElementAtOrDefault(at)?.Count ?? 0;
        if (count <= 1 || SellPrice(id) <= 0)
        {
            Sell(id, 1, at);
            return;
        }

        _traded = $"sell:{ItemText.PileKey(id, at)}";
        Refresh();
        Ask(new AmountPicker("VENDRE", ItemName(id), count, count, n => SaleValue(id, n), n => Sell(id, n, at), Refresh));
    }

    /// <summary>Combien en acheter : ce qu'il en reste, dans la limite de la bourse.</summary>
    private void AskPurchase(string id)
    {
        if (!_host.Items.TryGetValue(id, out ItemResource? item))
        {
            return;
        }

        int most = 0;
        while (most < _host.Store.Items.Count(id) && PurchaseValue(item, most + 1) <= _host.Purse.Copper)
        {
            most++;
        }

        if (most <= 1)
        {
            Buy(id, 1);
            return;
        }

        Refresh();
        Ask(new AmountPicker("ACHETER", item.Name, most, 1, n => PurchaseValue(item, n), n => Buy(id, n), Refresh));
    }

    private void Ask(AmountPicker picker)
    {
        ItemText.Clear(_detail);
        _asking = picker;
        _detail.AddChild(picker);
        _message.Text = string.Empty;
    }

    /// <summary>Répond à la question posée (contrôles automatiques). Faux s'il n'y en avait pas.</summary>
    public bool Answer(int count)
    {
        bool asked = _asking is not null;
        _asking?.Take(count);
        return asked;
    }

    /// <summary>Même effet qu'un clic sur cette case (contrôles automatiques). Faux si elle n'est pas là.</summary>
    public bool TryClick(string key, bool sells, bool many)
    {
        string id = key[(key.IndexOf(':') + 1)..];
        bool there = key.StartsWith("sell:", StringComparison.Ordinal) ? _host.Inventory.Count(ItemText.ReadPile(id).Id) > 0 : Keeper.Carries(id, _host.Traders);
        if (there)
        {
            Click(key, sells, many);
        }

        return there;
    }

    private bool Wanted(string id) => _host.Guild.ActiveQuests.Any(q => q.Kind == QuestKind.Gather && q.TargetId == id);

    private void BuildTradeDetail(string shown)
    {
        ItemText.Clear(_detail);
        int cut = shown.IndexOf(':');
        string kind = cut < 0 ? string.Empty : shown[..cut];
        string id = shown[(cut + 1)..];
        if (kind == "weapon" && _host.Weapons.TryGetValue(id, out WeaponResource? weapon) && !_host.OwnsWeapon(id))
        {
            _detail.AddChild(Facts(weapon.Name, ItemText.Weapon(weapon), $"{weapon.Description}\nCartes : {string.Join(", ", weapon.Cards.Where(c => !c.IsMagic).Select(c => c.Name))}."));
            _detail.AddChild(ItemText.Action($"ACHETER  ·  {Coins.Text(WeaponPrice(weapon))}", () => BuyWeapon(id), _host.Purse.Copper >= WeaponPrice(weapon)));
        }
        else if (kind == "buy" && _host.Items.TryGetValue(id, out ItemResource? item) && _host.Store.Items.Count(id) is > 0 and int left)
        {
            _detail.AddChild(Facts($"{item.Name}  ·  il en reste {left}", ItemText.Kind(item), $"{item.Description}{(_host.OriginOf(id) is { Length: > 0 } from ? $"\nArrivé de {from}." : string.Empty)}\nMaj + clic : en choisir plusieurs."));
            _detail.AddChild(ItemText.Action($"ACHETER  ·  {Coins.Text(BuyPrice(item))}", () => Buy(id, 1), _host.Purse.Copper >= BuyPrice(item)));
        }
        else if (kind == "back" && _host.Store.Sales.ElementAtOrDefault(id.ToInt()) is { } sale && _host.Items.TryGetValue(sale.ItemId, out ItemResource? gone))
        {
            _detail.AddChild(Facts($"{gone.Name} ×{sale.Count}", ItemText.Kind(gone), "Il te le rend au prix qu'il t'en a donné, jusqu'à ce soir."));
            _detail.AddChild(ItemText.Action($"RACHETER  ·  {Coins.Text(sale.Total)}", () => BuyBack(id), _host.Purse.Copper >= sale.Total));
        }
        else if (kind == "sell" && ItemText.ReadPile(id) is var chosen && _host.Items.TryGetValue(chosen.Id, out ItemResource? mine) && _host.Layout.Piles(_host.Inventory).ElementAtOrDefault(chosen.Pile) is { Count: var count })
        {
            id = chosen.Id;
            // Objet réservé par une collecte en cours : signalé, pas bloqué.
            int price = SellPrice(id);
            string expert = Keeper.BonusFor(id) > 1.0 ? ", et c'est sa partie : il paie mieux que le bazar" : string.Empty;
            _detail.AddChild(Facts(mine.Name, ItemText.Kind(mine) + (Wanted(id) ? "  ·  DEMANDÉ PAR UNE QUÊTE" : string.Empty), price > 0
                ? $"{mine.Description}\nOn t'en offre {Coins.Text(price)}{(count > 1 ? " pour le premier ; les suivants valent un peu moins" : string.Empty)}{expert}{Trend(id)}."
                : $"{mine.Description}\n{(Keeper.Buys(id) ? "Ça ne vaut rien, même en souriant." : $"{_person?.Name ?? "Le marchand"} n'en fait pas commerce.")}"));
            if (price > 0)
            {
                _detail.AddChild(ItemText.Action(count > 1 ? "VENDRE…" : $"VENDRE  ·  {Coins.Text(price)}", () => AskSale(id, chosen.Pile)));
            }
        }
        else
        {
            _detail.AddChild(ItemText.Muted("Survole un objet pour le voir de près. Maj + clic : en acheter plusieurs. « ! » : une quête le demande.", 1000f));
        }

        if (_host.Store.Last is { Sold: false } deal)
        {
            _detail.AddChild(ItemText.Action($"REPRENDRE ({ItemName(deal.ItemId)} ×{deal.Count})", TakeBack));
        }
    }

    private void BuyWeapon(string id)
    {
        string? text = _host.BuyWeapon(id);
        _host.Store.Settle();
        Pay(text is not null, text ?? "Ta bourse est trop légère.");
    }

    private void Buy(string id, int wanted)
    {
        if (!_host.Items.TryGetValue(id, out ItemResource? item))
        {
            return;
        }

        int bought = 0, paid = 0;
        while (bought < wanted && BuyPrice(item) is int cost && _host.Store.Buy(_host.Inventory, _host.Purse, id, cost))
        {
            _host.Market.Bought(id, 1);
            bought++;
            paid += cost;
        }

        if (bought > 0)
        {
            _host.Store.Remember(new Deal(id, bought, paid, Sold: false));
        }

        Pay(bought > 0, bought > 0 ? $"Acheté : {item.Name} ×{bought} pour {Coins.Text(paid)}." : _host.Store.Items.Count(id) == 0 ? "Il n'en reste plus." : "Ta bourse est trop légère.");
    }

    /// <summary>Le dernier échange est défait, au même prix.</summary>
    private void TakeBack()
    {
        string name = _host.Store.Last is { } deal ? ItemName(deal.ItemId) : string.Empty;
        bool done = _host.Store.Undo(_host.Inventory, _host.Purse, _host.Market);
        Pay(done, done ? $"« Bon. On va dire que ça n'a pas eu lieu. » ({name})" : "Trop tard pour revenir là-dessus.");
    }

    private static Control Facts(string name, string kind, string text)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddChild(new Label { Text = name.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel" });
        Label facts = ItemText.Muted(kind);
        facts.Tint(GoldColor);
        box.AddChild(facts);
        box.AddChild(ItemText.Muted(text));
        return box;
    }

    private int BuyPrice(ItemResource item) => _host.Market.Price(item.Id, MerchantStore.PriceOf(item.BuyPrice, item.Price));

    private int PurchaseValue(ItemResource item, int count) => _host.Market.PurchaseValue(item.Id, MerchantStore.PriceOf(item.BuyPrice, item.Price), count);

    private int SellPrice(string id) => SaleValue(id, 1);

    /// <summary>Ce qu'il paie pour le tout : chaque exemplaire fait baisser le prix du suivant.</summary>
    private int SaleValue(string id, int count) => _host.Items.TryGetValue(id, out ItemResource? item) && Keeper.Buys(id) ? _host.Market.SaleValue(id, item.Price, count, Keeper.BonusFor(id)) : 0;

    /// <summary>Ce qu'il donne de toute la camelote du sac.</summary>
    private int JunkValue(out int pieces)
    {
        var junk = _host.Inventory.Items.Where(kv => _host.Items.TryGetValue(kv.Key, out ItemResource? item) && item.IsJunk && SaleValue(kv.Key, kv.Value) > 0).ToList();
        pieces = junk.Sum(kv => kv.Value);
        return junk.Sum(kv => SaleValue(kv.Key, kv.Value));
    }

    /// <summary>Toute la camelote d'un coup (demande de l'auteur, 31/12/2026). Chaque sorte peut se racheter, comme une vente ordinaire.</summary>
    /// <returns>Ce que ça a rapporté.</returns>
    public int SellJunk()
    {
        int total = 0;
        foreach ((string id, int count) in _host.Inventory.Items.Where(kv => _host.Items.TryGetValue(kv.Key, out ItemResource? item) && item.IsJunk).ToList())
        {
            int gold = _host.Store.Sell(_host.Inventory, _host.Purse, id, count, SaleValue(id, count));
            total += gold;
            if (gold > 0)
            {
                _host.Market.Sold(id, count);
            }
        }

        _traded = string.Empty;
        Pay(total > 0, total > 0 ? $"Bon débarras : {Coins.Text(total)}." : $"{_person?.Name ?? "Le marchand"} n'en veut pas.");
        return total;
    }

    private int WeaponPrice(WeaponResource weapon) => _host.Market.Price($"w:{weapon.Id}", weapon.BuyPrice);

    private void Pay(bool done, string message)
    {
        if (done)
        {
            Game.Instance.Audio.Play(Sfx.Coins);
        }

        After(done, message);
    }

    private void Sell(string itemId, int count, int pile)
    {
        _host.Layout.Piles(_host.Inventory);
        int gold = _host.Store.Sell(_host.Inventory, _host.Purse, itemId, count, SaleValue(itemId, count));
        if (gold > 0)
        {
            _host.Market.Sold(itemId, count);
            _host.Layout.TakeFrom(pile, count);
            _traded = string.Empty;
        }

        Pay(gold > 0, gold > 0 ? $"Vendu : {ItemName(itemId)} ×{count} pour {Coins.Text(gold)}." : $"{_person?.Name ?? "Le marchand"} n'en veut pas.");
    }

    // ───────────────────────────── Atelier ─────────────────────────────

    private void BuildWorkshop()
        => _content.AddChild(new CraftPanel(_host, (done, message) =>
        {
            _message.Text = message;
            if (done)
            {
                _host.VillageChanged();
            }
            else
            {
                Game.Instance.Audio.PlayUi(UiSound.Error);
            }
        }));

    /// <summary>Tendance du cours, d'après le facteur du marché.</summary>
    private string Trend(string itemId) => _host.Market.Factor(itemId) switch
    {
        < 0.9 => "   ·   cours bas",
        > 1.1 => "   ·   cours haut",
        _ => string.Empty,
    };

    // ───────────────────────────── Auberge ─────────────────────────────

    private void BuildInn()
    {
        int price = _host.InnPrice;
        _content.AddChild(Muted("Un vrai lit : plus de fatigue, tous les PV, tout le mana. Et le matin vient tout seul."));
        var bill = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        bill.AddThemeConstantOverride("separation", 14);
        bill.AddChild(new Label { Text = price > 0 ? "Une chambre pour la nuit :" : "Ta chambre est prête. On ne te demande rien.", ThemeTypeVariation = "NoticeLabel" });
        if (price > 0)
        {
            bill.AddChild(new PurseView(price));
        }

        _content.AddChild(bill);
        AddInnChoice("UNE CHAMBRE", _host.Purse.Copper >= price, () =>
        {
            bool done = _host.SleepAtInn();
            if (done)
            {
                // La nuit tombe sur la fenêtre, et la referme.
                Game.Instance.Audio.Play(Sfx.Coins);
                return;
            }

            After(false, "Ta bourse est trop légère pour une chambre.");
        });

        _content.AddChild(new HSeparator());
        _content.AddChild(Muted($"Sans le sou ? {_person?.Name ?? "La cuisine"} a une pile d'écuelles. Lave-les, et le foin au-dessus des chevaux est à toi quelques heures."));
        bool useful = _host.Stamina.Current < _host.Stamina.Max * Inn.HayloftStamina;
        AddInnChoice("LA PLONGE  ·  GRATUIT", useful, () =>
        {
            bool done = _host.SleepInHayloft();
            After(done, done ? "Trente-sept écuelles plus tard, tu dors avec tes bottes. Un cheval a mangé ton oreiller." : "Tu n'as pas assez sommeil pour dormir là-haut.");
        });
    }

    private void AddInnChoice(string text, bool possible, Action chosen)
    {
        Button button = ActionButton(text, chosen);
        button.Disabled = !possible;
        button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        button.CustomMinimumSize = new Vector2(360, 0);
        _content.AddChild(button);
    }

    // ───────────────────────────── Entraînement ─────────────────────────────

    /// <summary>Leçons payantes qui changent une règle de base pour toujours (§4).</summary>
    private void BuildTraining()
    {
        if (_person?.TeachesMagic == true)
        {
            BuildMaster();
            return;
        }

        _content.AddChild(Muted("Ce que tu apprends ici est acquis pour toujours."));
        foreach ((TrainingResource training, bool learned, bool rankOk) in _host.Trainings)
        {
            var panel = new PanelContainer { ThemeTypeVariation = "Row" };
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 16);
            panel.AddChild(row);
            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            string state = learned ? "   ·   ACQUIS" : rankOk ? string.Empty : $"   ·   RANG {(AdventurerRank)training.MinRank} REQUIS";
            text.AddChild(new Label { Text = training.Name.ToUpperInvariant() + state, ThemeTypeVariation = "NoticeLabel" }.Tint(learned ? ReadyColor : rankOk ? Inks.Text : LockedColor));
            text.AddChild(Muted(training.Description));
            row.AddChild(text);
            if (!learned)
            {
                Button learn = ActionButton($"SUIVRE  ·  {Coins.Text(training.Price)}", () =>
                {
                    string? result = _host.Learn(training.Id);
                    After(result is not null, result ?? "Impossible : rang ou bourse insuffisants.");
                });
                learn.Disabled = !rankOk || _host.Purse.Copper < training.Price;
                row.AddChild(learn);
            }

            _content.AddChild(panel);
        }
    }

    // ───────────────────────────── Maître des arcanes ─────────────────────────────

    /// <summary>Le maître n'ouvre sa porte qu'à ceux dont la magie a déjà pris racine (voir <see cref="MagicPath"/>).</summary>
    private void BuildMaster()
    {
        MagicPath magic = _host.Magic;
        MagicRulesResource rules = _host.MagicRules;
        _content.AddChild(new SectionTitle($"{(_person?.Name ?? rules.MasterName).ToUpperInvariant()}, ARCANES"));
        if (!magic.WorthyOfMaster)
        {
            string answer = magic.Awakened
                ? $"« Un noyau ? Chez vous ? … Il tremble. Revenez quand il tiendra debout. » (magie {magic.Level} / {rules.MasterLevel})"
                : "« On naît mage, ou on ne l'est pas. La porte est derrière vous. Elle grince, ne vous en faites pas. »";
            _content.AddChild(Muted(answer));
            return;
        }

        _content.AddChild(Muted($"« Quarante ans que j'enseigne que c'est impossible. Asseyez-vous. » (magie {magic.Level})"));
        foreach ((SpellLessonResource lesson, bool learned) in _host.SpellLessons)
        {
            CardResource card = lesson.Card!;
            bool ready = magic.Level >= lesson.MinLevel;
            var panel = new PanelContainer { ThemeTypeVariation = "Row" };
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 16);
            panel.AddChild(row);
            row.AddChild(new TextureRect { Texture = card.Illustration, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, CustomMinimumSize = new Vector2(64, 64), ClipContents = true });
            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            string state = learned ? "   ·   ACQUIS" : ready ? string.Empty : $"   ·   MAGIE NIV. {lesson.MinLevel} REQUISE";
            text.AddChild(new Label { Text = card.Name.ToUpperInvariant() + state, ThemeTypeVariation = "NoticeLabel" }.Tint(learned ? ReadyColor : ready ? Inks.Text : LockedColor));
            text.AddChild(Muted($"{card.CostText(card.Cost)}. {card.Describe().Replace('\n', ' ')}"));
            row.AddChild(text);
            if (!learned)
            {
                Button learn = ActionButton($"APPRENDRE  ·  {Coins.Text(lesson.Price)}", () =>
                {
                    string? result = _host.LearnSpell(card.Id);
                    Pay(result is not null, result ?? "Impossible : magie ou bourse insuffisante.");
                });
                learn.Disabled = !ready || _host.Purse.Copper < lesson.Price;
                row.AddChild(learn);
            }

            _content.AddChild(panel);
        }
    }

    // ───────────────────────────── Outils ─────────────────────────────

    private string ItemName(string id) => _host.Items.TryGetValue(id, out ItemResource? item) ? item.Name : id;

    private static Label Muted(string text) => new()
    {
        Text = text,
        ThemeTypeVariation = "MutedLabel",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(600, 0),
    };

    private static Button ActionButton(string text, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(170, 0) }.WithGlyph();
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += pressed;
        return button;
    }
}
