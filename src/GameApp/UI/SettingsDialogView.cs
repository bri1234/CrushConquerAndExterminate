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

namespace GameApp.UI;

/// <summary>
/// Carries the editable settings state that the settings dialog renders.
/// </summary>
/// <param name="StatusText">The status line below the settings rows.</param>
/// <param name="MapDragMode">The selected map drag mode.</param>
/// <param name="MinimapSize">The selected minimap size.</param>
/// <param name="MusicVolumePercent">The selected music volume in percent.</param>
/// <param name="SoundEffectsVolumePercent">The selected sound-effect volume in percent.</param>
/// <param name="AutosaveIntervalMinutes">The selected autosave interval, or zero when off.</param>
internal sealed record SettingsDialogView(
    string StatusText,
    MapDragMode MapDragMode,
    MinimapSize MinimapSize,
    int MusicVolumePercent,
    int SoundEffectsVolumePercent,
    int AutosaveIntervalMinutes)
{
    /// <summary>Gets whether selection hints are enabled.</summary>
    internal bool ShowControlHints { get; init; }

    /// <summary>Gets the pending interface and speech language.</summary>
    public GameLanguage Language { get; init; }

    /// <summary>Gets the pending world resolution scale.</summary>
    internal float RenderScale { get; init; }

    /// <summary>Gets the pending frame rate limit.</summary>
    internal int FrameRateLimit { get; init; }

    /// <summary>Gets the pending shading preset.</summary>
    public GraphicsQuality? GraphicsQuality { get; init; }
    public GraphicsQuality? Recommendation { get; init; }
    public bool CanTestGraphics { get; init; }

    /// <summary>Gets the pending local landscape choice.</summary>
    public TerrainStyle TerrainStyle { get; init; }

    /// <summary>Gets whether the local diagnostic listener is selected.</summary>
    public bool HttpDiagnosticsEnabled { get; init; } = true;
    /// <summary>Gets the current listener state, or null for an unapplied choice.</summary>
    public string? HttpDiagnosticsStatus
    {
        get; init;
    }
}
