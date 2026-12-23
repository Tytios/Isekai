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

    Guild Guild { get; }

    /// <summary>Étal du marchand : son propre inventaire.</summary>
    MerchantStore Store { get; }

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

    /// <summary>Habitants : identifiant, nom, rôle, activité, présent (pas chez lui).</summary>
    IReadOnlyList<(string Id, string Name, string Role, string Activity, bool Present)> Villagers { get; }

    /// <summary>Parler à un habitant : sa réplique.</summary>
    string Talk(string villagerId);

    /// <summary>Entraînements : données, déjà suivi, rang suffisant.</summary>
    IReadOnlyList<(TrainingResource Data, bool Learned, bool RankOk)> Trainings { get; }

    /// <summary>Suit un entraînement ; renvoie le texte à afficher (null si refusé).</summary>
    string? Learn(string trainingId);

    /// <summary>Nuit à l'auberge (paie, soigne, repose) ; faux si la bourse est trop légère.</summary>
    bool SleepAtInn();

    /// <summary>Rend une quête et verse la récompense ; renvoie le texte à afficher (null si refusé).</summary>
    string? TurnInQuest(string questId);

    /// <summary>Quelque chose a changé (sauvegarde, interface d'exploration).</summary>
    void VillageChanged();
}

/// <summary>
/// Fenêtre du village (notes de conception §10) : l'auberge (repos complet, payant), le marchand
/// (son étal et le sac, en icônes), l'atelier (métiers) et la guilde d'aventuriers (tableau de quêtes, rang). Construite en code,
/// aux couleurs de la charte, comme le feu de camp.
/// </summary>
/// <remarks>
/// Comme <see cref="CampMenu"/>, la fenêtre ne garde aucun état : elle relit l'hôte et se
/// reconstruit après chaque action. Les règles viennent de <c>Isekai.Simulation.Town</c>.
/// </remarks>
public partial class VillageMenu : CanvasLayer
{
    private enum Tab
    {
        Guild,
        Merchant,
        Inn,
        People,
        Training,
        Workshop,
    }

    private static readonly Color GoldColor = new(1f, 0.82f, 0.35f);
    private static readonly Color ReadyColor = new(0.45f, 0.95f, 0.6f);
    private static readonly Color LockedColor = new(0.549f, 0.608f, 0.69f);

    private IVillageHost _host = null!;
    private Tab _tab = Tab.Guild;
    private MenuBanner _title = null!;
    private Label _summary = null!;
    private Label _message = null!;
    private VBoxContainer _content = null!;
    private VBoxContainer _footer = null!;
    private readonly Dictionary<Tab, Button> _tabButtons = new();

    /// <summary>Objet choisi chez le marchand : « buy:id », « sell:id » ou « weapon:id ».</summary>
    private string _traded = string.Empty;

