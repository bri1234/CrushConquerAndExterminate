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

namespace GameCoreLib.Helper;

/// <summary>
/// Locates optional native user assets in the current user's application data directory.
/// </summary>
internal static class GameAssetLocator
{
    private const string ApplicationDirectoryName = "CrushConquerAndExterminate";
    private const string LinuxApplicationDirectoryName = "crush-conquer-and-exterminate";
    private const string AssetsDirectoryName = "assets";
    private const string SavesDirectoryName = "saves";

    /// <summary>
    /// Finds an existing file below the native user asset directory.
    /// </summary>
    /// <param name="relativePath">The path relative to the asset directory.</param>
    /// <returns>The absolute file path, or <see langword="null"/> when it is unavailable.</returns>
    internal static string? FindFile(string relativePath) =>
        FindPath(relativePath, File.Exists);

    /// <summary>
    /// Finds an existing directory below the native user asset directory.
    /// </summary>
    /// <param name="relativePath">The path relative to the asset directory.</param>
    /// <returns>The absolute directory path, or <see langword="null"/> when it is unavailable.</returns>
    internal static string? FindDirectory(string relativePath) =>
        FindPath(relativePath, Directory.Exists);

    /// <summary>
    /// Gets and creates the current user's writable native asset directory.
    /// </summary>
    /// <returns>The absolute asset directory path.</returns>
    internal static string GetWritableAssetsDirectory()
    {
        string directory = GetAssetsDirectory();
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// Resolves an asset directory from explicit platform and environment values.
    /// </summary>
    /// <param name="platform">The target desktop platform.</param>
    /// <param name="localApplicationData">The operating system's local application data directory.</param>
    /// <param name="userProfile">The current user's profile directory.</param>
    /// <param name="xdgDataHome">The optional Linux XDG data directory.</param>
    /// <returns>The absolute native asset directory path.</returns>
    internal static string ResolveAssetsDirectory(
        GameAssetStoragePlatform platform,
        string localApplicationData,
        string userProfile,
        string? xdgDataHome) =>
        ResolveDataDirectory(
            platform,
            localApplicationData,
            userProfile,
            xdgDataHome,
            AssetsDirectoryName);

    /// <summary>
    /// Resolves the save-game directory from explicit platform and environment values.
    /// </summary>
    /// <param name="platform">The target desktop platform.</param>
    /// <param name="localApplicationData">The operating system's local application data directory.</param>
    /// <param name="userProfile">The current user's profile directory.</param>
    /// <param name="xdgDataHome">The optional Linux XDG data directory.</param>
    /// <returns>The absolute save-game directory path.</returns>
    internal static string ResolveSaveDirectory(
        GameAssetStoragePlatform platform,
        string localApplicationData,
        string userProfile,
        string? xdgDataHome) =>
        ResolveDataDirectory(
            platform,
            localApplicationData,
            userProfile,
            xdgDataHome,
            SavesDirectoryName);

    /// <summary>
    /// Gets and creates the current user's writable save-game directory.
    /// </summary>
    /// <returns>The absolute save-game directory path.</returns>
    internal static string GetWritableSaveDirectory()
    {
        string directory = ResolveSaveDirectory(
            GetCurrentPlatform(),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable("XDG_DATA_HOME"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// Resolves one directory below the application's per-user data directory.
    /// </summary>
    /// <param name="platform">The target desktop platform.</param>
    /// <param name="localApplicationData">The operating system's local application data directory.</param>
    /// <param name="userProfile">The current user's profile directory.</param>
    /// <param name="xdgDataHome">The optional Linux XDG data directory.</param>
    /// <param name="leafDirectoryName">The directory name below the application directory.</param>
    /// <returns>The absolute directory path.</returns>
    private static string ResolveDataDirectory(
        GameAssetStoragePlatform platform,
        string localApplicationData,
        string userProfile,
        string? xdgDataHome,
        string leafDirectoryName)
    {
        string dataDirectory = platform switch
        {
            GameAssetStoragePlatform.Windows => RequireDirectory(
                localApplicationData,
                "The local application data directory is unavailable."),
            GameAssetStoragePlatform.Linux => ResolveLinuxDataDirectory(
                userProfile,
                xdgDataHome),
            GameAssetStoragePlatform.MacOS => Path.Combine(
                RequireDirectory(userProfile, "The user profile directory is unavailable."),
                "Library",
                "Application Support"),
            _ => throw new PlatformNotSupportedException(
                "Native asset storage is not supported on this operating system."),
        };
        string applicationDirectoryName = platform == GameAssetStoragePlatform.Linux
            ? LinuxApplicationDirectoryName
            : ApplicationDirectoryName;

        return Path.GetFullPath(Path.Combine(
            dataDirectory,
            applicationDirectoryName,
            leafDirectoryName));
    }

    /// <summary>
    /// Gets the current user's native asset directory without creating it.
    /// </summary>
    /// <returns>The absolute asset directory path.</returns>
    private static string GetAssetsDirectory() => ResolveAssetsDirectory(
        GetCurrentPlatform(),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetEnvironmentVariable("XDG_DATA_HOME"));

    /// <summary>
    /// Combines a native asset path with the current user's asset directory.
    /// </summary>
    /// <param name="relativePath">The path relative to the asset directory.</param>
    /// <param name="exists">Determines whether the resulting path is usable.</param>
    /// <returns>The absolute path when it exists; otherwise, <see langword="null"/>.</returns>
    private static string? FindPath(string relativePath, Func<string, bool> exists)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(exists);
        if (Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException("A native asset path must be relative.", nameof(relativePath));
        }

        string assetsDirectory = GetAssetsDirectory();
        string candidate = Path.GetFullPath(Path.Combine(assetsDirectory, relativePath));
        string relativeCandidate = Path.GetRelativePath(assetsDirectory, candidate);
        if (relativeCandidate == ".." ||
            relativeCandidate.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "A native asset path must remain inside the asset directory.",
                nameof(relativePath));
        }

        return exists(candidate) ? candidate : null;
    }

    /// <summary>
    /// Identifies the current supported desktop platform.
    /// </summary>
    /// <returns>The current asset storage platform.</returns>
    private static GameAssetStoragePlatform GetCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return GameAssetStoragePlatform.Windows;
        }

        if (OperatingSystem.IsLinux())
        {
            return GameAssetStoragePlatform.Linux;
        }

        if (OperatingSystem.IsMacOS())
        {
            return GameAssetStoragePlatform.MacOS;
        }

        return GameAssetStoragePlatform.Unsupported;
    }

