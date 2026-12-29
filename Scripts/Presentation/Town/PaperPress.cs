using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>Ce qui est écrit sur un papier du tableau.</summary>
/// <param name="Id">Identifiant de la quête.</param>
/// <param name="Title">Titre, écrit gros.</param>
/// <param name="Text">Le message de celui qui demande de l'aide.</param>
/// <param name="Goal">Ce qu'il faut faire (« 3 × Slime vert »).</param>
/// <param name="Reward">Ce qu'on y gagne.</param>
/// <param name="Author">Signature.</param>
/// <param name="Hand">Écriture (0 greffière, 1 main lente, 2 main pressée).</param>
/// <param name="Rank">Rang de la quête.</param>
/// <param name="Doable">À la portée du héros (un rang d'écart au plus).</param>
public sealed record PaperText(string Id, string Title, string Text, string Goal, string Reward, string Author, int Hand, AdventurerRank Rank, bool Doable)
{
    /// <summary>Mot ajouté en travers par ceux qui ont échoué.</summary>
    public string Note { get; init; } = string.Empty;

    /// <summary>Ancienne prime, barrée (vide : la prime n'a pas bougé).</summary>
    public string OldReward { get; init; } = string.Empty;

    /// <summary>Quête urgente : tampon rouge en travers, papier rougi.</summary>
    public bool Urgent { get; init; }

    /// <summary>Boue et poussière (0 à 1).</summary>
    public float Dirt { get; init; }

    /// <summary>Sang (0 à 1).</summary>
    public float Blood { get; init; }

    /// <summary>Petite annonce : rien à arracher.</summary>
    public bool IsAd { get; init; }

    /// <summary>Graine de l'usure : un même papier s'use toujours pareil.</summary>
    public int Seed { get; init; }

    /// <summary>Taille de la feuille.</summary>
    public Vector2 Size => IsAd ? new Vector2(0.24f, 0.18f) : new Vector2(0.32f, 0.46f);
}

/// <summary>
/// Écrit les papiers : chaque texte est dessiné une seule fois dans une image, que le shader mêle ensuite
/// au papier (plis, taches, déchirures passent ainsi par-dessus l'encre). Une feuille par image affichée,
/// pour ne pas ralentir l'entrée dans la salle.
/// </summary>
/// <remarks>Sans écran (tests), il n'y a pas d'image : les papiers restent blancs.</remarks>
public partial class PaperPress : SubViewport
{
    /// <summary>Pixels par unité du monde.</summary>
    private const float Density = 2000f;
    private const float Margin = 46f;

    private static readonly Color Ink = new(0.075f, 0.065f, 0.085f);
    private static readonly Color RedInk = new(0.40f, 0.075f, 0.05f);
    private static readonly Color StampInk = new(0.72f, 0.06f, 0.05f, 0.88f);

    private readonly Dictionary<PaperText, Texture2D> _printed = new();
    private string _language = string.Empty;
    private readonly Turnstile _turn = new();
    private IReadOnlyList<Font> _hands = System.Array.Empty<Font>();
    private Control _page = null!;

    public PaperPress(IReadOnlyList<Font> handwriting)
    {
        _hands = handwriting;
        Name = "PaperPress";
        TransparentBg = true;
        Disable3D = true;
        RenderTargetUpdateMode = UpdateMode.Disabled;
        Size = new Vector2I(640, 920);
        _page = new Control();
        AddChild(_page);
    }

    public PaperPress()
    {
    }

    /// <summary>Écriture d'une main (0 greffière, 1 main lente, 2 main pressée).</summary>
    public Font HandOf(int hand) => _hands[Mathf.PosMod(hand, _hands.Count)];

    /// <summary>Image de ce texte (<c>null</c> sans écran).</summary>
    public async Task<Texture2D?> Print(PaperText text)
    {
        if (DisplayServer.GetName() == "headless")
        {
            return null;
        }

        Task<Image?> drawn;
        await _turn.Enter();
        try
        {
            // Le lieu a pu être quitté pendant l'attente.
            if (!IsInstanceValid(this) || !IsInsideTree())
            {
                return null;
            }

            // Écrits dans l'autre langue, ces papiers ne servent plus.
            if (_language != TranslationServer.GetLocale())
            {
                _language = TranslationServer.GetLocale();
                _printed.Clear();
            }

            if (_printed.TryGetValue(text, out Texture2D? ready))
            {
                return ready;
            }

            foreach (Node child in _page.GetChildren())
            {
                _page.RemoveChild(child);
                child.QueueFree();
            }

            Size = (Vector2I)(text.Size * Density).Round();
            if (text.IsAd)
            {
                WriteAd(text);
            }
            else
            {
                WriteQuest(text);
            }

            RenderTargetUpdateMode = UpdateMode.Once;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!IsInstanceValid(this) || !IsInsideTree())
            {
                return null;
            }

            // La suivante peut se dessiner pendant que celle-ci sèche.
            drawn = Develop();
        }
        finally
        {
            _turn.Leave();
        }

