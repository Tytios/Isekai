using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Ce que montre la carte d'aventurier.</summary>
public sealed record GuildCardFacts(string Name, Texture2D? Portrait, int Level, Career Career, Guild Guild, int Kills, int QuestsDone, int GroupHunts, string? Hunt);

/// <summary>
/// Carte d'aventurier (touche G) : le rang, la classe que la guilde a fini par reconnaître, et le graphique des
/// six façons de se battre. On ne choisit rien ici : c'est ce qu'on joue en combat qui dessine la carte.
/// </summary>
public partial class GuildCardMenu : MenuWindow
{
    private HBoxContainer _columns = null!;
    private Label _advice = null!;

    public override void _Ready()
    {
        SetUp("banner_village", "CARTE D'AVENTURIER", InputActions.Career, new Vector2(1180, 800));
        _columns = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _columns.AddThemeConstantOverride("separation", 40);
        Box.AddChild(_columns);
        _advice = ItemText.Muted(string.Empty, 1040f);
        _advice.HorizontalAlignment = HorizontalAlignment.Center;
        Box.AddChild(_advice);
    }

    /// <summary>Teinte d'une classe, la même sur la carte, le graphique et le panneau des groupes.</summary>
    public static Color RoleColor(AdventurerRole role) => role switch
    {
        AdventurerRole.Warrior => Inks.Ember,
        AdventurerRole.Guardian => new Color(0.72f, 0.80f, 0.92f),
        AdventurerRole.Healer => Inks.Good,
        AdventurerRole.Mage => Inks.Awakening,
        AdventurerRole.Archer => Inks.Gold,
        _ => Inks.Amethyst,
    };

    public void Open(GuildCardFacts facts)
    {
        ItemText.Clear(_columns);
        _columns.AddChild(Card(facts));
        _columns.AddChild(new CareerChart(facts.Career) { CustomMinimumSize = new Vector2(600, 520) });
        _advice.Text = Advice(facts.Career);
        Show();
    }

    private static Control Card(GuildCardFacts facts)
    {
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(420, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        column.AddThemeConstantOverride("separation", 10);
        var panel = new PanelContainer { ThemeTypeVariation = "Row" };
        column.AddChild(panel);
        var inside = new VBoxContainer();
        inside.AddThemeConstantOverride("separation", 8);
        panel.AddChild(inside);
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 18);
        inside.AddChild(top);
        top.AddChild(new TextureRect { Texture = facts.Portrait, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, CustomMinimumSize = new Vector2(150, 180), ClipContents = true });
        var identity = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        top.AddChild(identity);
        identity.AddChild(new Label { Text = facts.Name.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel" });
        AdventurerRole? role = facts.Career.Dominant;
        var title = new Label { Text = facts.Career.Title.ToUpperInvariant() }.Tint(role is { } known ? RoleColor(known) : Inks.Faded);
        title.AddThemeFontSizeOverride("font_size", 34);
        identity.AddChild(title);
        var rank = new Label { Text = $"RANG {facts.Guild.Rank}" }.Tint(BoardPaper.RankColor(facts.Guild.Rank).Lightened(0.35f));
        rank.AddThemeFontSizeOverride("font_size", 28);
        identity.AddChild(rank);
        identity.AddChild(ItemText.Muted($"Niveau {facts.Level}"));
        inside.AddChild(new HSeparator());

        int points = facts.Guild.RankPoints;
        if (facts.Guild.OpenExam is { } exam)
        {
            inside.AddChild(ItemText.Muted($"Épreuve du rang {exam} ouverte : au comptoir").Tint(Inks.Gold));
        }
        else if (facts.Guild.NextRankPoints is { } next)
        {
            inside.AddChild(ItemText.Muted($"Rang suivant : {points} / {next} points"));
            inside.AddChild(ItemText.Muted($"Quêtes de rang {facts.Guild.Rank} : {Math.Min(facts.Guild.RankQuests, Guild.QuestsPerRank)} / {Guild.QuestsPerRank}"));
            inside.AddChild(new ProgressBar { MaxValue = 1, Step = 0.01, Value = facts.Guild.RankProgress, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 14) });
        }
        else
        {
            inside.AddChild(ItemText.Muted($"Rang le plus haut : {points} points"));
        }

        inside.AddChild(ItemText.Muted($"Quêtes rendues : {facts.QuestsDone}\nChasses en groupe : {facts.GroupHunts}\nMonstres abattus : {facts.Kills}"));
        if (facts.Hunt is { } hunt)
        {
            inside.AddChild(ItemText.Muted(hunt, 380f).Tint(Inks.Gold));
        }

        return column;
    }

    private static string Advice(Career career)
    {
        if (!career.IsKnown)
        {
            return "« Battez-vous à votre façon, je regarde. » — Elwen";
        }

        List<string> open = Career.Roles.Where(career.LeansTo).Select(r => Career.Name(r).ToLowerInvariant()).ToList();
        return open.Count > 0
            ? $"Les groupes te prendraient comme : {string.Join(", ", open)}."
            : "Un peu de tout, beaucoup de rien : aucun groupe ne sait où te placer. Joue plus souvent le même genre de cartes.";
    }
}

/// <summary>Graphique en étoile des six classes ; la forme se déploie à l'ouverture.</summary>
public partial class CareerChart : Control
{
    private readonly Career _career = new();
    private float _open;

