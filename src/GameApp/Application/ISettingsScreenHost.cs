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

namespace GameApp.Application;

/// <summary>
/// Provides the application services that the settings screen needs but does not own.
/// </summary>
internal interface ISettingsScreenHost
{
    /// <summary>Gets the map drag mode currently applied to the running match.</summary>
    MapDragMode MapDragMode
    {
        get;
    }

    /// <summary>Gets the minimap size currently applied to the running match.</summary>
    MinimapSize MinimapSize
    {
        get;
    }

    /// <summary>Previews a selected music volume without persisting it.</summary>
    /// <param name="volumePercent">The previewed volume in percent.</param>
    void PreviewMusicVolume(int volumePercent);

    /// <summary>Previews a selected sound-effect volume without persisting it.</summary>
    /// <param name="volumePercent">The previewed volume in percent.</param>
    void PreviewSoundEffectsVolume(int volumePercent);

    /// <summary>Plays the confirmation sound of a valid interface selection.</summary>
    void PlayUiSelectionSound();

    /// <summary>Applies a confirmed map drag mode to the running match input.</summary>
    /// <param name="mode">The confirmed map drag mode.</param>
    void ApplyMapDragMode(MapDragMode mode);

    /// <summary>Applies a confirmed minimap size to the running match.</summary>
    /// <param name="size">The confirmed minimap size.</param>
    void ApplyMinimapSize(MinimapSize size);

    /// <summary>Replaces the status line of the main menu.</summary>
    /// <param name="status">The new main-menu status text.</param>
    void SetMainMenuStatus(string status);

    /// <summary>Leaves the settings screen and restores the screen it was opened from.</summary>
    /// <param name="returnScreen">The screen the settings dialog was opened from.</param>
    void CloseSettings(ApplicationScreen returnScreen);
}
