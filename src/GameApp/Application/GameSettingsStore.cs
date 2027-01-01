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

using System.Text.Json;
using GameApp.Storage;
using GameCoreLib.Render;

namespace GameApp.Application;

/// <summary>
/// Loads and atomically saves application settings in the current user's configuration directory.
/// </summary>
internal sealed class GameSettingsStore
{
    private const string SettingsFileName = "settings.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _filePath;

    /// <summary>
    /// Creates a settings store for one explicit file path.
    /// </summary>
    /// <param name="filePath">The settings JSON file path.</param>
    internal GameSettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
    }

    /// <summary>
    /// Creates the default store for the current desktop platform.
    /// </summary>
    /// <returns>The platform-specific settings store.</returns>
    internal static GameSettingsStore CreateDefault() => new(GetDefaultFilePath(SettingsFileName));

    /// <summary>
    /// Resolves one configuration file of this application for the current platform.
    /// </summary>
    /// <param name="fileName">The configuration file name.</param>
    /// <returns>The absolute path the file lives at.</returns>
    internal static string GetDefaultFilePath(string fileName) => GameStorage.GameUserPaths.GetDefaultFilePath(fileName);

    /// <summary>
    /// Loads the settings file or returns defaults when it does not exist.
    /// </summary>
    /// <returns>The loaded settings.</returns>
    internal GameSettings Load()
    {
        if (!File.Exists(_filePath))
        {
            return new GameSettings();
        }

        using var stream = new FileStream(
            _filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.SequentialScan);
        GameSettingsDocument document = JsonSerializer.Deserialize<GameSettingsDocument>(
            stream,
            JsonOptions) ?? throw new InvalidDataException("The settings file is empty.");
        return new GameSettings
        {
            MusicVolumePercent = Math.Clamp(
                document.MusicVolumePercent ?? GameSettings.DefaultMusicVolumePercent,
                GameSettings.MinimumMusicVolumePercent,
                GameSettings.MaximumMusicVolumePercent),
            SoundEffectsVolumePercent = Math.Clamp(
                document.SoundEffectsVolumePercent ?? GameSettings.DefaultSoundEffectsVolumePercent,
                GameSettings.MinimumSoundEffectsVolumePercent,
                GameSettings.MaximumSoundEffectsVolumePercent),
            AutosaveIntervalMinutes = GameSettings.NormalizeAutosaveIntervalMinutes(
                document.AutosaveIntervalMinutes ?? GameSettings.DefaultAutosaveIntervalMinutes),
            MapDragMode = GameSettings.ParseMapDragMode(document.MapDragMode),
            MinimapSize = GameSettings.ParseMinimapSize(document.MinimapSize),
            Language = Enum.TryParse(document.Language, true, out GameLanguage language) && Enum.IsDefined(language)
                ? language
                : GameLanguage.English,
            TerrainStyle = Enum.TryParse(document.TerrainStyle, true, out TerrainStyle terrain) && Enum.IsDefined(terrain)
                ? terrain : TerrainStyle.MapArtwork,
            RenderScale = document.RenderScale is float scale && GameSettings.RenderScales.Contains(scale)
                ? scale : GameSettings.DefaultRenderScale,
            FrameRateLimit = document.FrameRateLimit is int limit && GameSettings.FrameRateLimits.Contains(limit)
                ? limit : GameSettings.DefaultFrameRateLimit,
            GraphicsQuality = GameSettings.ParseGraphicsQuality(document.GraphicsQuality),
            AutomaticGraphicsQuality = document.AutomaticGraphicsQuality ?? document.GraphicsQuality is null,
            RecommendedGraphicsQuality = Enum.TryParse(document.RecommendedGraphicsQuality, true,
                out GraphicsQuality preset) && Enum.IsDefined(preset) ? preset : null,
            ShowGraphicsAdvice = document.ShowGraphicsAdvice ?? true,
            ShowControlHints = document.ShowControlHints ?? true,
            HttpDiagnosticsEnabled = document.HttpDiagnosticsEnabled ?? true,
        };
    }

    /// <summary>
    /// Saves settings through a temporary sibling file before replacing the destination.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    internal void Save(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AtomicFile.Write(_filePath, stream => JsonSerializer.Serialize(
            stream,
            new GameSettingsDocument
            {
                MusicVolumePercent = Math.Clamp(
                    settings.MusicVolumePercent,
                    GameSettings.MinimumMusicVolumePercent,
                    GameSettings.MaximumMusicVolumePercent),
                SoundEffectsVolumePercent = Math.Clamp(
                    settings.SoundEffectsVolumePercent,
                    GameSettings.MinimumSoundEffectsVolumePercent,
                    GameSettings.MaximumSoundEffectsVolumePercent),
                AutosaveIntervalMinutes = GameSettings.NormalizeAutosaveIntervalMinutes(
                    settings.AutosaveIntervalMinutes),
                MapDragMode = settings.MapDragMode.ToString(),
                MinimapSize = settings.MinimapSize.ToString(),
                Language = settings.Language.ToString(),
                TerrainStyle = settings.TerrainStyle.ToString(),
                RenderScale = settings.RenderScale,
                FrameRateLimit = settings.FrameRateLimit,
                GraphicsQuality = settings.GraphicsQuality.ToString(),
                AutomaticGraphicsQuality = settings.AutomaticGraphicsQuality,
                RecommendedGraphicsQuality = settings.RecommendedGraphicsQuality?.ToString(),
                ShowGraphicsAdvice = settings.ShowGraphicsAdvice,
                ShowControlHints = settings.ShowControlHints,
                HttpDiagnosticsEnabled = settings.HttpDiagnosticsEnabled,
            },
            JsonOptions));
    }

    /// <summary>
    /// Represents the JSON settings document.
    /// </summary>
    private sealed class GameSettingsDocument
    {
        /// <summary>Gets or sets the background-music volume in percent.</summary>
        public int? MusicVolumePercent
        {
            get; set;
        }

        /// <summary>Gets or sets the sound-effect volume in percent.</summary>
        public int? SoundEffectsVolumePercent
        {
            get; set;
        }

        /// <summary>Gets or sets the autosave interval in minutes, or zero when it is off.</summary>
        public int? AutosaveIntervalMinutes
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the selected map-drag behavior.</summary>
        public string? MapDragMode
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the selected minimap size.</summary>
        public string? MinimapSize
        {
            get; set;
        }

        /// <summary>Gets or sets the shared text and voice language.</summary>
        public string? Language { get; set; }

        /// <summary>Fraction of each window dimension used for the world.</summary>
        public float? RenderScale { get; set; }

        /// <summary>Maximum frames per second, including zero for unlimited.</summary>
        public int? FrameRateLimit { get; set; }

        /// <summary>Gets or sets the selected graphics preset by name.</summary>
        public string? GraphicsQuality { get; set; }
        public bool? AutomaticGraphicsQuality { get; set; }
        public string? RecommendedGraphicsQuality { get; set; }
        public bool? ShowGraphicsAdvice { get; set; }

        /// <summary>Gets or sets the stable name of the selected terrain artwork.</summary>
        public string? TerrainStyle { get; set; }

        /// <summary>Gets or sets the local HTTP diagnostics switch; missing values default to enabled.</summary>
        public bool? ShowControlHints { get; set; }
        public bool? HttpDiagnosticsEnabled
        {
            get; set;
        }
    }
}