    public CareerChart(Career career)
    {
        _career = career;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public CareerChart()
    {
    }

    public override void _Process(double delta)
    {
        if (_open < 1f && IsVisibleInTree())
        {
            _open = Mathf.MoveToward(_open, 1f, (float)delta * 1.6f);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        IReadOnlyList<AdventurerRole> roles = Career.Roles;
        Vector2 center = Size * 0.5f;
        float reach = Mathf.Min(Size.X * 0.36f, Size.Y * 0.38f);
        // Une part de 60 % touche le bord : au-delà, plus personne ne doute.
        const float full = 0.6f;
        Vector2 Way(int i) => Vector2.Up.Rotated(Mathf.Tau * i / roles.Count);
        Vector2[] Web(float radius) => Enumerable.Range(0, roles.Count + 1).Select(i => center + (Way(i % roles.Count) * radius)).ToArray();

        DrawColoredPolygon(Web(reach).Take(roles.Count).ToArray(), Inks.Hollow with { A = 0.55f });
        for (int ring = 1; ring <= 4; ring++)
        {
            DrawPolyline(Web(reach * ring / 4f), Inks.Awakening with { A = ring == 4 ? 0.7f : 0.22f }, ring == 4 ? 2f : 1f, true);
        }

        // Seuil pour se présenter à un groupe.
        DrawPolyline(Web(reach * Career.LeaningShare / full), Inks.Gold with { A = 0.55f }, 1.5f, true);
        float grow = 1f - Mathf.Pow(1f - _open, 3f);
        var shape = new Vector2[roles.Count];
        for (int i = 0; i < roles.Count; i++)
        {
            DrawLine(center, center + (Way(i) * reach), Inks.Awakening with { A = 0.22f }, 1f, true);
            shape[i] = center + (Way(i) * reach * Mathf.Max(0.035f, Mathf.Min(1f, _career.Share(roles[i]) / full)) * grow);
        }

        Color tint = _career.Dominant is { } role ? GuildCardMenu.RoleColor(role) : Inks.Halo;
        // Triangle par triangle : une étoile très creuse n'est pas un polygone simple à remplir d'un coup.
        for (int i = 0; i < shape.Length; i++)
        {
            DrawPrimitive(new[] { center, shape[i], shape[(i + 1) % shape.Length] }, new[] { tint with { A = 0.12f }, tint with { A = 0.5f }, tint with { A = 0.5f } }, Array.Empty<Vector2>());
        }

        DrawPolyline(shape.Append(shape[0]).ToArray(), tint, 3f, true);
        Font font = GetThemeDefaultFont();
        for (int i = 0; i < roles.Count; i++)
        {
            Color color = GuildCardMenu.RoleColor(roles[i]);
            DrawCircle(shape[i], 6f, color);
            Vector2 at = center + (Way(i) * (reach + 40f));
            foreach ((string text, int size, float drop, Color ink) in new[]
            {
                (GameTranslation.Say(Career.Name(roles[i]).ToUpperInvariant()), 22, 0f, _career.Dominant == roles[i] ? color : color.Lerp(Inks.Text, 0.5f)),
                ($"{_career.Share(roles[i]) * 100f:0} %", 19, 23f, _career.LeansTo(roles[i]) ? Inks.Gold : Inks.Faded),
            })
            {
                float width = font.GetStringSize(text, fontSize: size).X;
                float shift = Way(i).X > 0.1f ? -10f : Way(i).X < -0.1f ? 10f - width : -width * 0.5f;
                DrawString(font, at + new Vector2(shift, drop), text, fontSize: size, modulate: ink);
            }
        }
    }
}
