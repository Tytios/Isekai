using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Controls;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>
/// Interface du monde et du combat, aux couleurs de la charte (fenêtres « système ») :
/// état du héros, main de cartes, ennemis, boutons d'action, bannière de tour et avis.
/// </summary>
/// <remarks>
/// <para>
/// L'interface est construite en code : sa structure dépend de l'état du combat (nombre de
/// cartes, d'ennemis), et tout son style vient du thème du projet. Elle ne connaît pas les
/// règles : le contrôleur lui donne des textes et des cartes déjà évaluées (coût, jouable),
/// et elle remonte les clics par des événements C#.
/// </para>
/// <para>
/// Les conteneurs plein écran laissent passer la souris (<see cref="Control.MouseFilterEnum.Ignore"/>) :
/// un clic hors des boutons atteint le monde 3D (choix de case).
/// </para>
/// </remarks>
public partial class CombatHud : CanvasLayer
{
    private const float CardWidth = 158f;
    private const float CardHeight = 250f;

    // Bandeau d'illustration en haut des cartes (partagé avec le feu de camp).
    internal const float CardArtHeight = 96f;

    private static readonly Color HpColor = Inks.Ember;
    private static readonly Color DpColor = Inks.Halo;
    private static readonly Color StaminaColor = Inks.Stamina;

    private Label _heroName = null!;
    private TextureRect _heroPortrait = null!;
    private Gauge _hpBar = null!;
    private Gauge _dpBar = null!;
    private Gauge _manaBar = null!;
    private Label _hpLabel = null!;
    private Label _dpLabel = null!;
    private Gauge _staminaBar = null!;
    private ProgressBar _breathBar = null!;
    private Label _staminaLabel = null!;
    private Label _heroExtra = null!;
    private string _heroDetail = string.Empty;
    private string _staminaText = string.Empty;
    private Label _banner = null!;
    private Label _goal = null!;
    private HBoxContainer _timer = null!;
    private Label _timerName = null!;
    private Label _timerCount = null!;
    private Hourglass _hourglass = null!;
    private string? _timing;
    private PanelContainer _enemyPanel = null!;
    private VBoxContainer _enemyList = null!;
    private Label _hint = null!;
    private CardHand _hand = null!;
    private Control _combatActions = null!;
    private Button _endTurnButton = null!;
    private Button _fleeButton = null!;
    private Label _controls = null!;
    private Control _noticeLayer = null!;
    private Label _noticeHeader = null!;
    private Label _noticeText = null!;
    private Button _noticeButton = null!;
    private Action? _noticeAction;
    private VBoxContainer _noticeGains = null!;
    private HFlowContainer _noticeSigns = null!;
    private Button _noticeFold = null!;
    private ScrollContainer _noticeDetail = null!;
    private Label _noticeDetailText = null!;
    private IReadOnlyList<CardGain> _foldedGains = Array.Empty<CardGain>();
    private static bool _unfolded;

    /// <summary>XP gagnée par une carte en fin de combat, à animer (§7.12).</summary>
    public sealed record CardGain(string Name, Texture2D? Art, int Gained, IReadOnlyList<XpSegment> Segments);

    /// <summary>Une chose à retenir du combat : une image, deux mots. Dorée : un vrai progrès.</summary>
    public sealed record FightSign(Texture2D? Icon, string Text, string Tip, bool Gold = false);

    /// <summary>Une carte de la main, déjà évaluée par le contrôleur.</summary>
    public sealed record HandCard(CardInstance Card, int Cost, bool Playable, bool Selected, string Details, Texture2D? Art, float? Xp = null, string? Text = null, int Path = 0);

    /// <summary>Un ennemi dans la liste : en-tête (nom, PV), intention, et leurs images.</summary>
    public sealed record EnemyRow(Texture2D? Portrait, string Header, string Intent, Texture2D? IntentArt, Color IntentColor)
    {
        /// <summary>Son numéro dans le combat ; aucun : la ligne ne se clique pas.</summary>
        public int? Id { get; init; }
    }

    /// <summary>Les ennemis hors de l'écran, au bord.</summary>
    public FoeMarks Foes { get; } = new() { Name = "Foes" };

    /// <summary>Le bouton « prêt » ou « valider », à l'écran.</summary>
    public Rect2 EndTurnFrame => _endTurnButton.GetGlobalRect();

    /// <summary>Cette carte de la main, à l'écran.</summary>
    public Rect2? CardFrame(CardInstance card) => _hand.FrameOf(card);

    /// <summary>Le joueur a cliqué une carte de sa main.</summary>
    public event Action<CardInstance>? CardPressed;

    /// <summary>Une carte commence à être glissée depuis la main.</summary>
    public event Action<CardInstance>? CardDragStarted;

