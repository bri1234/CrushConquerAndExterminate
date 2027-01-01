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

using GameApp.Application;
using GameStorage;
using GameCoreLib.Render;
using GameApp.GameScreen;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies persistent application settings and platform-specific locations.
/// </summary>
public sealed class GameSettingsStoreTests
{
    /// <summary>Protects existing presets and persists the measured value independently of manual overrides.</summary>
    [Fact]
    public void AutomaticQualityIsForNewProfilesAndRemembersTheTest()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new GameSettingsStore(path);
            Assert.True(store.Load().AutomaticGraphicsQuality);
            Assert.Null(store.Load().RecommendedGraphicsQuality);

            File.WriteAllText(path, """{"graphicsQuality":"High"}""");
            var settings = store.Load();
            Assert.False(settings.AutomaticGraphicsQuality);
            Assert.Equal(GraphicsQuality.High, settings.GraphicsQuality);
            settings.RecommendedGraphicsQuality = GraphicsQuality.Medium;
            settings.ShowGraphicsAdvice = false;
            store.Save(settings);

            var loaded = store.Load();
            Assert.False(loaded.ShowGraphicsAdvice);
            Assert.Equal(GraphicsQuality.Medium, loaded.RecommendedGraphicsQuality);
            Assert.Equal(GraphicsQuality.High, loaded.GraphicsQuality);
            loaded.AutomaticGraphicsQuality = true;
            loaded.GraphicsQuality = GraphicsQuality.Medium;
            store.Save(loaded);
            Assert.True(store.Load().AutomaticGraphicsQuality);
            Assert.Equal(GraphicsQuality.Medium, store.Load().GraphicsQuality);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Restores every graphics choice and ignores unsupported values independently.</summary>
    [Fact]
    public void RenderScaleAndFrameRateRoundTrip()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new GameSettingsStore(path);
            Assert.Equal(1f, store.Load().RenderScale);
            Assert.Equal(60, store.Load().FrameRateLimit);

            File.WriteAllText(path, """{"renderScale":0,"frameRateLimit":-1,"graphicsQuality":"High"}""");
            var settings = store.Load();
            Assert.Equal(1f, settings.RenderScale);
            Assert.Equal(60, settings.FrameRateLimit);
            Assert.Equal(GraphicsQuality.High, settings.GraphicsQuality);