        if (await drawn is not { } image || image.IsEmpty())
        {
            return null;
        }

        // Les bords transparents prennent la couleur de l'encre : pas de liseré clair autour des lettres.
        // Pixel par pixel : fait à côté, sinon chaque feuille arrêtait l'image un vingtième de seconde à l'entrée du hall.
        await Task.Run(() =>
        {
            image.FixAlphaEdges();
            image.GenerateMipmaps();
        });
        if (!IsInstanceValid(this) || !IsInsideTree())
        {
            return null;
        }

        Texture2D texture = ImageTexture.CreateFromImage(image);
        if (_printed.Count > 80)
        {
            _printed.Clear();
        }

        return _printed[text] = texture;
    }

    /// <summary>
    /// Relit la feuille dessinée. Demandée à la carte graphique sans l'attendre (elle répond une ou deux images plus tard) :
    /// la réclamer tout de suite l'obligerait à finir tout son travail en cours, pour chaque feuille.
    /// </summary>
    private async Task<Image?> Develop()
    {
        ViewportTexture sheet = GetTexture();
        if (RenderingServer.GetRenderingDevice() is not { } card || RenderingServer.TextureGetRdTexture(sheet.GetRid()) is not { IsValid: true } drawn
            || card.TextureGetFormat(drawn).Format != RenderingDevice.DataFormat.R8G8B8A8Unorm)
        {
            return sheet.GetImage();
        }

        Vector2I size = Size;
        var answer = new TaskCompletionSource<byte[]>();
        if (card.TextureGetDataAsync(drawn, 0, Callable.From((byte[] pixels) => answer.TrySetResult(pixels))) != Error.Ok)
        {
            return sheet.GetImage();
        }

        byte[] read = await answer.Task;
        return read.Length == size.X * size.Y * 4 ? Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgba8, read) : null;
    }

    private void WriteQuest(PaperText text)
    {
        Font font = HandOf(text.Hand);
        // Les écritures n'ont pas la même chasse : on les ramène à une taille comparable.
        float size = text.Hand switch { 0 => 1.02f, 1 => 0.95f, _ => 0.94f };
        float width = Size.X - (Margin * 2f);
        // La punaise et le bout qui restera au mur occupent le haut : on écrit dessous.
        float top = 108f;
        top += Write(font, text.Title, (int)(62 * size), Margin, top, width, HorizontalAlignment.Center, Ink) + 14f;
        bool noted = text.Note.Length > 0;
        float foot = Size.Y - (noted ? 392f : 262f);
        int body = Fit(font, text.Text, (int)(60 * size), 24, width, foot - top - 16f);
        Write(font, text.Text, body, Margin, top, width, HorizontalAlignment.Left, Ink);
        // Le but d'abord : c'est la ligne qu'on cherche, en gros et soulignée à la main. Le reste, c'est pour le plaisir.
        int goal = Fit(font, text.Goal, (int)(70 * size), 40, width, font.GetHeight((int)(70 * size)) * 1.2f);
        Write(font, text.Goal, goal, Margin, foot, 0f, HorizontalAlignment.Left, Ink);
        float reach = Mathf.Min(width, font.GetStringSize(GameTranslation.Say(text.Goal), fontSize: goal).X), under = foot + (font.GetHeight(goal) * 0.98f);
        _page.AddChild(new Line2D { Points = new[] { new Vector2(Margin, under), new Vector2(Margin + (reach * 0.55f), under - 3f), new Vector2(Margin + reach + 6f, under + 2f) }, Width = 4f, DefaultColor = Ink with { A = 0.75f } });
        float reward = foot + 92f;
        if (text.OldReward.Length > 0)
        {
            int small = (int)(34 * size);
            Write(font, text.OldReward, small, Margin, reward, 0f, HorizontalAlignment.Left, Ink with { A = 0.7f });
            float length = font.GetStringSize(GameTranslation.Say(text.OldReward), fontSize: small).X;
            _page.AddChild(new Line2D { Points = new[] { new Vector2(Margin - 6f, reward + 26f), new Vector2(Margin + (length * 0.5f), reward + 21f), new Vector2(Margin + length + 8f, reward + 25f) }, Width = 4f, DefaultColor = RedInk });
            Write(font, text.Reward, (int)(43 * size), Margin, reward + 34f, 0f, HorizontalAlignment.Left, RedInk);
            reward += 40f;
        }
        else
        {
            Write(font, text.Reward, (int)(50 * size), Margin, reward, 0f, HorizontalAlignment.Left, Ink);
        }

        if (text.Urgent)
        {
            Stamp(new Vector2(Size.X - 250f, 22f));
        }

        Write(font, $"— {text.Author}", (int)(38 * size), Margin, reward + 60f, 0f, HorizontalAlignment.Left, Ink);
        if (noted)
        {
            // En travers, d'une autre main : ceux-là n'ont pas demandé la permission.
            Font other = HandOf(text.Hand == 2 ? 1 : 2);
            var slip = new Control { Position = new Vector2(Margin - 10f, Size.Y - 150f), Rotation = -0.05f + ((text.Seed % 5) * 0.012f) };
            _page.AddChild(slip);
            int written = Fit(other, text.Note, 46, 24, width + 10f, 118f);
            slip.AddChild(Line(other, text.Note, written, width + 10f, HorizontalAlignment.Left, RedInk));
        }
    }

    /// <summary>Coup de tampon « URGENT », de travers, comme toujours quand on est pressé.</summary>
    private void Stamp(Vector2 at)
    {
        var stamp = new PanelContainer { Position = at, Rotation = 0.11f };
        stamp.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            DrawCenter = false,
            BorderColor = StampInk,
            BorderWidthLeft = 5, BorderWidthTop = 5, BorderWidthRight = 5, BorderWidthBottom = 5,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 0, ContentMarginBottom = 2,
        });
        Label word = Line(GD.Load<Font>("res://Assets/Fonts/Exo2/Exo2-Variable.ttf"), "URGENT", 44, 0f, HorizontalAlignment.Center, StampInk);
        stamp.AddChild(word);
        _page.AddChild(stamp);
    }

    private void WriteAd(PaperText text)
    {
        Font font = HandOf(text.Hand);
        float width = Size.X - 56f;
        int size = Fit(font, text.Text, 58, 24, width, Size.Y - 118f);
        float height = HeightOf(font, text.Text, size, width);
        Write(font, text.Text, size, 28f, 66f + ((Size.Y - 100f - height) * 0.5f), width, HorizontalAlignment.Center, Ink);
    }

    /// <summary>On écrit aussi gros que la place le permet, comme tout le monde.</summary>
    private static int Fit(Font font, string text, int size, int smallest, float width, float height)
    {
        while (size > smallest && HeightOf(font, text, size, width) > height)
        {
            size--;
        }

        return size;
    }

    private float Write(Font font, string text, int size, float left, float top, float width, HorizontalAlignment align, Color color)
    {
        Label label = Line(font, text, size, width, align, color);
        label.Position = new Vector2(left, top);
        _page.AddChild(label);
        return HeightOf(font, text, size, width);
    }

    private static Label Line(Font font, string text, int size, float width, HorizontalAlignment align, Color color)
    {
        var label = new Label { Text = text, HorizontalAlignment = align, AutowrapMode = width > 0f ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeConstantOverride("outline_size", 0);
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 0);
        label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        label.AddThemeConstantOverride("line_spacing", -6);
        if (width > 0f)
        {
            label.Size = new Vector2(width, 10f);
            label.CustomMinimumSize = new Vector2(width, 0f);
        }

        return label;
    }

    private static float HeightOf(Font font, string text, int size, float width)
    {
        Vector2 block = font.GetMultilineStringSize(GameTranslation.Say(text), HorizontalAlignment.Left, width > 0f ? width : -1f, size);
        int lines = Mathf.Max(1, Mathf.RoundToInt(block.Y / font.GetHeight(size)));
        return block.Y - ((lines - 1) * 6f);
    }

    /// <summary>Chacun son tour, dans l'ordre d'arrivée (tout se passe sur le fil principal).</summary>
    private sealed class Turnstile
    {
        private readonly Queue<TaskCompletionSource> _waiting = new();
        private bool _taken;

        public Task Enter()
        {
            if (!_taken)
            {
                _taken = true;
                return Task.CompletedTask;
            }

            var turn = new TaskCompletionSource();
            _waiting.Enqueue(turn);
            return turn.Task;
        }

        public void Leave()
        {
            if (_waiting.TryDequeue(out TaskCompletionSource? next))
            {
                next.SetResult();
            }
            else
            {
                _taken = false;
            }
        }
    }
}
