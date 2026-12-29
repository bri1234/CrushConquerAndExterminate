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

using System.Diagnostics;
using System.Text;
using GameCoreLib;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;

namespace GameHeadlessApp;

/// <summary>
/// Writes what a headless run is doing to the console.
/// </summary>
/// <remarks>
/// On an interactive terminal the progress line overwrites itself, so that a long run stays
/// readable. When the output is redirected into a file or a pipe every report becomes its own
/// line instead, because a carriage return would be useless there.
/// </remarks>
internal sealed class MatchProgressReporter
{
    private readonly bool _useInlineProgress = !Console.IsOutputRedirected;
    private readonly HashSet<int> _reportedEliminations = [];
    private readonly Stopwatch _stopwatch = new();
    private int _pendingProgressLength;
    private int _lastReportTick;
    private TimeSpan _lastReportElapsed;

    /// <summary>
    /// Writes the match configuration and starts measuring.
    /// </summary>
    /// <param name="mapName">The selected map name.</param>
    /// <param name="level">The imported level being played.</param>
    /// <param name="options">The options of this run.</param>
    internal void WriteMatchStart(
        string mapName,
        GameLevel level,
        HeadlessCommandLineOptions options)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(options);
        Console.WriteLine("Crush, Conquer and Exterminate - headless match");
        Console.WriteLine(
            $"  map          {mapName} ({level.Map.WidthInTiles}x{level.Map.HeightInTiles} tiles, " +
            $"{level.StartPositions.Count} start positions)");
        Console.WriteLine($"  seed         {options.RandomSeed}");
        Console.WriteLine($"  victory      {options.VictoryMode}");
        Console.WriteLine($"  oil          {options.OilDeposits}");
        Console.WriteLine($"  fog of war   {options.FogOfWarMode}");
        Console.WriteLine($"  resources    {options.Resources}");
        Console.WriteLine($"  tech level   {options.MaximumTechLevel}");
        Console.WriteLine($"  flow fields  {(options.FlowFieldsEnabled ? "enabled" : "disabled")}");
        Console.WriteLine($"  balance      {options.CombatBalancePath ?? "original"}");
        Console.WriteLine(
            $"  tick limit   {options.MaximumTicks} ({FormatGameTime(options.MaximumTicks)} game time)");
        foreach (HeadlessPlayerSetup player in options.Players)
        {
            Console.WriteLine(
                $"  player {player.PlayerId}     {player.Faction,-10} team {player.TeamId}  " +
                FormatComputerPlayer(player));
        }

