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

using System.Collections.ObjectModel;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using GameRecordingLib;

namespace GameHeadlessApp;

/// <summary>
/// Contains the command-line options of the headless match runner.
/// </summary>
internal sealed class HeadlessCommandLineOptions
{
    /// <summary>The environment variable consulted when no installation directory is given.</summary>
    internal const string InstallationDirectoryVariable = "CCE_KKND2_DIR";

    /// <summary>The default match length before a run is reported as undecided.</summary>
    private const int DefaultMaximumTicks = GameRules.TicksPerSecond * 60 * 60;

    /// <summary>The default number of ticks between two progress reports.</summary>
    private const int DefaultReportIntervalTicks = GameRules.TicksPerSecond * 10;

    /// <summary>The participants used when the command line names none.</summary>
    private const string DefaultPlayerSpecification = "1:remnants:normal,2:ashborn:normal";

    /// <summary>Gets the command-line usage text.</summary>
    internal const string UsageText = """
        Usage: GameHeadlessApp [options]

        Runs one match without a user interface, as fast as the processor allows.

        Options:
          --help                     Show this help and exit.
          --list-maps                List the available multiplayer maps and exit.
          --list-ais                 List registered AI factories and configurations, then exit.
          --kknd2-dir <path>         The KKND2 installation directory. Defaults to the
                                     CCE_KKND2_DIR environment variable.
          --map <name>               The multiplayer map, for example MLTI_02.
                                     Defaults to the first available map.
          --players <spec>           Comma-separated slots as
                                     SLOT:FACTION:SKILL[:TEAM[:AI[:CONFIG]]].
                                     FACTION is remnants, ashborn, or mechanoids.
                                     SKILL is minimal, low, normal, high, extreme, or
                                     none for a passive slot. TEAM defaults to the slot.
                                     AI defaults to argon; CONFIG is factory-specific.
                                     Argon takes balanced (default), economy, defensive,
                                     aggressive, or priorities:D:A:E with the relative
                                     defense, attack, and economy priorities from 0 to 1.
                                     Attack sets the superiority Argon attacks with;
                                     attack beyond defense forms the army early and
                                     keeps one long-range tower; defense beyond attack
                                     adds a camp defender per approach and attacks
                                     with more units; economy beyond both adds an oil
                                     route, up to a third farther away.
                                     Default: 1:remnants:normal,2:ashborn:normal
          --neon-models <file>       Use a hash-pinned economy/strategy bundle for every
                                     Neon slot. Default Neon behavior is unchanged when
                                     omitted. Paths in the bundle are manifest-relative.
          --start-positions <spec>   Comma-separated zero-based assignments as SLOT:INDEX.
                                     Defaults to a seed-based deterministic shuffle.
          --seed <number>            The match seed. Defaults to a random seed, which is
                                     reported so that a run can be repeated.
          --max-ticks <number>       The tick limit of the run. Default: 72000 (60 minutes).
          --report-interval <ticks>  The ticks between two progress reports. Default: 200.
          --resources <number>       The starting resources of every player. Default: 5000.
          --tech-level <number>      The highest permitted technology level. Default: 5.
          --victory <mode>           deathmatch or allywin. Default: deathmatch.
          --oil <amount>             low, normal, high, or unlimited. Default: normal.
          --fog <mode>               off, explored, or lineofsight. Default: off.
          --disable-flow-fields      Use A* without group flow fields.
          --combat-balance <file>    Play with the armor and damage values of a combat
                                     balance file. Default: the default values.
          --write-combat-balance <file>
                                     Write the original armor and damage values as a
                                     complete combat balance file and exit.
          --resume-at <list>         Comma-separated ticks after which the match is saved
                                     with the save-game codec and continued from the save
                                     with new computer players, as loading a save does.
          --json                     Write one machine-readable result instead of progress.

        Recording and checks:
          --record <dir>             Record the match into a directory of JSON files: setup,
                                     terrain, time series, events, AI decisions, snapshots,
                                     and the result.
          --sample-interval <ticks>  The ticks between two recorded samples and determinism
                                     hashes. Default: 200 (10 seconds).
          --snapshot-ticks <list>    Comma-separated ticks with an additional full snapshot.
                                     The first and the last tick always get one.
          --verify-determinism       Play the match a second time and compare the state
                                     hashes at every sample; exit code 3 on a difference.

        Review:
          --review <dir>             Evaluate the review triggers of a recording and write
                                     review.json and review.md into it; no match is played.
          --thresholds <file>        Override trigger thresholds with a JSON file.
          --matrix <plan.json>       Play, record, and review every combination of a plan
                                     in parallel and write summary.json and summary.md;
                                     exit code 4 when a run fails.
        """;

