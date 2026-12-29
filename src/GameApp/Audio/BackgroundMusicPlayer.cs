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
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Media;

namespace GameApp.Audio;

/// <summary>
/// Loads and continuously plays the shuffled background-music playlist.
/// </summary>
internal sealed class BackgroundMusicPlayer : IDisposable
{
    private const string MusicContentDirectoryName = "music";

    private readonly ILogger<BackgroundMusicPlayer> _logger;
    private readonly List<Song> _songs;
    private readonly ShuffledPlaylist<Song>? _playlist;
    private bool _isPlaybackUnavailable;
    private bool _isDisposed;

    /// <summary>
    /// Creates a background-music player for already loaded songs.
    /// </summary>
    /// <param name="logger">The logger used for playback diagnostics.</param>
    /// <param name="songs">The songs loaded by the application's content manager.</param>
    private BackgroundMusicPlayer(
        ILogger<BackgroundMusicPlayer> logger,
        List<Song> songs)
    {
        _logger = logger;
        _songs = songs;
        _playlist = songs.Count == 0 ? null : new ShuffledPlaylist<Song>(songs);
    }

    /// <summary>Gets the number of loaded background-music tracks.</summary>
    internal int TrackCount => _songs.Count;

    /// <summary>
    /// Loads the numbered soundtrack from the game content.
    /// </summary>
    /// <param name="logger">The logger used for loading and playback diagnostics.</param>
    /// <param name="content">The content manager used to load compiled songs.</param>
    /// <returns>A player containing every successfully loaded song.</returns>
    internal static BackgroundMusicPlayer CreateDefault(
        ILogger<BackgroundMusicPlayer> logger,
        ContentManager content)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(content);
        // Older installations can still contain unrelated songs from previous releases.
        const int soundtrackSize = 9;
        var songs = new List<Song>(soundtrackSize);
        for (int number = 1; number <= soundtrackSize; number++)
        {
            string assetName = $"{MusicContentDirectoryName}/music{number}";
            try
            {
                songs.Add(content.Load<Song>(assetName));
            }
            catch (Exception exception) when (IsRecoverableAudioException(exception))
            {
                logger.LogWarning(exception, "Could not load background-music asset {MusicAsset}", assetName);
            }
        }

        logger.LogInformation("Background music: loaded tracks {TrackCount}", songs.Count);
        return new BackgroundMusicPlayer(logger, songs);
    }

    /// <summary>
    /// Sets background-music volume in percent.
    /// </summary>
    /// <param name="volumePercent">The volume between zero and one hundred percent.</param>
    internal void SetVolume(int volumePercent)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        int clampedVolume = Math.Clamp(
            volumePercent,
            GameSettings.MinimumMusicVolumePercent,
            GameSettings.MaximumMusicVolumePercent);
        try
        {
            MediaPlayer.Volume = clampedVolume / 100f;
        }
        catch (Exception exception) when (IsRecoverableAudioException(exception))
        {
            DisablePlayback(exception, "Could not set background-music volume");
        }
    }

    /// <summary>
    /// Pauses music outside gameplay and otherwise continues the shuffled playlist.
    /// </summary>
    /// <param name="isPlaybackEnabled">Whether the current application screen permits music.</param>
    internal void Update(bool isPlaybackEnabled)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_isPlaybackUnavailable || _playlist is null)
        {
            return;
        }

        try
        {
            MediaState state = MediaPlayer.State;
            if (!isPlaybackEnabled)
            {
                if (state == MediaState.Playing)
                {
                    MediaPlayer.Pause();
                    _logger.LogInformation("Paused background music outside gameplay");
                }

                return;
            }

            if (state == MediaState.Paused)
            {
                MediaPlayer.Resume();
                _logger.LogInformation("Resumed background music for gameplay");
                return;
            }

            if (state != MediaState.Stopped)
            {
                return;
            }

            for (int attempt = 0; attempt < _playlist.Count; attempt++)
            {
                Song song = _playlist.Next();
                try
                {
                    MediaPlayer.IsRepeating = false;
                    MediaPlayer.Play(song);
                    _logger.LogInformation("Playing background-music track {TrackName}", song.Name);
                    return;
                }
                catch (Exception exception) when (IsRecoverableAudioException(exception))
                {
                    _logger.LogWarning(
                        exception,
                        "Could not play background-music track {TrackName}",
                        song.Name);
                }
            }

            _isPlaybackUnavailable = true;
            _logger.LogWarning("Background-music playback was disabled because no track could be played");
        }
        catch (Exception exception) when (IsRecoverableAudioException(exception))
        {
            DisablePlayback(exception, "Background-music playback is unavailable");
        }
    }

    /// <summary>
    /// Stops playback and releases all loaded songs.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        try
        {
            MediaPlayer.Stop();
        }
        catch (Exception exception) when (IsRecoverableAudioException(exception))
        {
            _logger.LogDebug(exception, "Could not stop background-music playback during shutdown");
        }

        _isDisposed = true;
    }

    /// <summary>
    /// Disables playback after a recoverable media error.
    /// </summary>
    /// <param name="exception">The media error.</param>
    /// <param name="reason">The failing operation recorded as a log property.</param>
    private void DisablePlayback(Exception exception, string reason)
    {
        _isPlaybackUnavailable = true;
        _logger.LogWarning(exception, "Background music was disabled: {Reason}", reason);
    }

    /// <summary>
    /// Determines whether an audio failure can be handled by disabling optional music.
    /// </summary>
    /// <param name="exception">The raised exception.</param>
    /// <returns>Whether the failure is recoverable.</returns>
    private static bool IsRecoverableAudioException(Exception exception) =>
        exception is ArgumentException or IOException or InvalidOperationException or
            NotSupportedException or UnauthorizedAccessException or ContentLoadException;
}
