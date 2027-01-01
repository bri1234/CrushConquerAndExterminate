/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameApp.GameScreen;
using GameCoreLib.Render;

namespace GameApp.Application;

/// <summary>
/// Contains persistent application settings selected by the player.
/// </summary>
internal sealed class GameSettings
{
    internal const int MinimumMusicVolumePercent = 0;
    internal const int MaximumMusicVolumePercent = 100;
    internal const int DefaultMusicVolumePercent = 60;
    internal const int MinimumSoundEffectsVolumePercent = 0;
    internal const int MaximumSoundEffectsVolumePercent = 100;
    internal const int DefaultSoundEffectsVolumePercent = 80;
    internal const int DefaultAutosaveIntervalMinutes = 3;
    internal const float DefaultRenderScale = 1f;
    internal const int DefaultFrameRateLimit = 60;
    internal const MapDragMode DefaultMapDragMode = GameScreen.MapDragMode.MoveViewport;
    internal const MinimapSize DefaultMinimapSize = GameScreen.MinimapSize.Normal;
    internal const int AutosaveDisabledIntervalMinutes = 0;

    /// <summary>
    /// The selectable autosave intervals in minutes, with zero switching autosave off.
    /// </summary>
    /// <remarks>
    /// A fixed list instead of a free number: the value is cycled by clicking its settings row,
    /// the way the volumes and the map drag mode are, and every entry has to be a sensible
    /// answer on its own.
    /// </remarks>
    internal static readonly int[] AutosaveIntervalMinuteValues =
        [AutosaveDisabledIntervalMinutes, 1, 2, 3, 5, 10, 15, 30];

    /// <summary>Gets or sets the background-music volume in percent.</summary>
    internal int MusicVolumePercent { get; set; } = DefaultMusicVolumePercent;

    /// <summary>Gets or sets the sound-effect volume in percent.</summary>
    internal int SoundEffectsVolumePercent { get; set; } = DefaultSoundEffectsVolumePercent;

    /// <summary>Gets or sets the autosave interval in minutes, or zero when it is off.</summary>
    internal int AutosaveIntervalMinutes { get; set; } = DefaultAutosaveIntervalMinutes;

    /// <summary>Gets or sets how a mouse drag moves the visible part of a game map.</summary>
    internal MapDragMode MapDragMode { get; set; } = DefaultMapDragMode;

    /// <summary>Gets or sets how many reference pixels one map tile occupies on the minimap.</summary>
    internal MinimapSize MinimapSize { get; set; } = DefaultMinimapSize;

    /// <summary>Gets or sets the language of the interface and unit voices.</summary>
    internal GameLanguage Language { get; set; } = GameLanguage.English;

    /// <summary>Whether to use the measured quality instead of a manual preset.</summary>
    internal bool AutomaticGraphicsQuality { get; set; } = true;
    internal GraphicsQuality? RecommendedGraphicsQuality { get; set; }
    internal bool ShowGraphicsAdvice { get; set; } = true;

    /// <summary>Gets or sets the effective quality for matches and the test arena.</summary>
    internal GraphicsQuality GraphicsQuality { get; set; } = GraphicsQuality.Medium;

    /// <summary>World resolution presets as fractions of the window dimensions.</summary>
    internal static readonly float[] RenderScales = [0.5f, 2f / 3f, 0.75f, 0.85f, 1f];

    /// <summary>Frame limits in frames per second. Zero disables the limit.</summary>
    internal static readonly int[] FrameRateLimits = [30, 45, 60, 0];

    /// <summary>Scales the world independently of the interface.</summary>
    internal float RenderScale { get; set; } = DefaultRenderScale;

    /// <summary>Limits frame delivery in menus and matches.</summary>
    internal int FrameRateLimit { get; set; } = DefaultFrameRateLimit;

    /// <summary>Gets or sets the local terrain artwork without changing the map.</summary>
    internal TerrainStyle TerrainStyle { get; set; } = TerrainStyle.MapArtwork;

    /// <summary>Recovers the default independently of the other preferences.</summary>
    internal static GraphicsQuality ParseGraphicsQuality(string? value) =>
        Enum.TryParse(value, ignoreCase: true, out GraphicsQuality quality) && Enum.IsDefined(quality)
            ? quality
            : GraphicsQuality.Medium;

    /// <summary>Gets or sets whether the local read-only HTTP diagnostic server is enabled.</summary>
    internal bool HttpDiagnosticsEnabled { get; set; } = true;

    /// <summary>Shows selection and camera hints during normal gameplay.</summary>
    internal bool ShowControlHints { get; set; } = true;

    /// <summary>
    /// Snaps a stored or edited interval to the nearest supported value.
    /// </summary>
    /// <param name="intervalMinutes">The interval to normalize.</param>
    /// <returns>A value contained in <see cref="AutosaveIntervalMinuteValues"/>.</returns>
    internal static int NormalizeAutosaveIntervalMinutes(int intervalMinutes) =>
        AutosaveIntervalMinuteValues.Contains(intervalMinutes)
            ? intervalMinutes
            : DefaultAutosaveIntervalMinutes;

    /// <summary>
    /// Reads a stored map-drag behavior, falling back to the default for an unknown name.
    /// </summary>
    /// <param name="storedValue">The name read from the settings file, if any.</param>
    /// <returns>A defined map-drag behavior.</returns>
    /// <remarks>
    /// The value is stored under its name rather than its number, so the settings file stays
    /// readable and reordering the enum cannot silently change what a player selected. An
    /// unknown name costs that one setting instead of the whole file, which is what a failed
    /// deserialization would cost.
    /// </remarks>
    internal static MapDragMode ParseMapDragMode(string? storedValue) =>
        Enum.TryParse(storedValue, ignoreCase: true, out MapDragMode mode) && Enum.IsDefined(mode)
            ? mode
            : DefaultMapDragMode;

    /// <summary>
    /// Reads a stored minimap size, falling back to the default for an unknown name.
    /// </summary>
    /// <param name="storedValue">The name read from the settings file, if any.</param>
    /// <returns>A defined minimap size.</returns>
    /// <remarks>
    /// Stored under its name for the same reason as the map drag mode: inserting a step into
    /// the enum must not silently change what a player selected.
    /// </remarks>
    internal static MinimapSize ParseMinimapSize(string? storedValue) =>
        Enum.TryParse(storedValue, ignoreCase: true, out MinimapSize size) && Enum.IsDefined(size)
            ? size
            : DefaultMinimapSize;
}