    /// <summary>Une carte glissée est lâchée sur le terrain (position à l'écran).</summary>
    public event Action<CardInstance, Vector2>? CardDropped;

    public event Action? EndTurnPressed;

    public event Action? FleePressed;

    /// <summary>Le joueur sort l'arme de son dos, ou y renonce.</summary>
    public event Action? SwapPressed;

    public override void _Ready()
    {
        var root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        root.AddChild(BuildWound());
        root.AddChild(BuildHeroPanel());
        root.AddChild(Noise);
        root.AddChild(Foes);
        root.AddChild(BuildBanner());
        root.AddChild(BuildGoal());
        root.AddChild(BuildTimer());
        root.AddChild(BuildInitiativeBar());
        root.AddChild(BuildEnemyPanel());
        root.AddChild(BuildHandArea());
        root.AddChild(BuildActions());
        root.AddChild(BuildControlsHint());
        Reaction = new ReactionRing { Name = "Reaction" };
        root.AddChild(Reaction);
        root.AddChild(BuildNotice());

        ShowExploration();
        InputActions.Changed += RefreshControls;
    }

    // Aide des commandes : réécrite quand le joueur change ses touches.
    private Func<string> _controlsText = () => string.Empty;

    private static string K(string action) => InputActions.KeyOf(action);

    private static string Pad(PadContext context, PadOrder order) => Game.Instance.Pad.NameOf(context, order);

    private static string Walk => InputActions.OnPad ? InputActions.MoveKeys : Game.Instance.Settings.KeyboardMovement ? $"{InputActions.MoveKeys} OU CLIC" : "CLIC";

    private void SetControls(Func<string> text)
    {
        _controlsText = text;
        RefreshControls();
    }

    private void RefreshControls() => _controls.Text = _controlsText();

    public override void _ExitTree() => InputActions.Changed -= RefreshControls;

    private static string Keys() => $"{K(InputActions.Interact)} : AGIR   ·   {K(InputActions.Deck)} : DECK   ·   {K(InputActions.Bag)} : SAC   ·   {K(InputActions.Journal)} : QUÊTES   ·   {K(InputActions.WorldMap)} : CARTE   ·   {(InputActions.OnPad ? Pad(PadContext.Walk, PadOrder.Back) : "ÉCHAP")} : PAUSE";

    /// <summary>Mode exploration : seul l'état du héros et l'aide des commandes sont visibles.</summary>
    public void ShowExploration()
    {
        _banner.Visible = false;
        _goal.Visible = false;
        _initiativeBar.Visible = false;
        _planBar.Visible = false;
        _timer.Visible = false;
        Foes.Show(System.Array.Empty<FoeMark>());
        _enemyPanel.Visible = false;
        _hand.GetParent<Control>().Visible = false;
        _combatActions.Visible = false;
        // Six touches, pas quinze : les autres sont dans le menu de pause (options, touches).
        SetControls(Keys);
        _controls.Visible = true;
        _heroFighting = false;
        RefreshHeroLines();
    }

    /// <summary>Mode hameau (§11.1) : comme l'exploration, avec l'aide des commandes du hameau.</summary>
    public void ShowHamlet()
    {
        ShowExploration();
    }

    /// <summary>Mode combat : main, ennemis, actions.</summary>
    public void ShowCombat()
    {
        _banner.Visible = true;
        _goal.Visible = true;
        _enemyPanel.Visible = true;
        _hand.GetParent<Control>().Visible = true;
        _combatActions.Visible = true;
        SetControls(() => InputActions.OnPad
            ? $"{Pad(PadContext.Fight, PadOrder.PagePrevious)} ET {Pad(PadContext.Fight, PadOrder.PageNext)} : CARTES   ·   {Pad(PadContext.Fight, PadOrder.Aim)} : JOUER   ·   {Pad(PadContext.Fight, PadOrder.Undo)} : ANNULER   ·   {Pad(PadContext.Fight, PadOrder.EndTurn)} : VALIDER"
            : $"CLIC DROIT : ANNULER   ·   GARDER {K(InputActions.CombatSpeed)} : ACCÉLÉRER");
        _heroFighting = true;
        RefreshHeroLines();
    }

    /// <summary>État du héros (PV toujours ; PD et extras en combat).</summary>
    public void UpdateHero(string name, int level, int hp, int maxHp, int decisionPoints, int maxDecisionPoints, string extra, int steps = 0)
    {
        _heroName.Text = $"{name.ToUpperInvariant()}   ·   NIV. {level}";
        _danger = maxHp > 0 && hp > 0 ? Mathf.Clamp(1f - (hp / (maxHp * 0.3f)), 0f, 1f) : 0f;
        _hpBar.Set(hp, maxHp);
        _dpBar.Set(decisionPoints, maxDecisionPoints);
        _hasPoints = maxDecisionPoints > 0;
        _hpLabel.Text = $"PV  {hp} / {maxHp}";
        _dpLabel.Text = $"PD  {decisionPoints} / {maxDecisionPoints}   ·   PAS  {steps}";
        _heroDetail = extra;
        RefreshHeroLines();
    }

