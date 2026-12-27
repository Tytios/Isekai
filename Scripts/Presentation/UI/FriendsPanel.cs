using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Platform;
using Isekai.Simulation.Network;

namespace Isekai.Presentation.UI;

/// <summary>
/// Les amis connectés : les inviter dans sa partie (menu pause), ou rejoindre la leur (accueil). Marche avec n'importe
/// quelle plateforme (<see cref="ISocialService"/>), et par adresse IP quand il n'y en a pas.
/// </summary>
public partial class FriendsPanel : VBoxContainer
{
    /// <summary>La liste se relit à ce rythme (s) : on voit arriver un ami, et son image.</summary>
    private const double RefreshEvery = 2;
    private const float PortraitSize = 48f;

    private readonly bool _inviting;
    private readonly HashSet<string> _invited = new();
    private VBoxContainer _rows = null!;
    private Label _status = null!;
    private Label _who = null!;
    private HBoxContainer? _policies;
    private Control _address = null!;
    private Button _back = null!;
    private double _sinceRefresh;
    private string _shown = string.Empty;

    /// <param name="inviting">Vrai : inviter chez soi ; faux : aller chez eux.</param>
    public FriendsPanel(bool inviting) => _inviting = inviting;

    public FriendsPanel()
    {
    }

    public event Action? Closed;

    /// <summary>On veut aller chez quelqu'un.</summary>
    public event Action<Visit>? VisitChosen;

    private static NetworkService Net => Game.Instance.Net;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        AddThemeConstantOverride("separation", 12);
        AddChild(new MenuBanner("banner_pause", _inviting ? "INVITER UN AMI" : "REJOINDRE UN AMI", 120f, 0.6f));
        AddChild(new Label
        {
            Text = _inviting
                ? "Ton ami vient dans ton monde avec son propre personnage. Vous gardez chacun ce que vous gagnez. Tant que vous êtes deux, le jeu ne se met plus en pause."
                : "Tu entres dans le monde de ton ami avec ton personnage : niveau, rang, équipement et sac. Ce que tu y gagnes te reste, et ton propre monde t'attend. Ton ami doit d'abord ouvrir sa porte : dans sa partie, Échap, puis « Inviter un ami ».",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ThemeTypeVariation = "MutedLabel",
        });