    /// <summary>Gets whether command-line usage should be shown.</summary>
    internal bool ShowHelp
    {
        get; private init;
    }

    /// <summary>Gets whether the available map names should be listed.</summary>
    internal bool ListMaps
    {
        get; private init;
    }

    /// <summary>Gets whether registered AI factories and configurations should be listed.</summary>
    internal bool ListAis
    {
        get; private init;
    }

    /// <summary>Gets the KKND2 installation directory the maps are read from.</summary>
    internal string InstallationDirectory { get; private init; } = string.Empty;

    /// <summary>Gets the selected map name, or <see langword="null"/> for the first map.</summary>
    internal string? MapName
    {
        get; private init;
    }

    /// <summary>Gets the participating slots.</summary>
    internal IReadOnlyList<HeadlessPlayerSetup> Players { get; private init; } = [];

    /// <summary>Gets the optional manifest selecting frozen economic and strategic Neon weights.</summary>
    internal string? NeonModelsPath { get; private init; }

    /// <summary>Gets explicit zero-based start positions, or <see langword="null"/> to shuffle them.</summary>
    internal IReadOnlyDictionary<int, int>? StartPositionIndices
    {
        get; private init;
    }

    /// <summary>Gets the deterministic match seed.</summary>
    internal int RandomSeed
    {
        get; private init;
    }

    /// <summary>Gets the tick limit of the run.</summary>
    internal int MaximumTicks { get; private init; } = DefaultMaximumTicks;

    /// <summary>Gets the number of ticks between two progress reports.</summary>
    internal int ReportIntervalTicks { get; private init; } = DefaultReportIntervalTicks;

    /// <summary>Gets the starting resources of every player.</summary>
    internal int Resources { get; private init; } = HeadlessMatchSetup.DefaultResources;

    /// <summary>Gets the highest permitted technology level.</summary>
    internal int MaximumTechLevel { get; private init; } = HeadlessMatchSetup.DefaultMaximumTechLevel;

    /// <summary>Gets the rule that ends the match.</summary>
    internal MultiplayerVictoryMode VictoryMode { get; private init; } = MultiplayerVictoryMode.DeathMatch;

    /// <summary>Gets the oil-source content rule of the match.</summary>
    internal MultiplayerOilDeposits OilDeposits { get; private init; } = MultiplayerOilDeposits.Normal;

    /// <summary>Gets the visibility rule of the match.</summary>
    internal MultiplayerFogOfWarMode FogOfWarMode
    {
        get; private init;
    } =
        MultiplayerFogOfWarMode.Off;

    /// <summary>Gets whether eligible group moves use shared flow fields.</summary>
    internal bool FlowFieldsEnabled { get; private init; } = true;

    /// <summary>Gets whether the run writes one JSON result instead of human-readable progress.</summary>
    internal bool JsonOutput
    {
        get; private init;
    }

    /// <summary>Gets the directory that receives a recording, or <see langword="null"/> without recording.</summary>
    internal string? RecordDirectory
    {
        get; private init;
    }

    /// <summary>Gets the number of ticks between two recorded samples and determinism hashes.</summary>
    internal int SampleIntervalTicks { get; private init; } = MatchRecorderOptions.DefaultSampleIntervalTicks;

    /// <summary>Gets the ticks that receive an additional full snapshot.</summary>
    internal IReadOnlyList<int> SnapshotTicks { get; private init; } = [];

    /// <summary>Gets the ticks after which the match is saved and continued from the save.</summary>
    internal IReadOnlyList<int> ResumeTicks { get; private init; } = [];