    /// <summary>Mana du héros. En combat, le maximum reste celui d'avant le combat ; sans éveil, pas de jauge.</summary>
    public void UpdateMana(int mana, int? maxMana = null)
    {
        _maxMana = maxMana ?? _maxMana;
        _manaBar.Set(mana, _maxMana);
        _manaBar.Visible = _maxMana > 0;
    }

    /// <summary>Barre d'endurance (fatigue, §7.8) et palier atteint, avec ses effets.</summary>
    /// <param name="stamina">Endurance actuelle.</param>
    /// <param name="maxStamina">Endurance maximale.</param>
    /// <param name="stage">Palier de fatigue et ses effets, en clair.</param>
    /// <param name="severity">0 = reposé … 3 = épuisé : la barre vire au rouge.</param>
    public void UpdateStamina(int stamina, int maxStamina, string stage, int severity)
    {
        _staminaBar.Set(stamina, maxStamina);
        _staminaBar.Modulate = severity switch
        {
            0 => Colors.White,
            1 => new Color(1.6f, 1.25f, 0.4f),
            _ => new Color(2.2f, 0.6f, 0.6f),
        };
        _staminaText = $"ENDURANCE  {stamina} / {maxStamina}   ·   {stage}";
        RefreshHeroLines();
    }

    /// <summary>Souffle du sprint : fine barre claire, qui s'efface une fois pleine ; braise à bout de souffle.</summary>
    public void UpdateBreath(float level, bool winded, bool shown)
    {
        // Sa place reste réservée : le panneau ne change pas de taille à chaque course.
        _breathBar.Value = level;
        _breathBar.Modulate = (winded ? new Color(1f, 0.35f, 0.4f) : Colors.White) with { A = shown && level < 0.999f ? 1f : 0f };
    }

    public void SetBanner(string text) => _banner.Text = text;

    /// <summary>But du combat, sous le numéro du tour (vide : rien à dire).</summary>
    public void SetGoal(string text, Isekai.Simulation.Combat.FightGoalState state)
    {
        _goal.Text = text;
        _goal.Visible = text.Length > 0;
        _goal.AddThemeColorOverride("font_color", state switch
        {
            Isekai.Simulation.Combat.FightGoalState.Reached => new Color(0.66f, 0.95f, 0.72f),
            Isekai.Simulation.Combat.FightGoalState.Missed => new Color(0.72f, 0.72f, 0.76f),
            _ => new Color(1f, 0.87f, 0.55f),
        });
    }

    /// <summary>
    /// Sablier sous le bandeau : « null » le cache. En rouge sous 10 s, pour prévenir que le tour
    /// va se finir tout seul.
    /// </summary>
    /// <param name="label">Ce qui est minuté (« PRÉPARATION », « TON TOUR »…).</param>
    /// <param name="seconds">Secondes restantes.</param>
    public void SetTimer(string? label, double seconds = 0)
    {
        _timer.Visible = label is not null;
        if (label is null)
        {
            _timing = null;
            return;
        }

        if (_timing != label)
        {
            _timing = label;
            _hourglass.Restart(seconds);
        }

        int shown = (int)System.Math.Ceiling(seconds);
        _hourglass.Set(seconds);
        _timerName.Text = label;
        _timerCount.Text = $"{shown / 60}:{shown % 60:00}";
        _timerCount.AddThemeColorOverride("font_color", seconds <= Hourglass.Hurry ? HpColor : Inks.Gold);
    }

    /// <summary>Texte du bouton de fin de tour (« PRÊT » pendant la préparation).</summary>
    public void SetEndTurnText(string text) => _endTurnButton.Text = text;

    public void SetHint(string text) => _hint.Text = text;

    /// <summary>
    /// Liste des ennemis : portrait, nom et PV, puis leur intention (carte annoncée en vignette).
    /// </summary>
    public void SetEnemies(IEnumerable<EnemyRow> rows)
    {
        foreach (Node child in _enemyList.GetChildren())
        {
            child.QueueFree();
        }

        foreach (EnemyRow row in rows)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 10);
            if (row.Id is { } id)
            {
                line.MouseFilter = Control.MouseFilterEnum.Stop;
                line.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
                line.TooltipText = "Clique pour le voir";
                line.GuiInput += e =>
                {
                    if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    {
                        Foes.Choose(id);
                    }
                };
            }

            if (row.Portrait is not null)
            {
                line.AddChild(Thumbnail(row.Portrait, new Vector2(52, 52)));
            }

            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            text.AddThemeConstantOverride("separation", 2);
            text.AddChild(new Label { Text = row.Header, ThemeTypeVariation = "NoticeLabel" });

