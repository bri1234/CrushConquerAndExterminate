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

using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.LevelFiles;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;

namespace GameCoreLib.Headless;

/// <summary>
/// Runs one match without a user interface, a clock, or a network connection.
/// </summary>
/// <remarks>
/// <para>
/// This is the match host of a headless run. It advances the same pipeline the networked host
/// advances in <c>LockstepMatchController</c>: the computer players decide first, and their
/// commands enter the tick they were collected for. Nothing here paces the simulation, so a
/// caller decides how fast ticks are applied - unthrottled for training and batch runs, or
/// spread over wall-clock time when a run should be watched.
/// </para>
/// <para>
/// One instance owns one match and is not thread-safe. Separate instances share nothing beyond
/// the read-only definition catalogs, so independent matches can run in parallel.
/// </para>
/// </remarks>
public sealed class HeadlessMatch
{
    private readonly HeadlessMatchSetup _setup;
    private readonly List<HeadlessAiFailure> _aiFailures;
    private readonly List<GameCommand> _pendingCommands = [];
    private readonly IMatchObserver? _observer;

    /// <summary>The players disabled by the directors replaced in earlier resumes.</summary>
    private readonly HashSet<int> _disabledBeforeResume = [];
    private AiDirector? _aiDirector;

    /// <summary>Gets the deterministic state this match advances.</summary>
    /// <remarks>A resume replaces it with the state read back from the save.</remarks>
    public LockstepGameState State
    {
        get; private set;
    }

    /// <summary>Gets the most recently completed simulation tick.</summary>
    public int CurrentTick => State.CurrentTick;

    /// <summary>Gets whether the victory condition has been reached.</summary>
    public bool IsComplete => State.Match.IsComplete;

    /// <summary>Gets everything a rerun of this match needs.</summary>
    public HeadlessMatchMetadata Metadata
    {
        get;
    }

    /// <summary>Gets the hosted bot instances for optional diagnostics between synchronous ticks.</summary>
    /// <remarks>A resume replaces them with new instances.</remarks>
    public IReadOnlyList<IPlayerAi> ComputerPlayers
    {
        get; private set;
    }

    /// <summary>Gets the start position assigned to every player slot.</summary>
    public IReadOnlyDictionary<int, StartPosition> StartPositions
    {
        get;
    }

    /// <summary>
    /// Creates a headless match from its setup.
    /// </summary>
    /// <param name="setup">The setup the match was created from, which a resume creates its players from.</param>
    /// <param name="state">The configured state with every starting force in place.</param>
    /// <param name="aiDirector">The computer players, or <see langword="null"/> when none exist.</param>
    /// <param name="aiFailures">The match-owned list receiving contained AI failures.</param>
    /// <param name="metadata">The immutable reproduction data for the match.</param>
    /// <param name="computerPlayers">The hosted bots, exposed without a mutable collection.</param>
    /// <param name="startPositions">The start position of every player slot.</param>
    /// <param name="observer">The optional observer notified after every tick.</param>
    private HeadlessMatch(
        HeadlessMatchSetup setup,
        LockstepGameState state,
        AiDirector? aiDirector,
        List<HeadlessAiFailure> aiFailures,
        HeadlessMatchMetadata metadata,
        IPlayerAi[] computerPlayers,
        IReadOnlyDictionary<int, StartPosition> startPositions,
        IMatchObserver? observer)
    {
        _setup = setup;
        State = state;
        _aiDirector = aiDirector;
        _aiFailures = aiFailures;
        Metadata = metadata;
        ComputerPlayers = Array.AsReadOnly(computerPlayers);
        StartPositions = startPositions;
        _observer = observer;
    }