    /// <summary>Gets whether the match is played twice to compare the state hashes.</summary>
    internal bool VerifyDeterminism
    {
        get; private init;
    }

    /// <summary>Gets the recording to review instead of playing a match, or <see langword="null"/>.</summary>
    internal string? ReviewDirectory
    {
        get; private init;
    }

    /// <summary>Gets the combat balance file of the match, or <see langword="null"/> for the default values.</summary>
    internal string? CombatBalancePath
    {
        get; private init;
    }

    /// <summary>Gets the file the default combat balance is written to, or <see langword="null"/>.</summary>
    internal string? WriteCombatBalancePath
    {
        get; private init;
    }

    /// <summary>Gets the file that overrides trigger thresholds, or <see langword="null"/> for the defaults.</summary>
    internal string? ThresholdsPath
    {
        get; private init;
    }

    /// <summary>Gets the matrix plan to run instead of a single match, or <see langword="null"/>.</summary>
    internal string? MatrixPlanPath
    {
        get; private init;
    }

    /// <summary>
    /// Parses the process command line.
    /// </summary>
    /// <param name="arguments">The process command-line arguments.</param>
    /// <returns>The effective options of this run.</returns>
    internal static HeadlessCommandLineOptions Parse(IEnumerable<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string[] values = arguments.ToArray();
        if (values.Contains("--help", StringComparer.Ordinal))
        {
            return new HeadlessCommandLineOptions { ShowHelp = true };
        }

        bool listMaps = false;
        bool listAis = false;
        string? installationDirectory = null;
        string? mapName = null;
        string playerSpecification = DefaultPlayerSpecification;
        string? startPositionSpecification = null;
        int? seed = null;
        int maximumTicks = DefaultMaximumTicks;
        int reportIntervalTicks = DefaultReportIntervalTicks;
        int resources = HeadlessMatchSetup.DefaultResources;
        int maximumTechLevel = HeadlessMatchSetup.DefaultMaximumTechLevel;
        MultiplayerVictoryMode victoryMode = MultiplayerVictoryMode.DeathMatch;
        MultiplayerOilDeposits oilDeposits = MultiplayerOilDeposits.Normal;
        MultiplayerFogOfWarMode fogOfWarMode = MultiplayerFogOfWarMode.Off;
        bool flowFieldsEnabled = true;
        string? combatBalancePath = null;
        string? writeCombatBalancePath = null;
        bool jsonOutput = false;
        string? recordDirectory = null;
        int sampleIntervalTicks = MatchRecorderOptions.DefaultSampleIntervalTicks;
        IReadOnlyList<int> snapshotTicks = [];
        IReadOnlyList<int> resumeTicks = [];
        bool verifyDeterminism = false;
        string? reviewDirectory = null;
        string? thresholdsPath = null;
        string? matrixPlanPath = null;
        string? neonModelsPath = null;

        for (int index = 0; index < values.Length; index++)
        {
            string argument = values[index];
            switch (argument)
            {
                case "--list-maps":
                    listMaps = true;
                    break;
                case "--list-ais":
                    listAis = true;
                    break;
                case "--disable-flow-fields":
                    flowFieldsEnabled = false;
                    break;
                case "--combat-balance":
                    combatBalancePath = ReadValue(values, ref index);
                    break;
                case "--write-combat-balance":
                    writeCombatBalancePath = ReadValue(values, ref index);
                    break;
                case "--json":
                    jsonOutput = true;
                    break;
                case "--kknd2-dir":
                    installationDirectory = ReadValue(values, ref index);
                    break;
                case "--map":
                    mapName = ReadValue(values, ref index);
                    break;
                case "--players":
                    playerSpecification = ReadValue(values, ref index);
                    break;
                case "--neon-models":
                    if (neonModelsPath is not null)
                    {
                        throw new ArgumentException("Specify --neon-models only once.");
                    }
                    neonModelsPath = ReadValue(values, ref index);
                    break;
                case "--start-positions":
                    startPositionSpecification = ReadValue(values, ref index);
                    break;
                case "--seed":
                    seed = ReadNumber(values, ref index);
                    break;
                case "--max-ticks":
                    maximumTicks = ReadPositiveNumber(values, ref index);
                    break;
                case "--report-interval":
                    reportIntervalTicks = ReadPositiveNumber(values, ref index);
                    break;
                case "--resources":
                    resources = ReadNonNegativeNumber(values, ref index);
                    break;
                case "--tech-level":
                    maximumTechLevel = ReadNumberInRange(values, ref index, 1, 5);
                    break;
                case "--victory":
                    victoryMode = ParseEnum<MultiplayerVictoryMode>(ReadValue(values, ref index));
                    break;
                case "--oil":
                    oilDeposits = ParseEnum<MultiplayerOilDeposits>(ReadValue(values, ref index));
                    break;
                case "--fog":
                    fogOfWarMode = ParseEnum<MultiplayerFogOfWarMode>(ReadValue(values, ref index));
                    break;
                case "--record":
                    recordDirectory = ReadValue(values, ref index);
                    break;
                case "--sample-interval":
                    sampleIntervalTicks = ReadPositiveNumber(values, ref index);
                    break;
                case "--snapshot-ticks":
                    snapshotTicks = ParseTicks(ReadValue(values, ref index));
                    break;
                case "--resume-at":
                    resumeTicks = ParseTicks(ReadValue(values, ref index));
                    break;
                case "--verify-determinism":
                    verifyDeterminism = true;
                    break;
                case "--review":
                    reviewDirectory = ReadValue(values, ref index);
                    break;
                case "--thresholds":
                    thresholdsPath = ReadValue(values, ref index);
                    break;
                case "--matrix":
                    matrixPlanPath = ReadValue(values, ref index);
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{argument}'.");
            }
        }

        IReadOnlyList<HeadlessPlayerSetup> players = ParsePlayers(playerSpecification);
        return new HeadlessCommandLineOptions
        {
            ListMaps = listMaps,
            ListAis = listAis,
            InstallationDirectory = listAis || reviewDirectory is not null || writeCombatBalancePath is not null
                ? string.Empty
                : ResolveInstallationDirectory(installationDirectory),
            MapName = mapName,
            Players = players,
            NeonModelsPath = neonModelsPath,
            StartPositionIndices = startPositionSpecification is null
                ? null
                : ParseStartPositions(startPositionSpecification, players),
            RandomSeed = seed ?? Random.Shared.Next(),
            MaximumTicks = maximumTicks,
            ReportIntervalTicks = reportIntervalTicks,
            Resources = resources,
            MaximumTechLevel = maximumTechLevel,
            VictoryMode = victoryMode,
            OilDeposits = oilDeposits,
            FogOfWarMode = fogOfWarMode,
            FlowFieldsEnabled = flowFieldsEnabled,
            CombatBalancePath = combatBalancePath,
            WriteCombatBalancePath = writeCombatBalancePath,
            JsonOutput = jsonOutput,
            RecordDirectory = recordDirectory,
            SampleIntervalTicks = sampleIntervalTicks,
            SnapshotTicks = snapshotTicks,
            ResumeTicks = resumeTicks,
            VerifyDeterminism = verifyDeterminism,
            ReviewDirectory = reviewDirectory,
            ThresholdsPath = thresholdsPath,
            MatrixPlanPath = matrixPlanPath,
        };
    }

