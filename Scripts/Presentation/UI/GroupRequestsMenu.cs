using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Une annonce de groupe, prête à lire.</summary>
/// <param name="Id">Identifiant de la demande.</param>
/// <param name="Paper">Le papier.</param>
/// <param name="Role">Classe cherchée.</param>
/// <param name="Tint">Sa couleur.</param>
/// <param name="Refusal">Pourquoi le groupe ne prendrait pas le héros ; <c>null</c> : il peut se présenter.</param>
/// <param name="Joined">C'est la chasse en cours.</param>
public sealed record GroupRequestEntry(string Id, PaperText Paper, string Role, Color Tint, string? Refusal, bool Joined);

/// <summary>Le panneau des groupes, dans le hall : « cherchons un archer ». Il change chaque matin.</summary>
public partial class GroupRequestsMenu : MenuWindow
{
    private static readonly Vector2 PaperSize = new(286f, 411f);

    private HBoxContainer _papers = null!;
    private Label _facts = null!;
    private Label _message = null!;
    private Func<IReadOnlyList<GroupRequestEntry>> _read = () => Array.Empty<GroupRequestEntry>();
    private Func<string, string> _answer = _ => string.Empty;
    private Func<string> _abandon = () => string.Empty;
    private PaperPress? _press;

    public override void _Ready()
    {
        SetUp("banner_village", "GROUPES", string.Empty, new Vector2(1360, 830), 0.6f);
        _facts = Line(string.Empty, "MutedLabel", HorizontalAlignment.Center);
        Box.AddChild(_facts);
        _papers = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _papers.AddThemeConstantOverride("separation", 34);
        Box.AddChild(_papers);
        _message = ItemText.Muted(string.Empty, 1200f).Tint(Inks.Gold);
        _message.HorizontalAlignment = HorizontalAlignment.Center;
        Box.AddChild(_message);
    }

    /// <param name="press">Presse du tableau (mêmes écritures).</param>
    /// <param name="title">Classe du héros, telle que sur sa carte.</param>
    /// <param name="read">Annonces du jour.</param>
    /// <param name="answer">Se présente à un groupe ; renvoie sa réponse.</param>
    /// <param name="abandon">Quitte le groupe de la chasse en cours.</param>
    public void Open(PaperPress? press, string title, Func<IReadOnlyList<GroupRequestEntry>> read, Func<string, string> answer, Func<string> abandon)
    {
        (_press, _read, _answer, _abandon) = (press, read, answer, abandon);
        _facts.Text = $"Ta carte dit : {title}. Un groupe te prend si ta façon de te battre est celle qu'il cherche. Les annonces changent chaque matin.";
        _message.Text = string.Empty;
        Build();
        Show(Sfx.PaperTouch);
    }

    private void Build()
    {
        ItemText.Clear(_papers);
        IReadOnlyList<GroupRequestEntry> entries = _read();
        if (entries.Count == 0)
        {
            _papers.AddChild(ItemText.Muted("Rien aujourd'hui. Les groupes se remettent de la veille.", 600f));
        }

        foreach (GroupRequestEntry entry in entries)
        {
            var column = new VBoxContainer { CustomMinimumSize = new Vector2(PaperSize.X, 0) };
            column.AddThemeConstantOverride("separation", 8);
            column.AddChild(new PaperSheet(entry.Paper, _press, PaperSize));
            Label role = new Label { Text = entry.Role.ToUpperInvariant(), HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "NoticeLabel" }.Tint(entry.Tint);
            column.AddChild(role);
            Label why = ItemText.Muted(entry.Joined ? "Ton groupe t'attend." : entry.Refusal ?? "Ils te prendraient.", PaperSize.X).Tint(entry.Joined || entry.Refusal is null ? Inks.Good : Inks.Faded);
            why.HorizontalAlignment = HorizontalAlignment.Center;
            why.CustomMinimumSize = new Vector2(PaperSize.X, 52);
            column.AddChild(why);
            Button act = ItemText.Action(entry.Joined ? "QUITTER LE GROUPE" : "SE PRÉSENTER", () =>
            {
                _message.Text = entry.Joined ? _abandon() : _answer(entry.Id);
                Game.Instance.Audio.Play(Sfx.PaperRip);
                Build();
            }, entry.Joined || entry.Refusal is null);
            act.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            column.AddChild(act);
            _papers.AddChild(column);
        }
    }
}