    /// <summary>
    /// Creates a match that is ready for its first tick.
    /// </summary>
    /// <param name="setup">The level, participants, and rules of the match.</param>
    /// <param name="observer">
    /// An optional observer, such as a recorder. It cannot change the match, so the state hash is
    /// the same with and without it.
    /// </param>
    /// <returns>The prepared match.</returns>
    public static HeadlessMatch Create(HeadlessMatchSetup setup, IMatchObserver? observer = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        IReadOnlyDictionary<int, int> startPositionIndices = setup.ResolveStartPositionIndices();
        IReadOnlyDictionary<int, StartPosition> startPositions =
            setup.ResolveStartPositions(startPositionIndices);
        PlayerProductionState[] players = setup.Players
            .Select(player => PlayerAiCatalog.CreateProductionState(
                player.PlayerId,
                player.Faction,
                setup.Resources,
                setup.MaximumTechLevel,
                player.AiSelection,
                player.Skill))
            .ToArray();

        LockstepGameState state = LockstepGameState.CreateInitialState(
            players,
            setup.RandomSeed,
            setup.BuildingSpeedMultiplier,
            debugMode: false,
            setup.FlowFieldsEnabled,
            setup.FogOfWarMode);
        state.ConfigureCombatBalance(setup.CombatBalance);
        state.EventSink = observer?.SimulationEvents;
        state.ConfigureMatch(
            setup.Players.ToDictionary(player => player.PlayerId, player => player.TeamId),
            setup.VictoryMode);
        state.AttachGameplayMap(CloneMap(setup.Level.Map), startPositions, setup.OilDeposits);
        foreach (var source in state.Map.Entities.OfType<OilPatch>())
        {
            if (setup.InitialOilContents.TryGetValue(source.Id, out int content))
            {
                source.RestoreOilState(content, isOilUnlimited: false);
            }
        }
        state.ReplaceStartingForces(setup.StartingForce, startPositions);

        IPlayerAi[] computerPlayers = CreateComputerPlayers(setup, startPositions);
        var aiFailures = new List<HeadlessAiFailure>();
        AiDirector? aiDirector = CreateDirector(computerPlayers, aiFailures, observer);
        aiDirector?.Prepare(state);
        var match = new HeadlessMatch(
            setup,
            state,
            aiDirector,
            aiFailures,
            setup.CreateMetadata(startPositionIndices),
            computerPlayers,
            startPositions,
            observer);
        observer?.OnStarted(match);
        return match;
    }

    /// <summary>
    /// Describes the current situation as an immutable result.
    /// </summary>
    /// <remarks>
    /// The outcome stays <see cref="HeadlessMatchOutcome.Undecided"/> until the victory condition
    /// decides the match; when a caller stops earlier, that is what its own limit means. Nothing
    /// in the result reads the match afterwards, so a training tool can keep the result and drop
    /// the match.
    /// </remarks>
    /// <returns>The outcome, statistics, state hash, and reproduction metadata.</returns>
    public HeadlessMatchResult CreateResult() =>
        new(
            IsComplete ? HeadlessMatchOutcome.Decided : HeadlessMatchOutcome.Undecided,
            CurrentTick,
            State.Match.WinningTeamId,
            Array.AsReadOnly(State.Match.WinningPlayerIds.ToArray()),
            GameStateHasher.Compute(State),
            Metadata,
            MatchPlayerStatistics.Collect(State),
            Array.AsReadOnly(_aiFailures.ToArray()),
            Array.AsReadOnly((_aiDirector is null
                ? Enumerable.Empty<int>()
                : _aiDirector.DisabledPlayerIds).Union(_disabledBeforeResume).Order().ToArray()));

    /// <summary>
    /// Lets the computer players decide and advances exactly one simulation tick.
    /// </summary>
    public void AdvanceTick()
    {
        if (IsComplete)
        {
            throw new InvalidOperationException("A decided match cannot advance further.");
        }

        int tick = checked(CurrentTick + 1);
        _aiDirector?.Advance(State, tick, QueueCommand);
        GameCommand[] commands = _pendingCommands
            .OrderBy(command => command.PlayerId)
            .ThenBy(command => command.Sequence)
            .ToArray();
        _pendingCommands.Clear();
        State.ApplyTick(tick, commands);
        _observer?.OnTickApplied(this, commands);
        if (_setup.ResumeTicks.Contains(tick) && !IsComplete)
        {
            ResumeFromSave();
        }
    }

    /// <summary>
    /// Saves the match as a save game holds it and continues from the save, as the user interface does.
    /// </summary>
    /// <remarks>
    /// The state goes through the save-game codec and comes back onto a fresh copy of the level's terrain, and new
    /// computer players restore their explicit host-only save state before preparation. Other implementations
    /// reconstruct from current observations. The observer keeps
    /// watching the same match and is not started again.
    /// </remarks>
    private void ResumeFromSave() =>
        Restore(GameStateSnapshotCodec.Serialize(State), _aiDirector?.SavePlayerStates());

    /// <summary>Captures a reusable fork at a healthy tick boundary. Each call creates independent players and state.</summary>
    public Func<IMatchObserver?, HeadlessMatch> CaptureFork()
    {
        if (IsComplete || _aiFailures.Count != 0 || _pendingCommands.Count != 0 ||
            ComputerPlayers.Any(player => player is not IPersistentPlayerAi))
            throw new InvalidOperationException("Forks require a running match with healthy persistent controllers.");

        byte[] snapshot = GameStateSnapshotCodec.Serialize(State);
        var players = _aiDirector?.SavePlayerStates();
        return observer =>
        {
            var match = new HeadlessMatch(_setup, State, null, [], Metadata, [], StartPositions, observer);
            match.Restore(snapshot, players);
            observer?.OnStarted(match);
            return match;
        };
    }