    /// <summary>
    /// Resolves the installation directory from the command line or the environment.
    /// </summary>
    /// <param name="directory">The directory named on the command line, if any.</param>
    /// <returns>The directory the maps are read from.</returns>
    private static string ResolveInstallationDirectory(string? directory)
    {
        string? resolved = directory
            ?? Environment.GetEnvironmentVariable(InstallationDirectoryVariable);
        if (string.IsNullOrWhiteSpace(resolved))
        {
            throw new ArgumentException(
                "No KKND2 installation directory was given. Use --kknd2-dir or set " +
                $"{InstallationDirectoryVariable}.");
        }

        return resolved;
    }

    /// <summary>
    /// Parses the participant specification of the command line.
    /// </summary>
    /// <param name="specification">The comma-separated slot list.</param>
    /// <returns>The participating slots.</returns>
    internal static IReadOnlyList<HeadlessPlayerSetup> ParsePlayers(string specification)
    {
        string[] entries = specification.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (entries.Length == 0)
        {
            throw new ArgumentException("The participant specification is empty.");
        }

        return entries.Select(ParsePlayer).ToArray();
    }

    /// <summary>
    /// Parses one <c>SLOT:FACTION:SKILL[:TEAM[:AI[:CONFIG]]]</c> participant entry.
    /// </summary>
    /// <param name="entry">The participant entry.</param>
    /// <returns>The parsed slot setup.</returns>
    private static HeadlessPlayerSetup ParsePlayer(string entry)
    {
        string[] fields = entry.Split(':', 6, StringSplitOptions.TrimEntries);
        if (fields.Length is < 3 or > 6)
        {
            throw new ArgumentException(
                $"The participant '{entry}' must have the form " +
                "SLOT:FACTION:SKILL[:TEAM[:AI[:CONFIG]]].");
        }

        if (!int.TryParse(fields[0], out int playerId))
        {
            throw new ArgumentException($"The participant '{entry}' has no numeric slot.");
        }

        GameSpriteFaction faction = fields[1].ToUpperInvariant() switch
        {
            "REMNANTS" => GameSpriteFaction.Remnants,
            "ASHBORN" => GameSpriteFaction.Ashborn,
            "MECHANOIDS" => GameSpriteFaction.Mechanoids,
            _ => throw new ArgumentException(
                $"The participant '{entry}' names the unknown faction '{fields[1]}'."),
        };

        bool isPassive = string.Equals(fields[2], "none", StringComparison.OrdinalIgnoreCase);
        MultiplayerAiSkill skill = isPassive
            ? MultiplayerAiSkill.Normal
            : ParseEnum<MultiplayerAiSkill>(fields[2]);
        int teamId = playerId;
        if (fields.Length >= 4 && !int.TryParse(fields[3], out teamId))
        {
            throw new ArgumentException($"The participant '{entry}' has no numeric team.");
        }

        if (isPassive && fields.Length > 4)
        {
            throw new ArgumentException(
                $"The passive participant '{entry}' cannot select an AI factory.");
        }

        PlayerAiSelection? aiSelection = null;
        if (!isPassive)
        {
            string factoryId = fields.Length >= 5
                ? fields[4]
                : PlayerAiSelection.LegacyDefaultFactoryId;
            string? configurationId = fields.Length == 6 ? fields[5] : null;
            aiSelection = new PlayerAiSelection(factoryId, configurationId);
        }

        return new HeadlessPlayerSetup(
            playerId,
            faction,
            teamId,
            skill,
            aiSelection);
    }

