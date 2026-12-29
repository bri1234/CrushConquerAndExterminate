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
using GameApp.Networking;
using Microsoft.Extensions.Logging;

namespace GameApp.Saves;

/// <summary>Coordinates manual saves and autosaves, including scheduling, labels, storage, and feedback.</summary>
internal sealed class MatchSaveController
{
    private readonly AutosaveScheduler _autosaveScheduler = new();
    private readonly GameSaveStore _saveStore;
    private readonly ILogger _logger;
    private Func<int> _autosaveIntervalMinutes = static () => 0;
    private Action<string>? _reportSaveResult;

    /// <summary>Connects saving to the application's save directory and diagnostics.</summary>
    internal MatchSaveController(GameSaveStore saveStore, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(saveStore);
        ArgumentNullException.ThrowIfNull(logger);
        _saveStore = saveStore;
        _logger = logger;
    }

    /// <summary>Gets the store shared with the save-game list.</summary>
    internal GameSaveStore Store => _saveStore;

    /// <summary>Ends the autosave schedule so the next match starts its own interval.</summary>
    internal void Stop() => _autosaveScheduler.Stop();

    /// <summary>
    /// Connects the autosave to the configured interval and to the player-facing status line.
    /// </summary>
    /// <param name="intervalMinutes">Reads the currently configured interval in minutes.</param>
    /// <param name="reportSaveResult">Shows the outcome of a save to the player.</param>
    /// <remarks>
    /// The interval is read on every check rather than captured, so changing it in the settings
    /// takes effect on the running match instead of on the next one.
    /// </remarks>
    internal void ConfigureAutosave(Func<int> intervalMinutes, Action<string> reportSaveResult)
    {
        ArgumentNullException.ThrowIfNull(intervalMinutes);
        ArgumentNullException.ThrowIfNull(reportSaveResult);
        _autosaveIntervalMinutes = intervalMinutes;
        _reportSaveResult = reportSaveResult;
    }

    /// <summary>
    /// Writes an automatic save when the configured interval has elapsed.
    /// </summary>
    /// <param name="activeSession">The current session, or null when no match is running.</param>
    /// <remarks>
    /// A failed save never interrupts the match. Losing an autosave costs the player one
    /// interval; ending their game over it would cost them everything the save was meant to
    /// protect.
    /// </remarks>
    internal void UpdateAutosave(MultiplayerSession? activeSession)
    {
        if (activeSession is not { IsHost: true, Phase: MultiplayerSessionPhase.Playing } session ||
            session.State is null)
        {
            return;
        }

        // A match that just began, however it began, starts its first interval here. Counting
        // from the current tick also covers a resumed save, which starts mid-match and must not
        // write another save immediately.
        if (!_autosaveScheduler.IsRunning)
        {
            _autosaveScheduler.Reset(session.State.CurrentTick);
            return;
        }

        if (!_autosaveScheduler.TryTakeDueSave(
                session.State.CurrentTick,
                _autosaveIntervalMinutes()))
        {
            return;
        }

        try
        {
            string path = _saveStore.Write(session.CreateSave(
                GameSaveKind.Autosave,
                CreateAutosaveLabel(session)));
            // An autosave happens on its own, so it stays out of the player's way and is only
            // written to the log. A failed one still speaks up: that one costs them something.
            _logger.LogInformation("Wrote the autosave {SaveGamePath}", path);
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not write the autosave");
            _reportSaveResult?.Invoke(GameText.Format("Autosave failed: {0}", exception.Message));
        }
    }

    /// <summary>
    /// Writes a save game the player asked for, named after the match it holds.
    /// </summary>
    /// <param name="activeSession">The session whose current state should be saved.</param>
    /// <returns>Whether the save was written.</returns>
    internal bool SaveMatch(MultiplayerSession? activeSession) =>
        activeSession is { Phase: MultiplayerSessionPhase.Playing } session
            ? SaveMatch(activeSession, CreateManualLabel(session.MatchOptions.MapSelection, DateTimeOffset.Now))
            : SaveMatch(activeSession, GameText.Get("Saved game"));

    /// <summary>
    /// Writes a save game the player asked for.
    /// </summary>
    /// <param name="activeSession">The session whose current state should be saved.</param>
    /// <param name="label">The player-facing name of the save.</param>
    /// <returns>Whether the save was written.</returns>
    internal bool SaveMatch(MultiplayerSession? activeSession, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (activeSession is not { IsHost: true, Phase: MultiplayerSessionPhase.Playing } session)
        {
            _reportSaveResult?.Invoke(GameText.Get("Only the hosting player can save a running match"));
            return false;
        }

        try
        {
            string path = _saveStore.Write(session.CreateSave(GameSaveKind.Manual, label));
            _logger.LogInformation("Wrote the save game {SaveGamePath}", path);
            _reportSaveResult?.Invoke(GameText.Format("Saved as \"{0}\"", label));
            return true;
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not write the save game");
            _reportSaveResult?.Invoke(GameText.Format("Saving failed: {0}", exception.Message));
            return false;
        }
    }

    /// <summary>
    /// Builds the label an automatic save is listed under.
    /// </summary>
    /// <param name="session">The running session.</param>
    /// <returns>The generated label.</returns>
    /// <remarks>
    /// An automatic save is named by how far the match had progressed. The player did not
    /// choose the moment, so the match time is what tells two autosaves apart.
    /// </remarks>
    private static string CreateAutosaveLabel(MultiplayerSession session)
    {
        var elapsed = TimeSpan.FromSeconds(
            (double)(session.State?.CurrentTick ?? 0) / GameCoreLib.GameRules.TicksPerSecond);
        return $"{session.MatchOptions.MapSelection} {elapsed:hh\\:mm\\:ss}";
    }

    /// <summary>
    /// Builds the label a save the player asked for is listed under.
    /// </summary>
    /// <param name="mapSelection">The map the match is played on.</param>
    /// <param name="localTime">The local time the player saved at.</param>
    /// <returns>The generated label.</returns>
    /// <remarks>
    /// A save the player made is remembered by when they made it, not by how long the match had
    /// been running: they know that they saved before the assault, and they know roughly what
    /// time of day that was.
    /// </remarks>
    internal static string CreateManualLabel(string mapSelection, DateTimeOffset localTime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapSelection);
        return string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "{0} {1:HH:mm:ss}",
            mapSelection,
            localTime);
    }

}