    /// <summary>Reconstructs the terrain and resumes the saved controllers before their next decision.</summary>
    private void Restore(byte[] snapshot, IReadOnlyDictionary<int, string>? aiStates)
    {
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(snapshot);
        restored.EventSink = _observer?.SimulationEvents;
        restored.AttachGameplayTerrain(CloneMap(_setup.Level.Map));
        State = restored;

        if (_aiDirector is not null)
        {
            _disabledBeforeResume.UnionWith(_aiDirector.DisabledPlayerIds);
        }

        IPlayerAi[] computerPlayers = CreateComputerPlayers(_setup, StartPositions);
        ComputerPlayers = Array.AsReadOnly(computerPlayers);
        _aiDirector = CreateDirector(computerPlayers, _aiFailures, _observer);
        if (aiStates is not null) _aiDirector?.RestorePlayerStates(aiStates);
        _aiDirector?.Prepare(State);
    }

    /// <summary>Creates a new instance of every computer player of a setup.</summary>
    /// <param name="setup">The setup naming the players.</param>
    /// <param name="startPositions">The start position of every player slot.</param>
    /// <returns>The computer players in slot order.</returns>
    private static IPlayerAi[] CreateComputerPlayers(HeadlessMatchSetup setup,
        IReadOnlyDictionary<int, StartPosition> startPositions) =>
        setup.Players
            .Where(player => player.IsComputerControlled)
            .Select(player => PlayerAiCatalog.Create(
                player.AiSelection!,
                new AiPlayerSetup(
                    player.PlayerId,
                    player.Faction,
                    player.Skill,
                    startPositions[player.PlayerId],
                    AiSeed.Create(setup.RandomSeed, player.PlayerId),
                    startPositions)))
            .ToArray();

    /// <summary>Creates the director of the computer players, which reports contained failures to a list.</summary>
    /// <param name="computerPlayers">The computer players.</param>
    /// <param name="aiFailures">The match-owned list receiving contained AI failures.</param>
    /// <param name="observer">The optional observer receiving the AI diagnostics.</param>
    /// <returns>The director, or <see langword="null"/> without computer players.</returns>
    private static AiDirector? CreateDirector(IPlayerAi[] computerPlayers, List<HeadlessAiFailure> aiFailures,
        IMatchObserver? observer) =>
        computerPlayers.Length == 0
            ? null
            : new AiDirector(computerPlayers, failure => aiFailures.Add(new HeadlessAiFailure(
                failure.PlayerId,
                failure.Tick,
                failure.Exception.GetType().FullName ?? failure.Exception.GetType().Name,
                failure.Exception.Message,
                failure.ConsecutiveFailureCount,
                failure.IsDisabled)),
                observer?.AiDiagnostics);

    /// <summary>
    /// Creates an independent gameplay map from an immutable level template.
    /// </summary>
    /// <param name="source">The map template to copy.</param>
    /// <returns>A deep copy whose tiles and entities belong only to one match.</returns>
    private static GameMap CloneMap(GameMap source)
    {
        var clone = new GameMap(source.WidthInTiles, source.HeightInTiles);
        for (int row = 0; row < source.HeightInTiles; row++)
        {
            for (int column = 0; column < source.WidthInTiles; column++)
            {
                clone.Tiles[column, row] = source.Tiles[column, row];
            }
        }

        foreach (GameEntity entity in source.Entities)
        {
            clone.AddEntity(GameLevelArchiveData.CreateEntity(
                GameLevelArchiveData.CreateEntityDocument(entity)));
        }

        return clone;
    }

    /// <summary>
    /// Adds one computer-player command to the tick being collected.
    /// </summary>
    /// <param name="command">The already validated computer-player command.</param>
    /// <returns>Whether the command fit into the authoritative tick.</returns>
    /// <remarks>
    /// Validity is checked twice on purpose, exactly as on the networked host: once by the
    /// issuing computer player, and once more inside the tick, where an earlier command of the
    /// same tick may have invalidated a later one.
    /// </remarks>
    private bool QueueCommand(GameCommand command)
    {
        if (_pendingCommands.Count >= GameRules.MaximumCommandsPerTick)
        {
            return false;
        }

        _pendingCommands.Add(command);
        return true;
    }
}