            foreach (float scale in GameSettings.RenderScales)
            {
                foreach (int limit in GameSettings.FrameRateLimits)
                {
                    store.Save(new GameSettings { RenderScale = scale, FrameRateLimit = limit });
                    var loaded = store.Load();
                    Assert.Equal(scale, loaded.RenderScale);
                    Assert.Equal(limit, loaded.FrameRateLimit);
                }
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Language changes survive restarts, while invalid preferences default to English.</summary>
    [Fact]
    public void LanguageRoundTrips()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new GameSettingsStore(path);
            Assert.Equal(GameLanguage.English, store.Load().Language);
            File.WriteAllText(path, """{"language":"Unknown"}""");
            Assert.Equal(GameLanguage.English, store.Load().Language);
            foreach (GameLanguage language in Enum.GetValues<GameLanguage>())
            {
                store.Save(new GameSettings { Language = language });
                Assert.Equal(language, store.Load().Language);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Checks translations for settings, game controls and accented unit names.</summary>
    [Theory]
    [InlineData("Language", "Sprache")]
    [InlineData("Render Scale", "Renderauflösung")]
    [InlineData("Frame Rate Limit", "Maximale Bildrate")]
    [InlineData("UNLIMITED", "UNBEGRENZT")]
    [InlineData("Resume Game", "Weiterspielen")]
    [InlineData("Machine Gunner", "MG-Schütze")]
    [InlineData("Viper Tank", "Viper-Panzer")]
    [InlineData("Bonebreaker", "Knochenbrecher")]
    [InlineData("Bone Crusher", "Knochenquetscher")]
    [InlineData("Arc Strider", "Blitzläufer")]
    [InlineData("Logic Core", "Logikkern")]
    [InlineData("Sky Ferry", "Luftfähre")]
    [InlineData("9. Beast Keeper", "9. Bestienhüter")]
    public void TranslatesLabelsWithoutChangingTheEnglishSource(string source, string expected)
    {
        Assert.Equal(expected, GameText.Translate(source, GameLanguage.German));
        Assert.Equal(source, GameText.Translate(source, GameLanguage.English));
    }

    /// <summary>Round-trips each terrain style and leaves existing preferences on the map artwork.</summary>
    [Fact]
    public void TerrainStyleRoundTrips()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new GameSettingsStore(path);
            Assert.Equal(TerrainStyle.MapArtwork, store.Load().TerrainStyle);
            File.WriteAllText(path, """{"terrainStyle":"missing","graphicsQuality":"High"}""");
            Assert.Equal(TerrainStyle.MapArtwork, store.Load().TerrainStyle);
            Assert.Equal(GraphicsQuality.High, store.Load().GraphicsQuality);
            foreach (var style in Enum.GetValues<TerrainStyle>())
            {
                store.Save(new GameSettings { TerrainStyle = style });
                Assert.Equal(style, store.Load().TerrainStyle);
                Assert.NotEqual(style.Label(), GameText.Translate(style.Label(), GameLanguage.German));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Preserves all shading presets and defaults missing or unknown values to Medium.</summary>
    [Fact]
    public void GraphicsQualityRoundTrips()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new GameSettingsStore(path);
            Assert.Equal(GraphicsQuality.Medium, store.Load().GraphicsQuality);
            File.WriteAllText(path, """{"graphicsQuality":"Unknown"}""");
            Assert.Equal(GraphicsQuality.Medium, store.Load().GraphicsQuality);
            foreach (GraphicsQuality quality in Enum.GetValues<GraphicsQuality>())
            {
                store.Save(new GameSettings { GraphicsQuality = quality });
                Assert.Equal(quality, store.Load().GraphicsQuality);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Enables HTTP diagnostics for new and existing settings, and persists explicit choices.</summary>
    [Fact]
    public void HttpDiagnosticsDefaultsOnAndPersistsBothChoices()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new GameSettingsStore(path);
            Assert.True(store.Load().HttpDiagnosticsEnabled);
            File.WriteAllText(path, "{}");
            Assert.True(store.Load().HttpDiagnosticsEnabled);
            foreach (bool enabled in new[] { false, true })
            {
                store.Save(new GameSettings { HttpDiagnosticsEnabled = enabled });
                Assert.Equal(enabled, store.Load().HttpDiagnosticsEnabled);
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    /// <summary>
    /// Saves and restores the volume and control hint settings.
    /// </summary>
    [Fact]
    public void SettingsRoundTripPreservesVolumesAndControlHints()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string settingsPath = Path.Combine(directory, "nested", "settings.json");
            var store = new GameSettingsStore(settingsPath);

            store.Save(new GameSettings
            {
                MusicVolumePercent = 80,
                SoundEffectsVolumePercent = 70,
                ShowControlHints = false,
            });
            GameSettings restored = store.Load();

            Assert.Equal(80, restored.MusicVolumePercent);
            Assert.Equal(70, restored.SoundEffectsVolumePercent);
            Assert.False(restored.ShowControlHints);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Returns default settings when no settings file exists.
    /// </summary>
    [Fact]
    public void MissingSettingsFileReturnsDefaults()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            var store = new GameSettingsStore(Path.Combine(directory, "settings.json"));

            GameSettings settings = store.Load();

            Assert.Equal(GameSettings.DefaultMusicVolumePercent, settings.MusicVolumePercent);
            Assert.Equal(
                GameSettings.DefaultSoundEffectsVolumePercent,
                settings.SoundEffectsVolumePercent);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Uses the XDG configuration directory on Linux when it is absolute.
    /// </summary>
    [Fact]
    public void LinuxSettingsUseXdgConfigHome()
    {
        string xdgConfigHome = CreateAbsoluteTestPath("xdg-config");

        string result = GameUserPaths.GetDefaultFilePath(
            GameSettingsPlatform.Linux,
            CreateAbsoluteTestPath("LocalAppData"),
            CreateAbsoluteTestPath("Profile"),
            xdgConfigHome, "settings.json");

        Assert.Equal(
            Path.Combine(
                xdgConfigHome,
                "crush-conquer-and-exterminate",
                "settings.json"),
            result);
    }

    /// <summary>
    /// Stores Windows settings below local application data.
    /// </summary>
    [Fact]
    public void WindowsSettingsUseLocalApplicationData()
    {
        string localApplicationData = CreateAbsoluteTestPath("LocalAppData");

        string result = GameUserPaths.GetDefaultFilePath(
            GameSettingsPlatform.Windows,
            localApplicationData,
            CreateAbsoluteTestPath("Profile"),
            null, "settings.json");

        Assert.Equal(
            Path.Combine(
                localApplicationData,
                "CrushConquerAndExterminate",
                "settings.json"),
            result);
    }

    /// <summary>
    /// Verifies that the autosave interval survives a save and load cycle.
    /// </summary>
    [Fact]
    public void AutosaveIntervalIsPersisted()
    {
        string directory = CreateTemporaryDirectory();
        var store = new GameSettingsStore(Path.Combine(directory, "settings.json"));

        store.Save(new GameSettings { AutosaveIntervalMinutes = 15 });

        Assert.Equal(15, store.Load().AutosaveIntervalMinutes);
    }

    /// <summary>
    /// Verifies that autosave is off by default only when the player switched it off.
    /// </summary>
    [Fact]
    public void AutosaveIsOnByDefaultAndCanBeSwitchedOff()
    {
        string directory = CreateTemporaryDirectory();
        var store = new GameSettingsStore(Path.Combine(directory, "settings.json"));

        Assert.Equal(3, new GameSettings().AutosaveIntervalMinutes);

        store.Save(new GameSettings
        {
            AutosaveIntervalMinutes = GameSettings.AutosaveDisabledIntervalMinutes,
        });

        Assert.Equal(0, store.Load().AutosaveIntervalMinutes);
    }

    /// <summary>
    /// Verifies that a settings file without the interval keeps the default.
    /// </summary>
    /// <remarks>
    /// Every player upgrading from a build without autosave has such a file, and they should
    /// find the feature switched on rather than silently off.
    /// </remarks>
    [Fact]
    public void MissingAutosaveIntervalFallsBackToTheDefault()
    {
        string directory = CreateTemporaryDirectory();
        string path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, "{\"musicVolumePercent\": 40}");

        Assert.Equal(
            GameSettings.DefaultAutosaveIntervalMinutes,
            new GameSettingsStore(path).Load().AutosaveIntervalMinutes);
    }

    /// <summary>
    /// Verifies that an interval outside the supported values is replaced by the default.
    /// </summary>
    [Fact]
    public void UnsupportedAutosaveIntervalFallsBackToTheDefault()
    {
        string directory = CreateTemporaryDirectory();
        string path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, "{\"autosaveIntervalMinutes\": 7}");

        Assert.Equal(
            GameSettings.DefaultAutosaveIntervalMinutes,
            new GameSettingsStore(path).Load().AutosaveIntervalMinutes);
        Assert.Equal(
            GameSettings.DefaultAutosaveIntervalMinutes,
            GameSettings.NormalizeAutosaveIntervalMinutes(-4));
        Assert.Equal(30, GameSettings.NormalizeAutosaveIntervalMinutes(30));
    }

    /// <summary>
    /// Saves and restores the selected map-drag behavior.
    /// </summary>
    /// <remarks>
    /// The setting used to be applied to the running session only, so it was gone at the next
    /// start while every other value on the same dialog survived.
    /// </remarks>
    [Fact]
    public void MapDragModeIsPersisted()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "settings.json");
            var store = new GameSettingsStore(path);

            store.Save(new GameSettings { MapDragMode = MapDragMode.MoveLandscape });

            Assert.Equal(MapDragMode.MoveLandscape, store.Load().MapDragMode);

            // Stored under its name so the file stays readable and reordering the enum cannot
            // silently turn one behavior into the other.
            Assert.Contains("MoveLandscape", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that a settings file written before the setting existed still loads.
    /// </summary>
    [Fact]
    public void MissingMapDragModeFallsBackToTheDefault()
    {
        string directory = CreateTemporaryDirectory();
        string path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, "{\"musicVolumePercent\": 40}");

        Assert.Equal(GameSettings.DefaultMapDragMode, new GameSettingsStore(path).Load().MapDragMode);
    }

    /// <summary>
    /// Verifies that an unreadable map-drag behavior costs that setting and nothing else.
    /// </summary>
    /// <remarks>
    /// An edited or damaged name must not fail the whole file: that would take the installation
    /// directory and both volumes down with it and send the player back to a first start.
    /// </remarks>
    [Fact]
    public void UnknownMapDragModeFallsBackToTheDefaultWithoutLosingTheOtherSettings()
    {
        string directory = CreateTemporaryDirectory();
        string path = Path.Combine(directory, "settings.json");
        File.WriteAllText(
            path,
            "{\"musicVolumePercent\": 40, \"mapDragMode\": \"SpinTheWorld\"}");

        GameSettings restored = new GameSettingsStore(path).Load();

        Assert.Equal(GameSettings.DefaultMapDragMode, restored.MapDragMode);
        Assert.Equal(40, restored.MusicVolumePercent);
        Assert.Equal(MapDragMode.MoveViewport, GameSettings.ParseMapDragMode(null));
        Assert.Equal(MapDragMode.MoveLandscape, GameSettings.ParseMapDragMode("moveLandscape"));
    }

    /// <summary>
    /// Creates a unique temporary directory for one file-system test.
    /// </summary>
    /// <returns>The created absolute directory path.</returns>
    private static string CreateTemporaryDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-settings-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// Creates an absolute platform-native path without writing it.
    /// </summary>
    /// <param name="name">The final path component.</param>
    /// <returns>The absolute test path.</returns>
    private static string CreateAbsoluteTestPath(string name) =>
        Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cce-settings-tests", name));
}