    /// <summary>
    /// Parses explicit zero-based start-position assignments.
    /// </summary>
    /// <param name="specification">The comma-separated <c>SLOT:INDEX</c> assignments.</param>
    /// <param name="players">The participants every assignment must cover.</param>
    /// <returns>The start-position index keyed by player slot.</returns>
    internal static IReadOnlyDictionary<int, int> ParseStartPositions(
        string specification,
        IReadOnlyList<HeadlessPlayerSetup> players)
    {
        string[] entries = specification.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var assignments = new Dictionary<int, int>();
        var usedIndices = new HashSet<int>();
        foreach (string entry in entries)
        {
            string[] fields = entry.Split(':', StringSplitOptions.TrimEntries);
            if (fields.Length != 2 ||
                !int.TryParse(fields[0], out int playerId) ||
                !int.TryParse(fields[1], out int positionIndex) ||
                positionIndex < 0)
            {
                throw new ArgumentException(
                    $"The start-position assignment '{entry}' must have the form SLOT:INDEX " +
                    "with a non-negative index.");
            }

            if (!assignments.TryAdd(playerId, positionIndex))
            {
                throw new ArgumentException($"Player {playerId} has more than one start position.");
            }

            if (!usedIndices.Add(positionIndex))
            {
                throw new ArgumentException($"Start position {positionIndex} is assigned more than once.");
            }
        }

        int[] playerIds = players.Select(player => player.PlayerId).Order().ToArray();
        if (!assignments.Keys.Order().SequenceEqual(playerIds))
        {
            throw new ArgumentException(
                "The start-position assignments must cover every participating player exactly once.");
        }

        return new ReadOnlyDictionary<int, int>(assignments);
    }

