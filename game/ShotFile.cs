using Godot;

namespace Starfoundry.Game;

/// <summary>
/// Saves the picture of a scripted capture and says what size it came out in. The window, the picture and the canvas differ on purpose: with the
/// canvas_items stretch (project.godot) a 1920x1080 window draws a 1920x1080 picture of a 1280x720 canvas. A headless run has no renderer, so it
/// saves nothing and says so; the printed checks of a capture still run.
/// </summary>
public static class ShotFile
{
    public static bool Headless => DisplayServer.GetName() == "headless";

    public static void Save(Viewport viewport, string path, string tag)
    {
        var canvas = viewport.GetVisibleRect().Size;
        var window = viewport.GetWindow().Size;
        var lang = Starfoundry.Ui.Loc.Lang;
        if (Headless)
        {
            GD.Print($"{tag} skipped (headless, no picture) {path} lang={lang} window={window.X}x{window.Y} canvas={canvas.X}x{canvas.Y}");
            return;
        }
        var image = viewport.GetTexture().GetImage();
        image.SavePng(path);
        GD.Print($"{tag} saved {path} lang={lang} image={image.GetWidth()}x{image.GetHeight()} window={window.X}x{window.Y} canvas={canvas.X}x{canvas.Y}");
    }

    /// <summary>True when the picture of the viewport is not the size the capture asked for (never in a headless run).</summary>
    public static bool WrongSize(Viewport viewport, int width, int height)
    {
        if (Headless) return false;
        var image = viewport.GetTexture().GetImage();
        return image.GetWidth() != width || image.GetHeight() != height;
    }
}
