using System.Linq;
using Godot;

namespace Goose.Gameplay;

public partial class Table
{
    void SetupLayout()
    {
        var window = GetWindow();
        // Preserve explicit launch sizes, the editor's embedded window and mobile fullscreen.
        if (OS.GetName() is "Windows" or "Linux" or "macOS" && DisplayServer.GetName() != "headless" &&
            !window.IsEmbedded() && window.Mode == Window.ModeEnum.Windowed &&
            window.Size == new Vector2I(540, 960) &&
            !OS.GetCmdlineArgs().Any(a => a is "--resolution" or "--position" or "--wid"))
        {
            var room = DisplayServer.ScreenGetUsableRect(window.CurrentScreen).Size;
            int unit = Mathf.Clamp(Mathf.Min(room.X / 9, (room.Y - 72) / 16), 24, 120);
            window.Size = new Vector2I(9 * unit, 16 * unit);
            window.MoveToCenter();
        }
        window.Oversampling = true;
        window.SizeChanged += RefreshLayout;
        RefreshLayout();
    }

    void RefreshLayout()
    {
        var window = GetWindow();
        var view = window.GetVisibleRect();
        if (!view.HasArea()) return;
        var safe = view;
        if (OS.HasFeature("mobile") && window.Size.X > 0 && window.Size.Y > 0)
        {
            // Device cutouts and gesture bars are reported in screen pixels.
            // Intersect with the app first to avoid reserving system insets twice.
            var bounds = new Rect2I(window.Position, window.Size);
            var usable = bounds.Intersection(DisplayServer.GetDisplaySafeArea());
            if (usable.HasArea())
            {
                var ratio = view.Size / (Vector2)window.Size;
                safe = new Rect2((Vector2)(usable.Position - bounds.Position) * ratio, (Vector2)usable.Size * ratio);
            }
        }
        float fit = hud.Layout(view, safe);
        // Keep the basin's projected diameter stable when extra height opens up.
        float halfFov = Mathf.DegToRad(63.5f * .5f);
        // On very tall phone screens the extra vertical field only shows empty
        // floor and wall; cap the growth so the box and pile stay large in portrait.
        float grow = view.Size.Y / (1280 * fit);
        // Layout also runs before the first level exists, so probe the level safely.
        if (LevelInfo?.NewYear == true) grow = Mathf.Min(grow, 1f);
        camera.Fov = Mathf.RadToDeg(2 * Mathf.Atan(Mathf.Tan(halfFov) * grow));
        EndGesture();
    }
}