            var intent = new HBoxContainer();
            intent.AddThemeConstantOverride("separation", 6);
            if (row.IntentArt is not null)
            {
                intent.AddChild(Thumbnail(row.IntentArt, new Vector2(22, 22)));
            }

            var intentLabel = new Label { Text = row.Intent, VerticalAlignment = VerticalAlignment.Center }.Tint(row.IntentColor);
            intentLabel.AddThemeFontSizeOverride("font_size", 17);
            intent.AddChild(intentLabel);
            text.AddChild(intent);

            line.AddChild(text);
            _enemyList.AddChild(line);
        }
    }

    /// <summary>Portrait du héros dans son panneau (<c>null</c> = pas de portrait).</summary>
    public void SetHeroPortrait(Texture2D? portrait)
    {
        _heroPortrait.Texture = portrait;
        _heroPortrait.Visible = portrait is not null;
    }

    /// <summary>Petite image carrée recadrée (portrait, vignette de carte).</summary>
    internal static TextureRect Thumbnail(Texture2D texture, Vector2 size) => new()
    {
        Texture = texture,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
        CustomMinimumSize = size,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        ClipContents = true,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>Met la main à jour (les cartes glissent vers leur nouvelle place, voir <see cref="CardHand"/>).</summary>
    public void SetHand(IEnumerable<HandCard> cards, bool interactive) => _hand.SetCards(cards.ToList(), interactive);

    /// <summary>Point de l'écran où la flèche de visée s'accroche (<c>null</c> : elle suit la souris).</summary>
    public void SetAim((Vector2 Point, bool Valid)? aim) => _hand.Aim = aim;

    /// <summary>Habille une carte de la main : illustration, titre, coût, jauge d'XP.</summary>
    private static void DecorateHandCard(Button button, HandCard entry)
    {
        CardDefinition definition = entry.Card.Definition;
        DecorateCard(
            button,
            entry.Art,
            $"{definition.Name.ToUpperInvariant()}{(definition.Level > 1 ? $" · NIV. {definition.Level}" : string.Empty)}",
            $"{entry.Cost} PD{(definition.ManaCost > 0 ? $"  ·  {definition.ManaCost} MANA" : string.Empty)}{entry.Details}{(definition.ItemId switch { null => definition.IsStance ? definition.IsGuard ? "  ·  GARDE" : "  ·  COUP PRÉPARÉ" : string.Empty, "find" => "  ·  RAMASSÉE", _ => "  ·  CEINTURE" })}\n{entry.Text ?? definition.Description}",
            entry.Xp,
            accent: definition.ItemId is not null ? Inks.Gold : definition.IsStance ? Inks.Halo : definition.Kind == CardKind.Status ? Inks.Amethyst : null,
            path: entry.Path);
    }

    /// <param name="canEndTurn">Le tour peut se valider.</param>
    /// <param name="flee">La fuite, si le héros est sur une sortie ; aucune : pas de bouton.</param>
    /// <param name="swap">L'arme du dos ; aucune : pas de bouton.</param>
    public void SetActions(bool canEndTurn, FleeButton? flee = null, SwapButton? swap = null)
    {
        _swapButton.Visible = swap is not null;
        _swapButton.Text = swap?.Text ?? string.Empty;
        _swapButton.TooltipText = swap?.Tip ?? string.Empty;
        _swapButton.Disabled = swap is not { Enabled: true };
        _endTurnButton.Disabled = !canEndTurn;
        // Il garde sa place même absent : les autres boutons ne bougent pas sous la souris.
        _fleeButton.Modulate = new Color(1f, 1f, 1f, flee is null ? 0f : 1f);
        _fleeButton.MouseFilter = flee is null ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        _fleeButton.Disabled = flee is not { Enabled: true };
        _fleeButton.Text = flee is { Chosen: true } ? "RESTER" : $"FUIR  ·  {Isekai.Simulation.Combat.CombatSession.FleeCost} PD";
    }

    /// <summary>Affiche une fenêtre d'avis au centre de l'écran, avec un bouton facultatif.</summary>
    public void ShowNotice(string header, string text, string? buttonText = null, Action? onConfirm = null)
    {
        _noticeSigns.Visible = false;
        _noticeFold.Visible = false;
        _noticeDetail.Visible = false;
        _noticeHeader.Text = header;
        _noticeText.Text = text;
        _noticeButton.Visible = buttonText is not null;
        _noticeButton.Text = buttonText ?? string.Empty;
        _noticeAction = onConfirm;
        _noticeLayer.Visible = true;
        _noticeLayer.Modulate = new Color(1f, 1f, 1f, 0f);
        CreateTween().TweenProperty(_noticeLayer, "modulate:a", 1f, 0.25);
    }

    /// <summary>
    /// Fin de combat : une phrase et des images. Le détail (expérience de chaque carte, usure, quêtes) se déplie si on le
    /// demande, et reste comme on l'a laissé la fois d'après.
    /// </summary>
    public void ShowSummary(string header, string line, IReadOnlyList<FightSign> signs, string details, IReadOnlyList<CardGain> gains, string buttonText, Action onConfirm)
    {
        ShowNotice(header, line, buttonText, onConfirm);
        foreach (Node child in _noticeSigns.GetChildren())
        {
            child.QueueFree();
        }

        foreach (FightSign sign in signs)
        {
            var frame = new PanelContainer { ThemeTypeVariation = "Row", TooltipText = sign.Tip, MouseFilter = Control.MouseFilterEnum.Stop };
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 10);
            if (sign.Icon is not null)
            {
                row.AddChild(Thumbnail(sign.Icon, new Vector2(48, 48)));
            }

            var label = new Label { Text = sign.Text, ThemeTypeVariation = "NoticeLabel", CustomMinimumSize = new Vector2(0, 48), VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
            if (sign.Gold)
            {
                label.Tint(Inks.Gold);
            }

            row.AddChild(label);
            frame.AddChild(row);
            _noticeSigns.AddChild(frame);
        }

        _noticeSigns.Visible = signs.Count > 0;
        _noticeDetailText.Text = details;
        _noticeDetailText.Visible = details.Length > 0;
        _foldedGains = gains;
        _noticeFold.Visible = gains.Count > 0 || details.Length > 0;
        Unfold(_unfolded);
    }

    /// <summary>Montre ou cache le détail ; les jauges des cartes se remplissent quand on les regarde.</summary>
    private void Unfold(bool open)
    {
        _unfolded = open;
        _noticeFold.Text = open ? "−  DÉTAIL" : "+  DÉTAIL";
        _noticeDetail.Visible = open && _noticeFold.Visible;
        if (_noticeDetail.Visible)
        {
            ShowGains(_foldedGains);
        }
    }

    public void HideNotice() => _noticeLayer.Visible = false;

    /// <summary>Avis bref qui s'efface seul (début de tour, statut imposé…).</summary>
    public async void Flash(string header, string text, double seconds = 1.4)
    {
        ShowNotice(header, text);
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
        if (_noticeAction is null && !_noticeButton.Visible)
        {
            HideNotice();
        }
    }

    /// <summary>
    /// Habille un bouton en carte : illustration en bandeau, titre, puis texte. Partagé par la
    /// main de combat et le feu de camp, pour que les cartes aient partout la même allure.
    /// </summary>
    /// <remarks>
    /// Le texte n'est pas celui du bouton (qui ne sait pas placer une image au-dessus) mais des
    /// labels posés dessus, qui laissent passer la souris. L'illustration est un portrait 2:3 :
    /// le bandeau en montre la partie centrale (« couvrir » + découpe), là où est le sujet.
    /// Un bouton désactivé est grisé à la main, puisque ses labels ne suivent pas son état.
    /// </remarks>
    /// <param name="button">Bouton de la carte, déjà dimensionné.</param>
    /// <param name="art">Illustration, ou <c>null</c> pour une carte sans image.</param>
    /// <param name="title">Nom de la carte (et son niveau).</param>
    /// <param name="body">Coût, portée et description.</param>
    /// <param name="xpFill">Progression dans le niveau (0 à 1) pour la jauge d'XP, ou <c>null</c> sans jauge.</param>
    /// <param name="dimmed">Carte grisée (non disponible).</param>
    /// <param name="accent">Couleur de la lueur du parchemin (sans précision : bleu d'éveil).</param>
    /// <param name="path">Version choisie de la carte (0 : carte d'origine).</param>
    internal static void DecorateCard(Button button, Texture2D? art, string title, string body, float? xpFill = null, bool dimmed = false, Color? accent = null, int path = 0)
    {
        // Une version choisie se reconnaît d'un coup d'œil : braise, écume ou mauve, sur la lueur comme sur l'image.
        Color? dye = path switch { 1 => new Color(1f, 0.62f, 0.30f), 2 => new Color(0.36f, 0.92f, 0.80f), 3 => new Color(0.80f, 0.62f, 1f), _ => null };
        accent ??= dye;
        button.Text = string.Empty;
        button.AddChild(new CardSheet(button, title, accent ?? Inks.Awakening));
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "top", "right", "bottom" })
        {
            margin.AddThemeConstantOverride($"margin_{side}", side is "left" or "right" ? 11 : 10);
        }

        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        margin.AddChild(box);

        if (art is not null)
        {
            ShaderMaterial paint = MenuBanner.Paint(new Vector2(CardWidth, CardArtHeight), art.GetSize(), 0.42f, 13f, 1f);
            if (dye is { } ink)
            {
                paint.SetShaderParameter("dye", new Color(ink, 0.6f));
                paint.SetShaderParameter("mirrored", path == 2);
            }

            box.AddChild(new TextureRect
            {
                Texture = art,
                Material = paint,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                CustomMinimumSize = new Vector2(0, CardArtHeight),
                ClipContents = true,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        var titleLabel = new Label
        {
            Text = title,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 17);
        titleLabel.Tint(new Color(0.812f, 0.937f, 1f));
        box.AddChild(titleLabel);

        var bodyLabel = new Label
        {
            Text = body,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        bodyLabel.AddThemeFontSizeOverride("font_size", 15);
        bodyLabel.AddThemeConstantOverride("line_spacing", -3);
        bodyLabel.Tint(Inks.Text);
        box.AddChild(bodyLabel);

        // Jauge d'XP de la carte (§7.12) : fin trait en bas, visible partout.
        if (xpFill is { } fill)
        {
            box.AddChild(MakeXpBar(fill));
        }

        if (button.Disabled || dimmed)
        {
            margin.Modulate = new Color(1f, 1f, 1f, 0.5f);
        }

        button.AddChild(margin);
    }

    private static readonly Color XpBarColor = Inks.Awakening;
    private static readonly Color XpBarBack = Inks.Hollow;

    /// <summary>
    /// Jauge d'XP fine aux couleurs de la charte. Le remplissage est le nœud enfant « Fill »,
    /// ancré à gauche : son ancre droite (0 à 1) se règle ou s'anime directement.
    /// </summary>
    internal static Control MakeXpBar(float fill, float height = 5f)
    {
        var back = new ColorRect { Color = XpBarBack, CustomMinimumSize = new Vector2(0, height), MouseFilter = Control.MouseFilterEnum.Ignore };
        var bar = new ColorRect { Name = "Fill", Color = XpBarColor, MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.AnchorBottom = 1f;
        bar.AnchorRight = Mathf.Clamp(fill, 0f, 1f);
        back.AddChild(bar);
        return back;
    }

    // ───────────────────────────── Construction ─────────────────────────────

    private Control BuildTimer()
    {
        _timer = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _timer.AddThemeConstantOverride("separation", 12);
        _hourglass = new Hourglass();
        _timer.AddChild(_hourglass);
        var words = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        words.AddThemeConstantOverride("separation", -8);
        _timer.AddChild(words);
        _timerName = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _timerName.AddThemeFontSizeOverride("font_size", 18);
        _timerName.AddThemeColorOverride("font_color", DpColor);
        AddOutline(_timerName);
        _timerCount = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _timerCount.AddThemeFontSizeOverride("font_size", 36);
        AddOutline(_timerCount, 10);
        words.AddChild(_timerName);
        words.AddChild(_timerCount);
        _timer.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _timer.OffsetTop = 58;
        _timer.GrowHorizontal = Control.GrowDirection.Both;
        return _timer;
    }

    private Control BuildBanner()
    {
        _banner = new Label
        {
            ThemeTypeVariation = "HeaderLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _banner.AddThemeFontSizeOverride("font_size", 26);
        AddOutline(_banner);
        _banner.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _banner.OffsetTop = 28;
        _banner.GrowHorizontal = Control.GrowDirection.Both;
        return _banner;
    }

    private Control BuildGoal()
    {
        _goal = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _goal.AddThemeFontSizeOverride("font_size", 19);
        // Sur fond sombre : sur l'herbe jaune, la consigne se perdait.
        StyleBoxFlat plate = Flat(new Color(0.03f, 0.06f, 0.13f, 0.86f));
        plate.SetCornerRadiusAll(4);
        plate.ContentMarginLeft = plate.ContentMarginRight = 16;
        plate.ContentMarginTop = plate.ContentMarginBottom = 5;
        _goal.AddThemeStyleboxOverride("normal", plate);
        _goal.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _goal.OffsetTop = 200;
        _goal.GrowHorizontal = Control.GrowDirection.Both;
        return _goal;
    }

    private Control BuildEnemyPanel()
    {
        _enemyPanel = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(300, 0) };
        _enemyPanel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _enemyPanel.OffsetLeft = -324;
        _enemyPanel.OffsetRight = -24;
        _enemyPanel.OffsetTop = 20;
        _enemyPanel.GrowHorizontal = Control.GrowDirection.Begin;

        var box = new VBoxContainer();
        box.AddChild(new SectionTitle("ENNEMIS"));
        _enemyList = new VBoxContainer();
        box.AddChild(_enemyList);
        _enemyPanel.AddChild(box);
        WindowDressing.Dress(_enemyPanel, WindowDressing.Look.Panel);
        return _enemyPanel;
    }

    private Control BuildHandArea()
    {
        var area = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        area.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        area.OffsetTop = HandAreaTop;
        area.OffsetBottom = HandAreaBottom;
        area.GrowHorizontal = Control.GrowDirection.Both;
        // Une ligne de plus dans la consigne monte au lieu de pousser la main hors de l'écran.
        area.GrowVertical = Control.GrowDirection.Begin;
        area.AddThemeConstantOverride("separation", 10);

        _hint = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddOutline(_hint);
        _hand = new CardHand
        {
            CardSize = new Vector2(CardWidth + 12, CardHeight),
            CustomMinimumSize = new Vector2(980, CardHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            Decorate = DecorateHandCard,
        };
        _hand.CardPressed += card => CardPressed?.Invoke(card);
        _hand.CardDragStarted += card => CardDragStarted?.Invoke(card);
        _hand.CardDropped += (card, position) => CardDropped?.Invoke(card, position);
        area.AddChild(_hint);
        area.AddChild(BuildPlanBar());
        area.AddChild(_hand);
        return area;
    }

    /// <summary>Le bouton FUIR.</summary>
    /// <param name="Enabled">Assez de PD.</param>
    /// <param name="Chosen">Déjà dans la file : appuyer y renonce.</param>
    public readonly record struct FleeButton(bool Enabled, bool Chosen);

    /// <summary>Le bouton « changer d'arme ».</summary>
    public sealed record SwapButton(string Text, string Tip, bool Enabled);

    private Button _swapButton = null!;

    private Control BuildActions()
    {
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(220, 0), Alignment = BoxContainer.AlignmentMode.End };
        box.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        box.OffsetLeft = -250;
        box.OffsetTop = -170;
        box.OffsetRight = -30;
        box.OffsetBottom = -50;
        box.GrowHorizontal = Control.GrowDirection.Begin;
        box.GrowVertical = Control.GrowDirection.Begin;
        box.AddThemeConstantOverride("separation", 12);

        _endTurnButton = new Button { Text = "FIN DU TOUR", FocusMode = Control.FocusModeEnum.None }.WithGlyph();
        _fleeButton = new Button { FocusMode = Control.FocusModeEnum.None, TooltipText = "Tu t'échappes au tour suivant, si aucun coup ne te touche. Une parade aide." };
        TintGold(_fleeButton);
        _endTurnButton.Pressed += () =>
        {
            PlaySound(UiSound.Click);
            EndTurnPressed?.Invoke();
        };
        _fleeButton.Pressed += () =>
        {
            PlaySound(UiSound.Click);
            FleePressed?.Invoke();
        };
        _fleeButton.WithGlyph("flee");
        box.AddChild(BuildOrders());
        box.AddChild(BuildCaptain());
        _swapButton = new Button { FocusMode = Control.FocusModeEnum.None, Visible = false };
        _swapButton.AddThemeFontSizeOverride("font_size", 18);
        _swapButton.Pressed += () =>
        {
            PlaySound(UiSound.Click);
            SwapPressed?.Invoke();
        };
        box.AddChild(_swapButton);
        box.AddChild(_endTurnButton);
        box.AddChild(_fleeButton);
        _combatActions = box;
        return box;
    }

    /// <summary>La fuite a l'or du bord par où l'on part : on ne la confond pas avec la fin du tour.</summary>
    private static void TintGold(Button button)
    {
        foreach ((string state, float light) in new[] { ("normal", 0.30f), ("hover", 0.48f), ("pressed", 0.62f), ("disabled", 0.12f) })
        {
            var box = new StyleBoxFlat { BgColor = new Color(0.62f, 0.44f, 0.10f).Darkened(0.55f - (light * 0.6f)) with { A = 0.94f }, BorderColor = Inks.Gold with { A = state == "disabled" ? 0.35f : 1f } };
            box.SetBorderWidthAll(2);
            box.SetCornerRadiusAll(6);
            box.SetContentMarginAll(10);
            button.AddThemeStyleboxOverride(state, box);
        }

        button.AddThemeColorOverride("font_color", Inks.Gold);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
    }

    private Control BuildControlsHint()
    {
        _controls = new Label { ThemeTypeVariation = "MutedLabel", MouseFilter = Control.MouseFilterEnum.Ignore };
        AddOutline(_controls, 4);
        // Avec de grands textes, elle passe à la ligne au lieu de sortir de l'écran.
        _controls.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _controls.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        _controls.OffsetLeft = 28;
        _controls.OffsetRight = -28;
        _controls.OffsetTop = -36;
        _controls.GrowVertical = Control.GrowDirection.Begin;
        return _controls;
    }

    private Control BuildNotice()
    {
        var layer = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        layer.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(480, 0) };
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        _noticeHeader = new Label { ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _noticeText = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _noticeButton = new Button { FocusMode = Control.FocusModeEnum.None };
        _noticeButton.Pressed += () =>
        {
            PlaySound(UiSound.Confirm);
            Action? action = _noticeAction;
            _noticeAction = null;
            HideNotice();
            action?.Invoke();
        };

        box.AddChild(_noticeHeader);
        box.AddChild(new HSeparator());
        box.AddChild(_noticeText);
        _noticeGains = new VBoxContainer { Visible = false };
        _noticeGains.AddThemeConstantOverride("separation", 10);
        _noticeSigns = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center, Visible = false, CustomMinimumSize = new Vector2(620, 0) };
        _noticeSigns.AddThemeConstantOverride("h_separation", 10);
        _noticeSigns.AddThemeConstantOverride("v_separation", 10);
        box.AddChild(_noticeSigns);
        _noticeFold = new Button { FocusMode = Control.FocusModeEnum.None, Flat = true, Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _noticeFold.Pressed += () =>
        {
            PlaySound(UiSound.Hover);
            Unfold(!_unfolded);
        };
        box.AddChild(_noticeFold);
        _noticeDetail = new ScrollContainer { Visible = false, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0, 320) };
        var details = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        details.AddThemeConstantOverride("separation", 14);
        _noticeDetailText = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        details.AddChild(_noticeGains);
        details.AddChild(_noticeDetailText);
        _noticeDetail.AddChild(details);
        box.AddChild(_noticeDetail);
        box.AddChild(_noticeButton);
        window.AddChild(box);
        WindowDressing.Dress(window, WindowDressing.Look.Note);
        layer.AddChild(window);
        _noticeLayer = layer;
        return layer;
    }

    /// <summary>
    /// Gains d'XP des cartes : une jauge par carte, qui se remplit l'une après l'autre ; à chaque
    /// niveau franchi, elle déborde, éclate en doré et repart de zéro (§7.12).
    /// </summary>
    private void ShowGains(IReadOnlyList<CardGain> gains)
    {
        foreach (Node child in _noticeGains.GetChildren())
        {
            child.QueueFree();
        }

        _noticeGains.Visible = gains.Count > 0;
        double delay = 0.45;
        foreach (CardGain gain in gains)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 12);
            if (gain.Art is not null)
            {
                row.AddChild(Thumbnail(gain.Art, new Vector2(44, 44)));
            }

            var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            column.AddThemeConstantOverride("separation", 4);
            var label = new Label { ThemeTypeVariation = "NoticeLabel" };
            column.AddChild(label);
            Control bar = MakeXpBar(gain.Segments[0].From, 8f);
            bar.CustomMinimumSize = new Vector2(320, 8);
            column.AddChild(bar);
            row.AddChild(column);
            _noticeGains.AddChild(row);

            var fill = bar.GetNode<ColorRect>("Fill");
            void ShowLevel(int level, string extra) => label.Text = $"{gain.Name.ToUpperInvariant()}  ·  NIV. {level}   +{gain.Gained} XP{extra}";
            ShowLevel(gain.Segments[0].Level, string.Empty);

            Tween tween = row.CreateTween();
            tween.TweenInterval(delay);
            foreach (XpSegment segment in gain.Segments)
            {
                tween.TweenCallback(Callable.From(() => fill.AnchorRight = segment.From));
                tween.TweenProperty(fill, "anchor_right", segment.To, 0.15 + 0.6 * (segment.To - segment.From)).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
                if (segment.LevelUp)
                {
                    int next = segment.Level + 1;
                    tween.TweenCallback(Callable.From(() =>
                    {
                        ShowLevel(next, "   ·   NIVEAU SUPÉRIEUR !");
                        label.Tint(Inks.Gold);
                        fill.Color = GoldFlash;
                        PlaySound(UiSound.Notice);
                    }));
                    tween.TweenInterval(0.35);
                    tween.TweenCallback(Callable.From(() => fill.Color = XpBarColor));
                }
            }

            delay += 0.25;
        }
    }

    private static readonly Color GoldFlash = new(1f, 0.784f, 0.341f);

    /// <summary>Contour sombre : le texte reste lisible sur le ciel ou l'herbe claire.</summary>
    private static void AddOutline(Label label, int size = 8)
    {
        label.AddThemeConstantOverride("outline_size", size);
        label.AddThemeColorOverride("font_outline_color", Inks.Outline);
    }

    private static void PlaySound(UiSound sound) => Game.Instance.Audio.PlayUi(sound);

    private static StyleBoxFlat Flat(Color color) => new()
    {
        BgColor = color,
        CornerRadiusTopLeft = 2,
        CornerRadiusTopRight = 2,
        CornerRadiusBottomLeft = 2,
        CornerRadiusBottomRight = 2,
    };
}
