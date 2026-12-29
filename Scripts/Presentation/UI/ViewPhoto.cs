using System.Threading.Tasks;
using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Relit l'image d'une petite scène à part (feuille de quête, portrait) sans arrêter le jeu : la carte graphique l'envoie
/// quand elle l'a, au lieu qu'on l'attende.
/// </summary>
public static class ViewPhoto
{
    public static async Task<Image?> Take(SubViewport view)
    {
        ViewportTexture sheet = view.GetTexture();
        if (RenderingServer.GetRenderingDevice() is not { } card || RenderingServer.TextureGetRdTexture(sheet.GetRid()) is not { IsValid: true } drawn
            || card.TextureGetFormat(drawn).Format != RenderingDevice.DataFormat.R8G8B8A8Unorm)
        {
            return sheet.GetImage();
        }

        Vector2I size = view.Size;
        var answer = new TaskCompletionSource<byte[]>();
        if (card.TextureGetDataAsync(drawn, 0, Callable.From((byte[] pixels) => answer.TrySetResult(pixels))) != Error.Ok)
        {
            return sheet.GetImage();
        }

        byte[] read = await answer.Task;
        return read.Length == size.X * size.Y * 4 ? Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgba8, read) : null;
    }
}
