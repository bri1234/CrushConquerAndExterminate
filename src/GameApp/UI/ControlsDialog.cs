using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>Shared reference opened over either the main menu or the paused match.</summary>
internal sealed class ControlsDialog
{
    private static readonly (string Input, string Action)[] Entries =
    [
        ("Map and selection", ""),
        ("Left click", "Select or issue an order"),
        ("Left drag", "Select a group"),
        ("Shift + click / drag", "Change selection"),
        ("Shift + click ground", "Add waypoint / set rally point"),
        ("Alt + left click", "Force attack (also on allies)"),
        ("Right click / drag", "Deselect or pan"),
        ("Wheel / middle click", "Zoom / reset zoom"),
        ("Ctrl + 0-9 / 0-9", "Assign / recall group"),
        ("Space", "Stop movement / cancel tower order"),
        ("U / double click", "Unload selected transports"),
        ("Click selected HQ", "Deploy headquarters"),
        ("Insert + left click", "Select research, then upgrade target"),
        ("Tab", "Toggle minimap (headquarters level 1)"),
        ("Production and menus", ""),
        ("Left click on unit", "Queue one unit"),
        ("Right click on unit", "Reduce queue"),
        ("Ctrl + left click", "Continuous production"),
        ("Ctrl + right click", "Cancel entire order"),
        ("Alt + click product", "Show production building"),
        ("I / V / C / P", "Infantry / vehicles / prototypes / aircraft"),
        ("B / T / W", "Buildings / towers / walls"),
        ("A / M / R", "Alliances / chat / recycle"),
        ("Enter / Esc", "Send / close chat"),
        ("Ctrl + +/-", "Change speed (host)"),
        ("Ctrl + Home", "Normal speed (host)"),
        ("Esc", "Game menu / back"),
        ("Lobby choices", "Left advances, right goes back"),
    ];

    internal bool IsOpen { get; set; }

    /// <summary>Closes this overlay before the parent menu handles Escape.</summary>
    internal bool Close()
    {
        bool wasOpen = IsOpen;
        IsOpen = false;
        return wasOpen;
    }

    /// <summary>Gets the back button in both menus.</summary>
    private static Rectangle Back(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(520, 627, 240, 46));

    /// <summary>Consumes all clicks while this dialog is open.</summary>
    internal bool HandleClick(UiMetrics metrics, Point mouse)
    {
        if (!IsOpen) return false;
        if (Back(metrics.FitMenu()).Contains(mouse)) Close();
        return true;
    }

    /// <summary>Draws the two columns using the same display scale as the menus.</summary>
    internal void Draw(SpriteBatch batch, SpriteFont font, UiMetrics metrics, Point mouse)
    {
        metrics = metrics.FitMenu();
        Texture2D pixel = IndustrialUiTextures.GetWhitePixel(batch.GraphicsDevice);
        Rectangle panel = IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(24, 24, 1232, 672));
        batch.Begin(samplerState: SamplerState.LinearClamp);
        batch.Draw(pixel, metrics.Viewport.Bounds, IndustrialPalette.ModalScrim);
        IndustrialUiPrimitives.DrawPanel(batch, pixel, panel, IndustrialPalette.PanelFillOpaque,
            IndustrialPalette.BorderOuterBright, IndustrialPalette.BorderInner, 2, 1, 7);
        IndustrialUiPrimitives.DrawCanvasCenteredText(batch, font, "Controls", metrics,
            42, 0.72f, IndustrialPalette.Accent);

        int rows = Entries.Length / 2;
        for (int i = 0; i < Entries.Length; i++)
        {
            int x = 46 + i / rows * 604;
            int y = 93 + i % rows * 37;
            Rectangle row = IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(x, y, 584, 35));
            var (input, action) = Entries[i];
            if (action.Length == 0)
            {
                batch.Draw(pixel, row, IndustrialPalette.BorderInner);
                ChoiceField.DrawText(batch, font, row, GameText.Get(input), 0.5f * metrics.Scale, Color.White);
                continue;
            }

            if (i % 2 == 1) batch.Draw(pixel, row, IndustrialPalette.PanelHeaderFill);
            Rectangle key = IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(x + 4, y, 208, 35));
            Rectangle description = IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(x + 216, y, 364, 35));
            ChoiceField.DrawText(batch, font, key, GameText.Get(input), 0.42f * metrics.Scale, IndustrialPalette.TextMuted);
            ChoiceField.DrawText(batch, font, description, GameText.Get(action), 0.42f * metrics.Scale, Color.White);
        }

        Rectangle back = Back(metrics);
        UiPointer.Hand = back.Contains(mouse);
        ChoiceField.DrawPanel(batch, pixel, back, UiPointer.Hand);
        ChoiceField.DrawText(batch, font, back, GameText.Get("BACK"), 0.5f * metrics.Scale, Color.White);
        batch.End();
    }
}
