using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>Shows one page of maps beside the existing lobby preview without changing the session on hover.</summary>
internal sealed class LobbyMapPicker
{
    internal const int PageSize = 30;
    private int _page;

    internal bool IsOpen { get; private set; }

    /// <summary>Opens the page containing the current map.</summary>
    internal void Open(IReadOnlyList<string> maps, string selected)
    {
        if (maps.Count == 0) return;

        int index = 0;
        while (index < maps.Count && maps[index] != selected) index++;
        _page = index < maps.Count ? index / PageSize : 0;
        IsOpen = true;
    }

    /// <summary>Dismisses the picker without applying a pending preview.</summary>
    internal bool Close()
    {
        bool wasOpen = IsOpen;
        IsOpen = false;
        return wasOpen;
    }

    /// <summary>Gets the bounds of a map on the current page.</summary>
    internal static Rectangle Row(UiMetrics metrics, int index) =>
        IndustrialUiPrimitives.ScaleRectangle(metrics,
            new Rectangle(46 + index / 10 * 310, 127 + index % 10 * 42, 298, 37));

    /// <summary>Gets the page selector.</summary>
    private static Rectangle Pages(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(46, 560, 220, 38));

    /// <summary>Gets the cancel button.</summary>
    private static Rectangle Cancel(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(744, 560, 220, 38));

    /// <summary>Returns the name under the pointer, ignoring unoccupied cells.</summary>
    internal string? HoveredMap(UiMetrics metrics, Point mouse, IReadOnlyList<string> maps)
    {
        for (int i = 0; i < PageSize && _page * PageSize + i < maps.Count; i++)
        {
            if (Row(metrics, i).Contains(mouse)) return maps[_page * PageSize + i];
        }

        return null;
    }

    /// <summary>Pages, confirms one map or cancels an outside click.</summary>
    internal string? Click(UiMetrics metrics, Point mouse, IReadOnlyList<string> maps)
    {
        if (maps.Count > PageSize && Pages(metrics).Contains(mouse))
        {
            int count = (maps.Count + PageSize - 1) / PageSize;
            _page = (_page + count + ChoiceField.Direction(Pages(metrics), mouse, false)) % count;
            return null;
        }

        Close();
        return HoveredMap(metrics, mouse, maps);
    }

    /// <summary>Draws the overlay and keeps the selected map marked while browsing.</summary>
    internal void Draw(SpriteBatch batch, SpriteFont font, Texture2D pixel, UiMetrics metrics,
        Point mouse, IReadOnlyList<string> maps, string selected)
    {
        Rectangle panel = IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(26, 74, 962, 542));
        IndustrialUiPrimitives.DrawPanel(batch, pixel, panel, IndustrialPalette.PanelFillOpaque,
            IndustrialPalette.BorderOuterBright, IndustrialPalette.BorderInner, 2, 1, 6);
        IndustrialUiPrimitives.DrawCenteredText(batch, font, "MAP SELECTION", panel,
            panel.Top + metrics.ScalePixels(13), 0.48f * metrics.Scale, IndustrialPalette.TextPrimary);

        float scale = 0.42f * metrics.Scale;
        for (int i = 0; i < PageSize && _page * PageSize + i < maps.Count; i++)
        {
            Rectangle row = Row(metrics, i);
            string name = maps[_page * PageSize + i];
            ChoiceField.DrawPanel(batch, pixel, row, row.Contains(mouse));
            ChoiceField.DrawText(batch, font, row, name, scale,
                name == selected ? IndustrialPalette.Accent : IndustrialPalette.TextPrimary);
        }

        if (maps.Count > PageSize)
        {
            Rectangle pages = Pages(metrics);
            ChoiceField.Draw(batch, font, pixel, pages, $"{_page + 1} / {(maps.Count + PageSize - 1) / PageSize}",
                scale, pages.Contains(mouse));
        }

        Rectangle cancel = Cancel(metrics);
        ChoiceField.DrawPanel(batch, pixel, cancel, cancel.Contains(mouse));
        ChoiceField.DrawText(batch, font, cancel, GameText.Get("CANCEL"), scale, IndustrialPalette.TextPrimary);
        UiPointer.Hand = HoveredMap(metrics, mouse, maps) is not null || cancel.Contains(mouse) ||
            maps.Count > PageSize && Pages(metrics).Contains(mouse);
    }
}
