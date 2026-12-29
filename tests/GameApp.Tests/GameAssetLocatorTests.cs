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

using GameCoreLib.Helper;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies platform-specific storage paths for optional native game assets.
/// </summary>
public sealed class GameAssetLocatorTests
{
    /// <summary>
    /// Stores Windows assets below local application data.
    /// </summary>
    [Fact]
    public void WindowsUsesLocalApplicationData()
    {
        string localApplicationData = CreateAbsoluteTestPath("LocalAppData");

        string result = GameAssetLocator.ResolveAssetsDirectory(
            GameAssetStoragePlatform.Windows,
            localApplicationData,
            CreateAbsoluteTestPath("Profile"),
            null);

        Assert.Equal(
            Path.Combine(localApplicationData, "CrushConquerAndExterminate", "assets"),
            result);
    }

    /// <summary>
    /// Honors an absolute XDG data directory on Linux.
    /// </summary>
    [Fact]
    public void LinuxUsesXdgDataHomeWhenAvailable()
    {
        string xdgDataHome = CreateAbsoluteTestPath("xdg-data");

        string result = GameAssetLocator.ResolveAssetsDirectory(
            GameAssetStoragePlatform.Linux,
            CreateAbsoluteTestPath("LocalAppData"),
            CreateAbsoluteTestPath("Profile"),
            xdgDataHome);

        Assert.Equal(
            Path.Combine(xdgDataHome, "crush-conquer-and-exterminate", "assets"),
            result);
    }

    /// <summary>
    /// Uses the XDG default below the user profile when no override is configured.
    /// </summary>
    [Fact]
    public void LinuxUsesDefaultDataDirectoryWithoutXdgOverride()
    {
        string userProfile = CreateAbsoluteTestPath("Profile");

        string result = GameAssetLocator.ResolveAssetsDirectory(
            GameAssetStoragePlatform.Linux,
            CreateAbsoluteTestPath("LocalAppData"),
            userProfile,
            null);

        Assert.Equal(
            Path.Combine(
                userProfile,
                ".local",
                "share",
                "crush-conquer-and-exterminate",
                "assets"),
            result);
    }

    /// <summary>
    /// Ignores a relative XDG data directory and uses the default below the user profile.
    /// </summary>
    [Fact]
    public void LinuxIgnoresRelativeXdgDataHome()
    {
        string userProfile = CreateAbsoluteTestPath("Profile");

        string result = GameAssetLocator.ResolveAssetsDirectory(
            GameAssetStoragePlatform.Linux,
            CreateAbsoluteTestPath("LocalAppData"),
            userProfile,
            "relative-data");

        Assert.Equal(
            Path.Combine(
                userProfile,
                ".local",
                "share",
                "crush-conquer-and-exterminate",
                "assets"),
            result);
    }

    /// <summary>
    /// Stores macOS assets below the user's Application Support directory.
    /// </summary>
    [Fact]
    public void MacOsUsesApplicationSupport()
    {
        string userProfile = CreateAbsoluteTestPath("Profile");

        string result = GameAssetLocator.ResolveAssetsDirectory(
            GameAssetStoragePlatform.MacOS,
            CreateAbsoluteTestPath("LocalAppData"),
            userProfile,
            null);

        Assert.Equal(
            Path.Combine(
                userProfile,
                "Library",
                "Application Support",
                "CrushConquerAndExterminate",
                "assets"),
            result);
    }

    /// <summary>
    /// Rejects platforms without a defined desktop storage convention.
    /// </summary>
    [Fact]
    public void UnsupportedPlatformIsRejected()
    {
        Assert.Throws<PlatformNotSupportedException>(() =>
            GameAssetLocator.ResolveAssetsDirectory(
                GameAssetStoragePlatform.Unsupported,
                CreateAbsoluteTestPath("LocalAppData"),
                CreateAbsoluteTestPath("Profile"),
                null));
    }

    /// <summary>
    /// Creates an absolute test path without writing to the file system.
    /// </summary>
    /// <param name="name">The final path component.</param>
    /// <returns>An absolute platform-native path.</returns>
    private static string CreateAbsoluteTestPath(string name) =>
        Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cce-tests", name));
}