        Console.WriteLine();
        _stopwatch.Restart();
    }

    /// <summary>Formats the implementation, optional configuration, and skill of one slot.</summary>
    /// <param name="player">The headless player setup to describe.</param>
    /// <returns>The computer-player description, or <c>passive</c> when none is selected.</returns>
    private static string FormatComputerPlayer(HeadlessPlayerSetup player)
    {
        if (player.AiSelection is not { } selection)
        {
            return "passive";
        }

        string configuration = selection.ConfigurationId is null
            ? string.Empty
            : $"/{selection.ConfigurationId}";
        return $"{selection.FactoryId}{configuration} / {player.Skill}";
    }

    /// <summary>
    /// Writes the current situation of a running match.
    /// </summary>
    /// <param name="match">The running match.</param>
    internal void WriteProgress(HeadlessMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        IReadOnlyList<MatchPlayerStatistics> statistics = MatchPlayerStatistics.Collect(match.State);
        ReportNewEliminations(statistics);

        TimeSpan elapsed = _stopwatch.Elapsed;
        int ticksSinceLastReport = match.CurrentTick - _lastReportTick;
        double secondsSinceLastReport = (elapsed - _lastReportElapsed).TotalSeconds;
        _lastReportTick = match.CurrentTick;
        _lastReportElapsed = elapsed;

        double ticksPerSecond = secondsSinceLastReport > 0
            ? ticksSinceLastReport / secondsSinceLastReport
            : 0;
        var line = new StringBuilder();
        line.Append(
            $"[ {FormatGameTime(match.CurrentTick)} | tick {match.CurrentTick,6} | " +
            $"{ticksPerSecond,7:F0} t/s | {ticksPerSecond / GameRules.TicksPerSecond,5:F0}x ]");
        foreach (MatchPlayerStatistics player in statistics)
        {
            line.Append($" P{player.PlayerId} {GetFactionTag(player.Faction)} ");
            line.Append(player.IsEliminated
                ? "out".PadRight(16)
                : $"{player.UnitCount,3}u {player.BuildingCount,2}b {player.Resources,6}$");
        }

        WriteProgressLine(line.ToString());
    }

    /// <summary>
    /// Writes the outcome and the final situation of a finished run.
    /// </summary>
    /// <param name="match">The finished match.</param>
    internal void WriteMatchResult(HeadlessMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        _stopwatch.Stop();
        IReadOnlyList<MatchPlayerStatistics> statistics = MatchPlayerStatistics.Collect(match.State);
        ReportNewEliminations(statistics);
        ClearProgressLine();

        double seconds = _stopwatch.Elapsed.TotalSeconds;
        double ticksPerSecond = seconds > 0 ? match.CurrentTick / seconds : 0;
        Console.WriteLine();
        string gameTime = FormatGameTime(match.CurrentTick);
        Console.WriteLine(match.IsComplete
            ? $"Match decided after {match.CurrentTick} ticks ({gameTime} game time)."
            : $"No decision within {match.CurrentTick} ticks ({gameTime} game time).");
        Console.WriteLine(
            $"Simulated in {seconds:F2} s wall clock: {ticksPerSecond:F0} ticks/s, " +
            $"{ticksPerSecond / GameRules.TicksPerSecond:F0}x real time.");

        if (match.IsComplete)
        {
            string winners = string.Join(
                ", ",
                match.State.Match.WinningPlayerIds.Select(playerId =>
                    $"player {playerId} ({statistics.Single(entry => entry.PlayerId == playerId).Faction})"));
            Console.WriteLine($"Winner: team {match.State.Match.WinningTeamId} - {winners}");
        }

        Console.WriteLine();
        Console.WriteLine(
            "  slot  faction     team  status      units  buildings  resources  kills  losses");
        foreach (MatchPlayerStatistics player in statistics)
        {
            Console.WriteLine(
                $"  {player.PlayerId,4}  {player.Faction,-10}  {player.TeamId,4}  " +
                $"{(player.IsEliminated ? "eliminated" : "alive"),-10}  {player.UnitCount,5}  " +
                $"{player.BuildingCount,9}  {player.Resources,9}  {player.Kills,5}  " +
                $"{player.Losses,6}");
        }
    }

    /// <summary>
    /// Writes one permanent line for every player eliminated since the previous report.
    /// </summary>
    /// <param name="statistics">The current per-player situation.</param>
    private void ReportNewEliminations(IReadOnlyList<MatchPlayerStatistics> statistics)
    {
        foreach (MatchPlayerStatistics player in statistics)
        {
            if (player.IsEliminated && _reportedEliminations.Add(player.PlayerId))
            {
                WriteEventLine(
                    $"Player {player.PlayerId} ({player.Faction}) has been eliminated.");
            }
        }
    }

    /// <summary>
    /// Writes one line that stays visible above the progress line.
    /// </summary>
    /// <param name="text">The line to write.</param>
    private void WriteEventLine(string text)
    {
        ClearProgressLine();
        Console.WriteLine(text);
    }

    /// <summary>
    /// Writes the progress line, overwriting the previous one on an interactive terminal.
    /// </summary>
    /// <param name="text">The progress line to write.</param>
    private void WriteProgressLine(string text)
    {
        if (!_useInlineProgress)
        {
            Console.WriteLine(text);
            return;
        }

        int width = GetLineWidth();
        string line = text.Length > width ? text[..width] : text.PadRight(_pendingProgressLength);
        _pendingProgressLength = line.Length;
        Console.Write('\r');
        Console.Write(line);
    }

    /// <summary>
    /// Removes an inline progress line before permanent output is written.
    /// </summary>
    private void ClearProgressLine()
    {
        if (!_useInlineProgress || _pendingProgressLength == 0)
        {
            return;
        }

        Console.Write('\r');
        Console.Write(new string(' ', _pendingProgressLength));
        Console.Write('\r');
        _pendingProgressLength = 0;
    }

    /// <summary>
    /// Gets the usable width of an interactive terminal line.
    /// </summary>
    /// <returns>The number of characters a progress line may use.</returns>
    private static int GetLineWidth()
    {
        try
        {
            return Math.Max(40, Console.WindowWidth - 1);
        }
        catch (Exception exception) when (
            exception is IOException or PlatformNotSupportedException)
        {
            // A terminal that does not report its size gets a conventional width.
            return 120;
        }
    }

    /// <summary>
    /// Converts a tick count into the match time it represents.
    /// </summary>
    /// <param name="ticks">The number of simulation ticks.</param>
    /// <returns>The match time as <c>mm:ss</c>, or <c>h:mm:ss</c> beyond an hour.</returns>
    private static string FormatGameTime(int ticks)
    {
        var time = TimeSpan.FromSeconds((double)ticks / GameRules.TicksPerSecond);
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:D2}:{time.Seconds:D2}"
            : $"{time.Minutes:D2}:{time.Seconds:D2}";
    }

    /// <summary>
    /// Gets the short console tag of one faction.
    /// </summary>
    /// <param name="faction">The faction to abbreviate.</param>
    /// <returns>The three-character faction tag.</returns>
    private static string GetFactionTag(GameSpriteFaction faction) => faction switch
    {
        GameSpriteFaction.Remnants => "REM",
        GameSpriteFaction.Ashborn => "ASH",
        GameSpriteFaction.Mechanoids => "MEC",
        _ => "???",
    };
}