    /// <summary>
    /// Resolves the Linux data directory according to the XDG base directory convention.
    /// </summary>
    /// <param name="userProfile">The current user's profile directory.</param>
    /// <param name="xdgDataHome">The optional Linux XDG data directory.</param>
    /// <returns>The Linux user data directory.</returns>
    private static string ResolveLinuxDataDirectory(string userProfile, string? xdgDataHome)
    {
        if (!string.IsNullOrWhiteSpace(xdgDataHome) && Path.IsPathFullyQualified(xdgDataHome))
        {
            return xdgDataHome;
        }

        return Path.Combine(
            RequireDirectory(userProfile, "The user profile directory is unavailable."),
            ".local",
            "share");
    }

    /// <summary>
    /// Ensures that a required operating system directory is available.
    /// </summary>
    /// <param name="directory">The directory value to validate.</param>
    /// <param name="message">The exception message used when it is unavailable.</param>
    /// <returns>The validated directory.</returns>
    private static string RequireDirectory(string directory, string message) =>
        string.IsNullOrWhiteSpace(directory)
            ? throw new InvalidOperationException(message)
            : directory;
}

/// <summary>
/// Identifies a desktop platform's native asset storage convention.
/// </summary>
internal enum GameAssetStoragePlatform
{
    Unsupported,
    Windows,
    Linux,
    MacOS,
}
