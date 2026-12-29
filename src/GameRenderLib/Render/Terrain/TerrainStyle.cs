namespace GameCoreLib.Render;

/// <summary>Local artwork preference, independent of the map archive and multiplayer fingerprint.</summary>
internal enum TerrainStyle
{
    MapArtwork,
    GreenDelta,
    DryRiver,
    OchreDesert,
    OliveGrassland,
    RuinedCity,
}

/// <summary>Stable directory and display names for the available terrain sets.</summary>
internal static class TerrainStyles
{
    /// <summary>Returns the English UI label used as a localization key.</summary>
    internal static string Label(this TerrainStyle style) => style switch
    {
        TerrainStyle.GreenDelta => "Green Delta",
        TerrainStyle.DryRiver => "Dry River",
        TerrainStyle.OchreDesert => "Ochre Desert",
        TerrainStyle.OliveGrassland => "Olive Grassland",
        TerrainStyle.RuinedCity => "Ruined City",
        _ => "Map artwork",
    };

    /// <summary>Identifies landscapes with unmarked tracks, continuous ledges and muted water.</summary>
    internal static bool IsClassic(this TerrainStyle style) =>
        style is TerrainStyle.OchreDesert or TerrainStyle.OliveGrassland or TerrainStyle.RuinedCity;

    /// <summary>Returns the installed asset directory for a replacement style.</summary>
    internal static string Folder(this TerrainStyle style) =>
        Path.Combine(AppContext.BaseDirectory, "Terrain", style.Label().ToLowerInvariant().Replace(' ', '-'));

    /// <summary>Returns the base ground tint for a one-texel-per-cell overview.</summary>
    internal static Color Ground(this TerrainStyle style) => style switch
    {
        TerrainStyle.GreenDelta => new Color(108, 128, 62),
        TerrainStyle.OchreDesert => new Color(132, 79, 30),
        TerrainStyle.OliveGrassland => new Color(105, 107, 35),
        TerrainStyle.RuinedCity => new Color(102, 87, 67),
        _ => new Color(203, 147, 84),
    };

    /// <summary>Matches unmarked tracks and worn city roads on the overview.</summary>
    internal static Color Road(this TerrainStyle style) => style switch
    {
        TerrainStyle.OchreDesert => new Color(155, 94, 37),
        TerrainStyle.OliveGrassland => new Color(103, 65, 32),
        TerrainStyle.RuinedCity => new Color(61, 46, 34),
        _ => new Color(73, 71, 72),
    };

    /// <summary>Matches the shallow-water tint to the material sheet.</summary>
    internal static Color Shallows(this TerrainStyle style) => style switch
    {
        TerrainStyle.GreenDelta => new Color(81, 151, 164),
        TerrainStyle.OchreDesert => new Color(107, 75, 15),
        TerrainStyle.OliveGrassland => new Color(55, 81, 51),
        TerrainStyle.RuinedCity => new Color(54, 75, 34),
        _ => new Color(103, 172, 150),
    };
}