    /// <summary>Le joueur quitte le village.</summary>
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

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(1180, 820) };
        center.AddChild(window);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        window.AddChild(box);

        _title = new MenuBanner("banner_village", string.Empty, 110f, 0.6f);
        box.AddChild(_title);
        _summary = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_summary);

        var tabs = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        tabs.AddThemeConstantOverride("separation", 10);
        var group = new ButtonGroup();
        foreach ((Tab tab, string text) in new[] { (Tab.Guild, "GUILDE"), (Tab.Merchant, "MARCHAND"), (Tab.Inn, "AUBERGE"), (Tab.People, "HABITANTS"), (Tab.Training, "ENTRAÎNEMENT"), (Tab.Workshop, "ATELIER") })
        {
            var button = new Button { Text = text, ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(172, 0) };
            button.Pressed += () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Click);
                _tab = tab;
                _message.Text = string.Empty;
                Refresh();
            };
            button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
            _tabButtons[tab] = button;
            tabs.AddChild(button);
        }

        box.AddChild(tabs);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _content.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(_content);
        box.AddChild(scroll);
        // Toujours visible sous la liste : le détail de l'objet choisi chez le marchand.
        _footer = new VBoxContainer();
        box.AddChild(_footer);

        _message = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, Modulate = GoldColor, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_message);

        var leave = new Button { Text = "PARTIR", CustomMinimumSize = new Vector2(240, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        leave.Pressed += Close;
        box.AddChild(leave);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && inputEvent.IsActionPressed(InputActions.Cancel))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <param name="host">Le contrôleur du monde.</param>
    /// <param name="tab">Onglet à montrer (0 guilde, 1 marchand, 2 auberge, 3 habitants, 4 entraînement, 5 atelier) ; sinon le dernier ouvert.</param>
    public void Open(IVillageHost host, int? tab = null)
    {
        _host = host;
        _tab = tab is { } index ? (Tab)Math.Clamp(index, 0, 5) : _tab;
        _message.Text = string.Empty;
        _tabButtons[_tab].ButtonPressed = true;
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
        Guild guild = _host.Guild;
        (int hp, int maxHp) = _host.Health;
        string next = guild.NextRankPoints is { } points ? $"{guild.RankPoints} / {points} pts" : $"{guild.RankPoints} pts";
        _title.Title = _host.Village.Name;
        _title.Show(_tab switch { Tab.Merchant => "banner_trade", Tab.Training => "banner_training", Tab.Workshop => "banner_craft", _ => "banner_village" }, 0.55f);
        _summary.Text = $"BOURSE {_host.Purse.Gold} COURONNES  ·  RANG {guild.Rank} ({next})  ·  PV {hp} / {maxHp}  ·  ENDURANCE {_host.Stamina.Current} / {_host.Stamina.Max}  ·  {Isekai.Simulation.Town.DayClock.Format(_host.Hour)}";

        ItemText.Clear(_footer);
        foreach (Node child in _content.GetChildren())
        {
            child.QueueFree();
        }

        switch (_tab)
        {
            case Tab.Guild:
                BuildGuild();
                break;
            case Tab.Merchant:
                BuildMerchant();
                break;
            case Tab.People:
                BuildPeople();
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
    }

    // ───────────────────────────── Guilde ─────────────────────────────

    private void BuildGuild()
    {
        Guild guild = _host.Guild;
        _content.AddChild(Muted($"Tableau des quêtes. Tu peux en mener {guild.MaxActive} à la fois ; une quête rendue revient au tableau après un temps. Les quêtes réussies font monter ton rang d'aventurier."));
        foreach (QuestDefinition quest in guild.Quests)
        {
            _content.AddChild(BuildQuestRow(quest));
        }

        // Groupes d'aventuriers à engager (§10) : ils escortent le héros et combattent avec lui.
        var parties = _host.HireableParties;
        if (parties.Count > 0)
        {
            _content.AddChild(new HSeparator());
            _content.AddChild(new SectionTitle("GROUPES D'AVENTURIERS"));
            _content.AddChild(Muted("Un groupe engagé te rejoint et t'escorte un moment ; il combat à tes côtés. Sans contrat, un groupe en bonne santé tout proche vient parfois prêter main-forte."));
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
                    Button hire = ActionButton($"ENGAGER ({price})", () =>
                    {
                        string? result = _host.HireParty(name);
                        After(result is not null, result ?? "Ta bourse est trop légère.");
                    });
                    hire.Disabled = _host.Purse.Gold < price;
                    row.AddChild(hire);
                }

                _content.AddChild(panel);
            }
        }
    }

    private Control BuildQuestRow(QuestDefinition quest)
    {
        Guild guild = _host.Guild;
        double now = _host.PlaySeconds;
        QuestStatus status = guild.StatusOf(quest, _host.Inventory, now);

        var panel = new PanelContainer { ThemeTypeVariation = "Row" };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        panel.AddChild(row);

        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 2);
        row.AddChild(text);

        string rank = $"RANG {quest.MinRank}";
        text.AddChild(new Label { Text = $"{quest.Title.ToUpperInvariant()}   ·   {rank}", ThemeTypeVariation = "NoticeLabel", Modulate = status == QuestStatus.Locked ? LockedColor : Colors.White });
        text.AddChild(Muted(quest.Description));

        string target = quest.Kind == QuestKind.Hunt ? $"Chasse : {_host.MonsterName(quest.TargetId)}" : $"Rapporter : {ItemName(quest.TargetId)}";
        string progress = status is QuestStatus.Active or QuestStatus.Ready ? $"{guild.Progress(quest, _host.Inventory)} / {quest.Count}" : $"×{quest.Count}";
        text.AddChild(new Label { Text = $"{target} {progress}   ·   Récompense : {quest.RewardGold} couronnes, {quest.RewardXp} XP, {quest.RankPoints} pts de rang", Modulate = status == QuestStatus.Ready ? ReadyColor : GoldColor });

        var actions = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, CustomMinimumSize = new Vector2(190, 0) };
        actions.AddThemeConstantOverride("separation", 6);
        row.AddChild(actions);

        switch (status)
        {
            case QuestStatus.Available:
                actions.AddChild(ActionButton("ACCEPTER", () =>
                {
                    bool done = guild.Accept(quest.Id, _host.Inventory, _host.PlaySeconds);
                    After(done, done ? $"Quête acceptée : {quest.Title}." : $"Tu mènes déjà {guild.MaxActive} quêtes : rends-en ou abandonnes-en une.");
                }));
                break;
            case QuestStatus.Ready:
                actions.AddChild(ActionButton("RENDRE", () =>
                {
                    string? result = _host.TurnInQuest(quest.Id);
                    After(result is not null, result ?? "Impossible de rendre cette quête.");
                }));
                break;
            case QuestStatus.Active:
                actions.AddChild(new Label { Text = "EN COURS", HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "MutedLabel" });
                actions.AddChild(ActionButton("ABANDONNER", () =>
                {
                    bool done = guild.Abandon(quest.Id);
                    After(done, $"Quête abandonnée : {quest.Title}.");
                }));
                break;
            case QuestStatus.Renewing:
                actions.AddChild(new Label { Text = $"DE RETOUR DANS\n{FormatDuration(guild.RenewsIn(quest, now))}", HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "MutedLabel" });
                break;
            default:
                actions.AddChild(new Label { Text = $"RÉSERVÉE AU\nRANG {quest.MinRank}", HorizontalAlignment = HorizontalAlignment.Center, Modulate = LockedColor });
                break;
        }

        return panel;
    }

    private static string FormatDuration(double seconds)
    {
        int total = (int)Math.Ceiling(seconds);
        return total >= 60 ? $"{total / 60} min {total % 60:00} s" : $"{total} s";
    }

    // ───────────────────────────── Marchand ─────────────────────────────

    /// <summary>
    /// L'étal à gauche, le sac à droite, en icônes : on choisit un objet, son détail et son prix
    /// s'affichent dessous. Ce qu'on vend rejoint l'étal, et peut se racheter.
    /// </summary>
    private void BuildMerchant()
    {
        var columns = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        columns.AddThemeConstantOverride("separation", 30);
        _content.AddChild(columns);

        IEnumerable<ItemSlot> weapons = _host.Village.WeaponStock
            .Where(w => w.BuyPrice > 0 && !_host.OwnsWeapon(w.Id))
            .Select(w => TradeSlot($"weapon:{w.Id}", w.Icon, w.Name, $"{w.BuyPrice}", w.BuyPrice <= _host.Purse.Gold));
        IEnumerable<ItemSlot> stall = _host.Store.Items.Items
            .Where(kv => _host.Items.ContainsKey(kv.Key))
            .OrderBy(kv => _host.Items[kv.Key].Gear == GearKind.None ? 0 : 1)
            .ThenBy(kv => BuyPrice(_host.Items[kv.Key]))
            .Select(kv => TradeSlot($"buy:{kv.Key}", _host.Items[kv.Key].Icon, $"{_host.Items[kv.Key].Name} ×{kv.Value}", $"{BuyPrice(_host.Items[kv.Key])}", BuyPrice(_host.Items[kv.Key]) <= _host.Purse.Gold));
        columns.AddChild(TradeColumn("L'ÉTAL  ·  PRIX EN COURONNES", weapons.Concat(stall)));

        IEnumerable<ItemSlot> mine = _host.Inventory.Items
            .Select(kv => TradeSlot($"sell:{kv.Key}", _host.Items.GetValueOrDefault(kv.Key)?.Icon, ItemName(kv.Key), $"×{kv.Value}", SellPrice(kv.Key) > 0));
        columns.AddChild(TradeColumn("TON SAC", mine));

        var panel = new PanelContainer { ThemeTypeVariation = "Row", CustomMinimumSize = new Vector2(0, 130) };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        panel.AddChild(row);
        _footer.AddChild(panel);
        BuildTradeDetail(row);
    }

    private static Control TradeColumn(string title, IEnumerable<ItemSlot> slots)
    {
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        column.AddChild(new SectionTitle(title));
        column.AddChild(ItemSlot.Grid(slots, columns: 6, minimum: 18));
        return column;
    }

    private ItemSlot TradeSlot(string key, Texture2D? icon, string name, string corner, bool possible)
    {
        var slot = new ItemSlot(icon, name, corner, _traded == key) { Modulate = possible ? Colors.White : new Color(0.55f, 0.58f, 0.68f) };
        slot.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _traded = key;
            _message.Text = string.Empty;
            Refresh();
        };
        return slot;
    }

    private void BuildTradeDetail(HBoxContainer row)
    {
        string[] key = _traded.Split(':');
        string id = key.ElementAtOrDefault(1) ?? string.Empty;
        if (key[0] == "weapon" && _host.Weapons.TryGetValue(id, out WeaponResource? weapon) && !_host.OwnsWeapon(id))
        {
            row.AddChild(Facts(weapon.Name, ItemText.Weapon(weapon), $"{weapon.Description}\nCartes : {string.Join(", ", weapon.Cards.Select(c => c.Name))}."));
            row.AddChild(ItemText.Action($"ACHETER ({weapon.BuyPrice})", () =>
            {
                string? text = _host.BuyWeapon(weapon.Id);
                Pay(text is not null, text ?? "Ta bourse est trop légère.");
            }, _host.Purse.Gold >= weapon.BuyPrice));
        }
        else if (key[0] == "buy" && _host.Items.TryGetValue(id, out ItemResource? item) && _host.Store.Items.Count(id) > 0)
        {
            int cost = BuyPrice(item);
            row.AddChild(Facts(item.Name, ItemText.Kind(item), item.Description));
            row.AddChild(ItemText.Action($"ACHETER ({cost})", () =>
            {
                bool done = _host.Store.Buy(_host.Inventory, _host.Purse, id, cost);
                if (done)
                {
                    _host.Market.Bought(id, 1);
                }

                Pay(done, done ? $"Acheté : {item.Name} pour {cost} couronnes." : "Ta bourse est trop légère.");
            }, _host.Purse.Gold >= cost));
        }
        else if (key[0] == "sell" && _host.Items.TryGetValue(id, out ItemResource? mine) && _host.Inventory.Count(id) is > 0 and int count)
        {
            // Objet réservé par une collecte en cours : signalé, pas bloqué.
            bool wanted = _host.Guild.ActiveQuests.Any(q => q.Kind == QuestKind.Gather && q.TargetId == id);
            int price = SellPrice(id);
            row.AddChild(Facts(mine.Name, ItemText.Kind(mine) + (wanted ? "  ·  DEMANDÉ PAR UNE QUÊTE" : string.Empty), price > 0 ? $"{mine.Description}\nIl en offre {price} couronnes pièce{Trend(id)}." : $"{mine.Description}\nLe marchand n'en veut pas."));
            if (price > 0)
            {
                row.AddChild(ItemText.Action("VENDRE 1", () => Sell(id, 1)));
                row.AddChild(ItemText.Action($"TOUT ({price * count})", () => Sell(id, count)));
            }
        }
        else
        {
            row.AddChild(ItemText.Muted("Choisis un objet de l'étal pour l'acheter, ou de ton sac pour le vendre. L'étal se remplit chaque matin.", 600f));
        }
    }

    private static Control Facts(string name, string kind, string text)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddChild(new Label { Text = name.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel" });
        Label facts = ItemText.Muted(kind);
        facts.Modulate = GoldColor;
        box.AddChild(facts);
        box.AddChild(ItemText.Muted(text));
        return box;
    }

    private int BuyPrice(ItemResource item) => _host.Market.Price(item.Id, MerchantStore.PriceOf(item.BuyPrice, item.Price));

    private int SellPrice(string id) => _host.Items.TryGetValue(id, out ItemResource? item) ? _host.Market.Price(id, item.Price) : 0;

    private void Pay(bool done, string message)
    {
        if (done)
        {
            Game.Instance.Audio.Play(Sfx.Coins);
        }

        After(done, message);
    }

    private void Sell(string itemId, int count)
    {
        int gold = _host.Store.Sell(_host.Inventory, _host.Purse, itemId, count, SellPrice(itemId));
        if (gold > 0)
        {
            _host.Market.Sold(itemId, count);
        }

        Pay(gold > 0, gold > 0 ? $"Vendu : {ItemName(itemId)} ×{count} pour {gold} couronnes." : "Le marchand refuse.");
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
        int price = _host.Village.InnPrice;
        (int hp, int maxHp) = _host.Health;
        bool needsRest = Inn.NeedsRest(hp, maxHp, _host.Stamina);
        _content.AddChild(Muted("Une vraie nuit dans un lit : tous les PV et toute l'endurance reviennent. Le feu de camp, lui, ne remonte l'endurance qu'en partie."));
        _content.AddChild(new Label { Text = $"Une chambre pour la nuit : {price} couronnes.", ThemeTypeVariation = "NoticeLabel", Modulate = GoldColor, HorizontalAlignment = HorizontalAlignment.Center });

        Button sleep = ActionButton(needsRest ? "DORMIR" : "DÉJÀ REPOSÉ", () =>
        {
            bool done = _host.SleepAtInn();
            After(done, done ? "Tu dors d'une traite. PV et endurance au maximum." : "Ta bourse est trop légère pour une chambre.");
        });
        sleep.Disabled = !needsRest;
        sleep.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        sleep.CustomMinimumSize = new Vector2(260, 0);
        _content.AddChild(sleep);
    }

    // ───────────────────────────── Habitants ─────────────────────────────

    /// <summary>Les habitants (§11) : où ils sont à cette heure, et ce qu'ils ont à dire.</summary>
    private void BuildPeople()
    {
        _content.AddChild(Muted($"Il est {DayClock.Format(_host.Hour)}. Chacun vaque à ses occupations ; la nuit, la plupart rentrent chez eux."));
        foreach ((string id, string name, string role, string activity, bool present) in _host.Villagers)
        {
            var panel = new PanelContainer { ThemeTypeVariation = "Row" };
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 16);
            panel.AddChild(row);
            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            text.AddChild(new Label { Text = $"{name.ToUpperInvariant()}   ·   {role}", ThemeTypeVariation = "NoticeLabel", Modulate = present ? Colors.White : LockedColor });
            text.AddChild(Muted(activity));
            row.AddChild(text);
            Button talk = ActionButton("PARLER", () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Click);
                _message.Text = _host.Talk(id);
            });
            talk.Disabled = !present;
            row.AddChild(talk);
            _content.AddChild(panel);
        }
    }

    // ───────────────────────────── Entraînement ─────────────────────────────

    /// <summary>Leçons payantes qui changent une règle de base pour toujours (§4).</summary>
    private void BuildTraining()
    {
        _content.AddChild(Muted("Les miliciens et la guilde entraînent les aventuriers qui en ont les moyens. Un entraînement suivi l'est pour toujours."));
        foreach ((TrainingResource training, bool learned, bool rankOk) in _host.Trainings)
        {
            var panel = new PanelContainer { ThemeTypeVariation = "Row" };
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 16);
            panel.AddChild(row);
            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            string state = learned ? "   ·   ACQUIS" : rankOk ? string.Empty : $"   ·   RANG {(AdventurerRank)training.MinRank} REQUIS";
            text.AddChild(new Label { Text = training.Name.ToUpperInvariant() + state, ThemeTypeVariation = "NoticeLabel", Modulate = learned ? ReadyColor : rankOk ? Colors.White : LockedColor });
            text.AddChild(Muted(training.Description));
            row.AddChild(text);
            if (!learned)
            {
                Button learn = ActionButton($"SUIVRE ({training.Price})", () =>
                {
                    string? result = _host.Learn(training.Id);
                    After(result is not null, result ?? "Impossible : rang ou bourse insuffisants.");
                });
                learn.Disabled = !rankOk || _host.Purse.Gold < training.Price;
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
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(170, 0) };
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += pressed;
        return button;
    }
}