        if (_inviting && Net.Social is not null)
        {
            BuildPolicies();
        }

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(620, 268), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, Visible = Net.Social is not null };
        AddChild(scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_rows);

        _address = BuildAddress();
        AddChild(_address);
        _status = new Label { HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "NoticeLabel", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        AddChild(_status);
        _back = MakeButton("RETOUR", 220, Close);
        _back.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        AddChild(_back);
        Refresh(force: true);
    }

    public override void _Process(double delta)
    {
        _sinceRefresh += delta;
        if (IsVisibleInTree() && _sinceRefresh >= RefreshEvery)
        {
            Refresh();
        }
    }

    /// <summary>On ouvre la page.</summary>
    public void Open()
    {
        Visible = true;
        _status.Text = string.Empty;
        Refresh(force: true);
        _back.GrabFocus();
    }

    public void Close()
    {
        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        Closed?.Invoke();
    }

    // ───────────────────────────── La liste ─────────────────────────────

    /// <summary>Relit la liste ; ne la refait que si elle a changé, pour ne pas arracher le bouton sous la souris.</summary>
    private void Refresh(bool force = false)
    {
        _sinceRefresh = 0;
        ISocialService? social = Net.Social;
        ShowPolicy();
        List<FriendInfo> friends = (social?.Friends() ?? Array.Empty<FriendInfo>())
            .OrderByDescending(f => f.World is not null).ThenByDescending(f => f.Playing).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        IReadOnlyList<(long Peer, string Name)> guests = _inviting ? Net.Guests : Array.Empty<(long, string)>();
        string shown = string.Join('|', friends.Select(f => $"{f}{social?.Portrait(f.Id) is not null}{_invited.Contains(f.Id)}")) + string.Join('|', guests);
        if (!force && shown == _shown)
        {
            return;
        }

        _shown = shown;
        foreach (Node row in _rows.GetChildren())
        {
            _rows.RemoveChild(row);
            row.QueueFree();
        }

        foreach ((long peer, string name) in guests)
        {
            _rows.AddChild(BuildRow(null, name, "Chez toi en ce moment", MakeButton("RACCOMPAGNER", 180, () =>
            {
                Net.TurnAway(peer);
                _status.Text = $"{name} rentre chez soi, avec tout ce qu'il y a dans son sac.";
            })));
        }

        foreach (FriendInfo friend in friends.Where(f => guests.All(g => g.Name != f.Name)))
        {
            _rows.AddChild(BuildRow(social!.Portrait(friend.Id), friend.Name, StateOf(friend), _inviting ? InviteButton(friend) : JoinButton(friend)));
        }

        if (friends.Count == 0 && guests.Count == 0)
        {
            _rows.AddChild(new Label { Text = "Aucun ami connecté pour l'instant.", ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center });
        }
    }

    private string StateOf(FriendInfo friend)
        => friend.World is { } world ? $"Dans son monde : « {world} »"
            : !friend.Playing ? "En ligne"
            : _inviting ? "Dans le jeu" : "Dans le jeu, porte fermée";

    private Button InviteButton(FriendInfo friend)
    {
        bool done = _invited.Contains(friend.Id);
        Button button = null!;
        button = MakeButton(done ? "INVITÉ  ✓" : "INVITER", 180, () =>
        {
            bool sent = Net.Invite(friend.Id, Game.Instance.Saves.GameName);
            Game.Instance.Audio.PlayUi(sent ? UiSound.Confirm : UiSound.Error);
            _status.Text = sent ? $"Invitation envoyée à {friend.Name}." : "L'invitation n'est pas partie. Réessaie dans un instant.";
            if (sent)
            {
                _invited.Add(friend.Id);
                button.Text = "INVITÉ  ✓";
                ShowPolicy();
            }
        });
        button.TooltipText = done ? "Envoyer l'invitation de nouveau." : string.Empty;
        return button;
    }

    /// <summary>Sa porte est ouverte : un bouton. Sinon on dit quoi faire, plutôt que de montrer un bouton grisé.</summary>
    private Control JoinButton(FriendInfo friend)
        => friend.World is not null
            ? MakeButton("REJOINDRE", 180, () => VisitChosen?.Invoke(Net.VisitTo(friend.Id)))
            : new Label
            {
                Text = friend.Playing ? "Demande-lui de t'inviter" : "N'a pas lancé le jeu",
                CustomMinimumSize = new Vector2(180, 46),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ThemeTypeVariation = "MutedLabel",
            };

    private static PanelContainer BuildRow(Texture2D? portrait, string name, string state, Control action)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Row" };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        panel.AddChild(row);
        var size = new Vector2(PortraitSize, PortraitSize);
        if (portrait is not null)
        {
            row.AddChild(new TextureRect { Texture = portrait, CustomMinimumSize = size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, SizeFlagsVertical = SizeFlags.ShrinkCenter });
        }
        else
        {
            // Pas d'image : son initiale.
            row.AddChild(new Label { Text = name[..System.Math.Min(1, name.Length)].ToUpperInvariant(), CustomMinimumSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ThemeTypeVariation = "NoticeLabel" });
        }

        var texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        texts.AddChild(new Label { Text = name, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis });
        texts.AddChild(new Label { Text = state, ThemeTypeVariation = "MutedLabel", ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis });
        row.AddChild(texts);
        action.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(action);
        return panel;
    }

    // ───────────────────────────── Qui peut entrer ─────────────────────────────

    private void BuildPolicies()
    {
        _policies = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _policies.AddThemeConstantOverride("separation", 8);
        AddChild(_policies);
        var group = new ButtonGroup();
        foreach ((DoorPolicy policy, string text) in new[] { (DoorPolicy.Closed, "PERSONNE"), (DoorPolicy.InviteOnly, "SUR INVITATION"), (DoorPolicy.Friends, "TOUS MES AMIS") })
        {
            Button button = MakeButton(text, 196, () =>
            {
                bool done = Net.SetDoor(policy, Game.Instance.Saves.GameName);
                Game.Instance.Audio.PlayUi(done ? UiSound.Click : UiSound.Error);
                _status.Text = done ? string.Empty : $"{Net.Social!.NetworkName} ne répond pas. Réessaie dans un instant.";
                ShowPolicy();
            });
            button.ToggleMode = true;
            button.ButtonGroup = group;
            _policies.AddChild(button);
        }

        _who = new Label { HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "MutedLabel" };
        AddChild(_who);
    }

    private void ShowPolicy()
    {
        if (_policies is null || Net.Social is not { } social)
        {
            return;
        }

        ((Button)_policies.GetChild((int)social.Door)).SetPressedNoSignal(true);
        _who.Text = social.Door switch
        {
            DoorPolicy.InviteOnly => "Seuls ceux que tu invites peuvent entrer.",
            DoorPolicy.Friends => "Tes amis voient ton monde et peuvent y entrer sans demander.",
            _ => "Ta porte est fermée. Inviter quelqu'un l'ouvre pour lui.",
        };
    }

    // ───────────────────────────── Par adresse ─────────────────────────────

    /// <summary>Sans plateforme, ou pour jouer sur le même réseau.</summary>
    private Control BuildAddress()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        if (Net.Social is null)
        {
            box.AddChild(new Label { Text = "Steam n'est pas lancé : tes amis n'apparaissent pas. Vous pouvez quand même jouer par adresse IP.", ThemeTypeVariation = "NoticeLabel", AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center });
        }

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 10);
        box.AddChild(row);
        if (_inviting)
        {
            // Une seule porte à la fois : avec une plateforme, c'est la sienne.
            box.Visible = Net.Social is null;
            row.AddChild(MakeButton("OUVRIR PAR ADRESSE IP", 300, () =>
            {
                bool open = Net.Role == NetRole.Host || Net.Host(NetMessage.DefaultPort);
                _status.Text = open
                    ? $"Porte ouverte. Donne ton adresse IP à ton ami ; par Internet, ta box doit laisser passer le port UDP {NetMessage.DefaultPort}."
                    : "Impossible d'ouvrir la porte : le port est peut-être déjà pris.";
                Refresh(force: true);
            }));
            return box;
        }

        var address = new LineEdit { PlaceholderText = "ou l'adresse IP de ton ami", CustomMinimumSize = new Vector2(320, 0) };
        void Go()
        {
            if (address.Text.Trim().Length > 0)
            {
                VisitChosen?.Invoke(Net.VisitTo(address.Text, NetMessage.DefaultPort));
            }
        }

        address.TextSubmitted += _ => Go();
        row.AddChild(address);
        row.AddChild(MakeButton("REJOINDRE", 180, Go));
        return box;
    }

    private static Button MakeButton(string text, float width, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(width, 46) };
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += pressed;
        return button;
    }
}