    /// <summary>
    /// Parses a comma-separated list of non-negative ticks.
    /// </summary>
    /// <param name="specification">The tick list named on the command line.</param>
    /// <returns>The distinct ticks in ascending order.</returns>
    private static IReadOnlyList<int> ParseTicks(string specification)
    {
        var ticks = new SortedSet<int>();
        foreach (string entry in specification.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(entry, out int tick) || tick < 0)
            {
                throw new ArgumentException($"The tick '{entry}' must be a non-negative number.");
            }

            ticks.Add(tick);
        }

        return ticks.ToArray();
    }

    /// <summary>
    /// Parses one case-insensitive enumeration value.
    /// </summary>
    /// <typeparam name="T">The enumeration to parse.</typeparam>
    /// <param name="value">The value named on the command line.</param>
    /// <returns>The parsed enumeration value.</returns>
    private static T ParseEnum<T>(string value)
        where T : struct, Enum
    {
        if (!Enum.TryParse(value, ignoreCase: true, out T parsed) || !Enum.IsDefined(parsed))
        {
            throw new ArgumentException(
                $"'{value}' is not one of: {string.Join(", ", Enum.GetNames<T>()).ToLowerInvariant()}.");
        }

        return parsed;
    }

    /// <summary>
    /// Reads the value following an option.
    /// </summary>
    /// <param name="values">The complete argument list.</param>
    /// <param name="index">The index of the option, advanced to its value.</param>
    /// <returns>The option value.</returns>
    private static string ReadValue(string[] values, ref int index)
    {
        if (index + 1 >= values.Length)
        {
            throw new ArgumentException($"The option '{values[index]}' requires a value.");
        }

        return values[++index];
    }

    /// <summary>
    /// Reads a numeric value following an option.
    /// </summary>
    /// <param name="values">The complete argument list.</param>
    /// <param name="index">The index of the option, advanced to its value.</param>
    /// <returns>The parsed number.</returns>
    private static int ReadNumber(string[] values, ref int index)
    {
        string option = values[index];
        string value = ReadValue(values, ref index);
        if (!int.TryParse(value, out int number))
        {
            throw new ArgumentException($"The option '{option}' requires a number, not '{value}'.");
        }

        return number;
    }

    /// <summary>
    /// Reads a positive numeric value following an option.
    /// </summary>
    /// <param name="values">The complete argument list.</param>
    /// <param name="index">The index of the option, advanced to its value.</param>
    /// <returns>The parsed positive number.</returns>
    private static int ReadPositiveNumber(string[] values, ref int index)
    {
        string option = values[index];
        int number = ReadNumber(values, ref index);
        if (number <= 0)
        {
            throw new ArgumentException($"The option '{option}' requires a positive number.");
        }

        return number;
    }

    /// <summary>
    /// Reads a non-negative numeric value following an option.
    /// </summary>
    /// <param name="values">The complete argument list.</param>
    /// <param name="index">The index of the option, advanced to its value.</param>
    /// <returns>The parsed non-negative number.</returns>
    private static int ReadNonNegativeNumber(string[] values, ref int index)
    {
        string option = values[index];
        int number = ReadNumber(values, ref index);
        if (number < 0)
        {
            throw new ArgumentException($"The option '{option}' requires a non-negative number.");
        }

        return number;
    }

    /// <summary>
    /// Reads a numeric value inside an inclusive range.
    /// </summary>
    /// <param name="values">The complete argument list.</param>
    /// <param name="index">The index of the option, advanced to its value.</param>
    /// <param name="minimum">The inclusive minimum value.</param>
    /// <param name="maximum">The inclusive maximum value.</param>
    /// <returns>The parsed value inside the requested range.</returns>
    private static int ReadNumberInRange(
        string[] values,
        ref int index,
        int minimum,
        int maximum)
    {
        string option = values[index];
        int number = ReadNumber(values, ref index);
        if (number < minimum || number > maximum)
        {
            throw new ArgumentException(
                $"The option '{option}' requires a number from {minimum} through {maximum}.");
        }

        return number;
    }
}
