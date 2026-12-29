namespace GameCoreLib.Render;

/// <summary>Shares the player palette between the minimap, overlays and model materials.</summary>
internal static class PlayerColors
{
    /// <summary>Gets the display color for a player's palette index.</summary>
    internal static Color Get(int colorIndex)
    {
        return colorIndex switch
        {
            0 => new Color(42, 140, 232),
            1 => new Color(215, 63, 47),
            2 => new Color(225, 195, 53),
            3 => new Color(31, 105, 58),
            4 => new Color(92, 205, 102),
            5 => new Color(202, 202, 202),
            6 => new Color(82, 88, 91),
            7 => new Color(166, 76, 218),
            _ => Color.White,
        };
    }
}
