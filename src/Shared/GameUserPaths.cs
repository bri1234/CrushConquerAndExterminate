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

namespace GameStorage;

/// <summary>Resolves the shared desktop settings and map directories for CCE and its tools.</summary>
internal static class GameUserPaths
{
    private const string ApplicationDirectoryName = "CrushConquerAndExterminate";
    private const string LinuxApplicationDirectoryName = "crush-conquer-and-exterminate";

    /// <summary>Local map layouts rendered using the game's own terrain.</summary>
    internal const string LayoutsDirectory = "layouts";

    /// <summary>
    /// Resolves one configuration file of this application for the current platform.
    /// </summary>
    /// <param name="fileName">The configuration file name.</param>
    /// <returns>The absolute path the file lives at.</returns>
    internal static string GetDefaultFilePath(string fileName) => GetDefaultFilePath(
        GetCurrentPlatform(),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"),
        fileName);

    /// <summary>
    /// Resolves the default settings file from explicit platform and environment values.
    /// </summary>
    /// <param name="platform">The target desktop platform.</param>
    /// <param name="localApplicationData">The local application data directory.</param>
    /// <param name="userProfile">The user profile directory.</param>
    /// <param name="xdgConfigHome">The optional Linux XDG configuration directory.</param>
    /// <param name="fileName">The configuration file to address inside the directory.</param>
    /// <returns>The absolute configuration file path.</returns>
    /// <remarks>
    /// The directory is shared by every configuration file this application writes, so the file
    /// name is a parameter rather than a constant. Resolving it a second time somewhere else
    /// would mean two places deciding where a player's configuration lives.
    /// </remarks>
    internal static string GetDefaultFilePath(
        GameSettingsPlatform platform,
        string localApplicationData,
        string userProfile,
        string? xdgConfigHome,
        string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        string root = platform switch
        {
            GameSettingsPlatform.Windows => RequirePath(
                localApplicationData,
                "The local application data directory is unavailable."),
            GameSettingsPlatform.Linux =>
                !string.IsNullOrWhiteSpace(xdgConfigHome) && Path.IsPathFullyQualified(xdgConfigHome)
                    ? xdgConfigHome
                    : Path.Combine(
                        RequirePath(userProfile, "The user profile directory is unavailable."),
                        ".config"),
            GameSettingsPlatform.MacOS => Path.Combine(
                RequirePath(userProfile, "The user profile directory is unavailable."),
                "Library",
                "Application Support"),
            _ => throw new PlatformNotSupportedException(
                "Application settings are not supported on this operating system."),
        };
        string applicationDirectory = platform == GameSettingsPlatform.Linux
            ? LinuxApplicationDirectoryName
            : ApplicationDirectoryName;
        return Path.GetFullPath(Path.Combine(root, applicationDirectory, fileName));
    }

    /// <summary>
    /// Detects the active supported desktop platform.
    /// </summary>
    /// <returns>The current platform.</returns>
    private static GameSettingsPlatform GetCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return GameSettingsPlatform.Windows;
        }

        if (OperatingSystem.IsLinux())
        {
            return GameSettingsPlatform.Linux;
        }

        if (OperatingSystem.IsMacOS())
        {
            return GameSettingsPlatform.MacOS;
        }

        return GameSettingsPlatform.Unsupported;
    }

    /// <summary>
    /// Ensures that a required platform path is available.
    /// </summary>
    /// <param name="path">The path to validate.</param>
    /// <param name="message">The exception message for an unavailable path.</param>
    /// <returns>The non-empty path.</returns>
    private static string RequirePath(string path, string message) =>
        string.IsNullOrWhiteSpace(path) ? throw new InvalidOperationException(message) : path;
}

/// <summary>
/// Identifies a supported desktop settings-location convention.
/// </summary>
internal enum GameSettingsPlatform
{
    Unsupported,
    Windows,
    Linux,
    MacOS,
}
