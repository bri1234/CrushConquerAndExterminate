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
using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.Saves;
using GameCoreLib.Combat;
using GameCoreLib.Render;
using GameApp.UI;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Navigation;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application;

/// <summary>
/// Owns the session lifecycle together with the connection and lobby screens.
/// </summary>
internal sealed class MultiplayerFlowController : IDisposable
{
    private const string DefaultSinglePlayerName = "Player";

    private readonly IMultiplayerFlowHost _host;
    private readonly ILogger _logger;
    private readonly ILogger<MultiplayerSession> _sessionLogger;
    private readonly bool _debugMode;
    private readonly bool _flowFieldsEnabled;
    private readonly MultiplayerSetupState _setup = new();
    private readonly MatchSaveController _saves;
    private readonly MultiplayerLobbyStore _lobbyStore;
    private readonly MultiplayerLobbyStore _singlePlayerLobbyStore;
    private bool _canRememberLobby;
    private string _resumeSummary = string.Empty;
    private MultiplayerConnectionUi? _connectionUi;
    private MultiplayerSetupRenderer? _setupRenderer;
    private MultiplayerJoinRenderer? _joinRenderer;
    private MultiplayerLobbyRenderer? _lobbyRenderer;
    private GraphicsDevice? _graphicsDevice;
    private LanGameDiscovery? _lanDiscovery;
    private int _lanDiscoveryPort;
    private string? _lastDiscoveryStatus;

    /// <summary>Gets the active session, or <see langword="null"/> outside a match.</summary>
    internal MultiplayerSession? Session
    {
        get; private set;
    }

    /// <summary>Gets the loaded multiplayer maps of the active session.</summary>
    internal MultiplayerMapCatalog? Maps
    {
        get; private set;
    }

    /// <summary>Gets the editable connection state of the setup screen.</summary>
    internal MultiplayerSetupState Setup => _setup;

    /// <summary>
    /// Creates the multiplayer flow controller.
    /// </summary>
    /// <param name="host">The application services this flow depends on.</param>
    /// <param name="loggerFactory">The factory used to create component loggers.</param>
    /// <param name="logger">The logger of the hosting application.</param>
    /// <param name="debugMode">Whether debug gameplay features are enabled.</param>
    /// <param name="flowFieldsEnabled">Whether hosted matches use group flow fields.</param>
    internal MultiplayerFlowController(
        IMultiplayerFlowHost host,
        ILoggerFactory loggerFactory,
        ILogger logger,
        bool debugMode,
        bool flowFieldsEnabled)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(logger);
        _host = host;
        _logger = logger;
        _sessionLogger = loggerFactory.CreateLogger<MultiplayerSession>();
        _debugMode = debugMode;
        _flowFieldsEnabled = flowFieldsEnabled;
        _saves = new MatchSaveController(GameSaveStore.CreateDefault(), logger);
        _lobbyStore = MultiplayerLobbyStore.CreateDefault();
        _singlePlayerLobbyStore = MultiplayerLobbyStore.CreateDefaultSinglePlayer();
    }

    /// <summary>Gets the store holding this user's save games.</summary>
    internal GameSaveStore SaveStore => _saves.Store;

    /// <summary>Connects current autosave settings and save feedback to the save controller.</summary>
    internal void ConfigureAutosave(Func<int> intervalMinutes, Action<string> reportSaveResult) =>
        _saves.ConfigureAutosave(intervalMinutes, reportSaveResult);

    /// <summary>
    /// Creates the connection and lobby graphics after the graphics device became available.
    /// </summary>
    /// <param name="graphicsDevice">The device the screen textures are created on.</param>
    /// <param name="content">The content manager used to load shared backgrounds.</param>
    /// <param name="settings">Applied visual preferences for the lobby preview.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice, ContentManager content, GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _graphicsDevice = graphicsDevice;
        _connectionUi = new MultiplayerConnectionUi(graphicsDevice, content);
        _setupRenderer = new MultiplayerSetupRenderer(_connectionUi);
        _joinRenderer = new MultiplayerJoinRenderer(_connectionUi);
        _lobbyRenderer = new MultiplayerLobbyRenderer(graphicsDevice, content, settings);
    }

    /// <summary>
    /// Advances the session's network and simulation state.
    /// </summary>
    /// <param name="elapsed">The elapsed frame time.</param>
    internal void Update(TimeSpan elapsed)
    {
        UpdateLanDiscovery(elapsed);
        Session?.Update(elapsed);
        _saves.UpdateAutosave(Session);
    }

    /// <summary>Writes a manually requested save with its default label.</summary>
    internal bool SaveMatch() => _saves.SaveMatch(Session);

    /// <summary>Writes a manually requested save with the supplied label.</summary>
    internal bool SaveMatch(string label) => _saves.SaveMatch(Session, label);

    /// <summary>
    /// Resumes a save game as a new host session and enters the match screen.
    /// </summary>
    /// <param name="document">The save game to resume.</param>
    /// <remarks>
    /// Resuming always makes this peer the host, because only a host owns the simulation. A
    /// human opponent recorded in the save joins the running match afterwards and receives the
    /// restored state as their initial snapshot, the same way a normal match start works. A save
    /// without such a person has nobody to wait for, so it resumes without a network endpoint and
    /// does not depend on the port being free.
    /// </remarks>
    internal void LoadMatch(GameSaveDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        try
        {
            Stop();
            string playerName = ResolveLocalPlayerName(document);
            Session = document.Header.HasRemoteParticipant
                ? CreateHostSession(MultiplayerSession.DefaultPort, playerName)
                : CreateLocalSession(playerName);
            RenderableLevel level = Maps!.FindMap(document.Header.MapSelection)
                ?? throw new InvalidOperationException(
                    $"The save game needs the map '{document.Header.MapSelection}', which is not available.");
            MultiplayerMapRules.ApplyTechBunkerRule(
                level.Level,
                document.Header.MatchOptions.BunkersEnabled);
            Session.LoadSave(document, level.Level);

            // The lobby now belongs to the save, not to this machine. Remembering it would
            // replace the configuration the player last chose with the roster of a match they
            // only continued.
            _canRememberLobby = false;
            _resumeSummary = CreateResumeSummary(document.Header);
            _host.Navigate(ApplicationScreen.ResumeLobby);
        }
        catch
        {
            Stop();
            throw;
        }
    }

    /// <summary>
    /// Continues a restored match once every expected participant is present.
    /// </summary>
    internal void ContinueResumedMatch()
    {
        if (Session is not { IsResumePending: true } session || session.IsWaitingForResumingClient)
        {
            return;
        }

        session.StartResumedMatch();
        _host.EnterMultiplayerGame();
    }

    /// <summary>
    /// Builds the read-only description the resume screen renders.
    /// </summary>
    /// <returns>The current state of the restored match.</returns>
    internal ResumeLobbyView CreateResumeLobbyView()
    {
        if (Session is not { IsResumePending: true } session)
        {
            return new ResumeLobbyView(_resumeSummary, "No saved match is waiting", [], false);
        }

        var participants = new List<ResumeLobbyParticipant>();
        foreach (MultiplayerLobbyPlayer player in session.LobbyPlayers
            .Where(player => player.PlayerType != MultiplayerLobbyPlayerType.Empty))
        {
            bool isHost = player.SlotId == session.HostSlot;
            bool isPending = player.PlayerType == MultiplayerLobbyPlayerType.Human &&
                !isHost &&
                !player.IsConnected;
            participants.Add(new ResumeLobbyParticipant(
                $"{player.SlotId}  {player.PlayerName}  ({GameText.Get(player.Faction.ToString())})",
                player.PlayerType == MultiplayerLobbyPlayerType.Ai
                    ? "COMPUTER"
                    : isHost
                        ? "YOU"
                        : isPending ? "WAITING" : "CONNECTED",
                isPending));
        }

        bool canContinue = !session.IsWaitingForResumingClient;
        return new ResumeLobbyView(
            _resumeSummary,
            canContinue
                ? "Every participant is present - continue the match"
                : GameText.Format("Waiting for {0} to join on port {1}", session.ResumingClientName, MultiplayerSession.DefaultPort),
            participants,
            canContinue);
    }

    /// <summary>
    /// Builds the one-line description of the restored match.
    /// </summary>
    /// <param name="header">The description of the resumed save.</param>
    /// <returns>The map and the elapsed match time.</returns>
    private static string CreateResumeSummary(GameSaveHeader header) =>
        $"{header.MapSelection}   {header.MatchDuration:hh\\:mm\\:ss} {GameText.Get("played")}   \"{header.Label}\"";

    /// <summary>
    /// Gets the name the resuming player had in the saved lobby.
    /// </summary>
    /// <param name="document">The save game being resumed.</param>
    /// <returns>The stored host name, or a fallback when it is unusable.</returns>
    private static string ResolveLocalPlayerName(GameSaveDocument document)
    {
        string name = document.Header.Players[document.Header.HostSlot - 1].PlayerName;
        return MultiplayerLobbyCodec.IsValidPlayerName(name) ? name : "Host Player";
    }

    /// <summary>
    /// Opens the lobby of a skirmish played on this machine against computer players.
    /// </summary>
    internal void StartSinglePlayer()
    {
        try
        {
            Stop();
            Session = CreateLocalSession(ResolveSinglePlayerName());
            Session.EnsureLobbyOpponent();
            _setup.ClearFocus();
            _host.Navigate(ApplicationScreen.MultiplayerLobby);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not start the single-player session");
            Stop();
            throw;
        }
    }

    /// <summary>
    /// Gets the name the local player appears under in a single-player lobby.
    /// </summary>
    /// <returns>The name on the connection screen, or a fallback when it is unusable.</returns>
    private string ResolveSinglePlayerName()
    {
        string name = _setup.PlayerName.Value.Trim();
        return MultiplayerLobbyCodec.IsValidPlayerName(name) ? name : DefaultSinglePlayerName;
    }

    /// <summary>
    /// Focuses the player-name field and shows the role-selection instructions.
    /// </summary>
    internal void PrepareSetupScreen()
    {
        StopLanDiscovery();
        _setup.Focus(MultiplayerSetupInputField.PlayerName);
        _setup.SetStatus("Enter a player name and network port");
    }

    /// <summary>
    /// Applies a typed character to the focused connection field.
    /// </summary>
    /// <param name="character">The typed character.</param>
    internal void ApplyCharacter(char character)
    {
        if (_setup.FocusedInput != MultiplayerSetupInputField.None)
        {
            _setup.ApplyCharacter(character);
        }
    }

    /// <summary>
    /// Applies clipboard shortcuts and caret navigation to the focused connection field.
    /// </summary>
    /// <param name="textInput">The shared text input controller.</param>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    internal void ProcessTextNavigation(TextInputController textInput, KeyboardEdge keyboard)
    {
        ArgumentNullException.ThrowIfNull(textInput);
        if (_setup.GetFocusedBuffer() is TextInputBuffer focused)
        {
            textInput.ProcessKeys(focused, keyboard, _setup.ApplyText);
        }
    }

    /// <summary>
    /// Processes a click on the multiplayer role-selection screen.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void ProcessSetupClick(Point mousePosition, UiMetrics metrics)
    {
        if (_setupRenderer is null)
        {
            return;
        }

        _setup.ClearFocus();
        if (_setupRenderer.GetPortBounds(metrics).Contains(mousePosition))
        {
            _setup.Focus(MultiplayerSetupInputField.Port);
        }
        else if (_setupRenderer.GetPlayerNameBounds(metrics)
            .Contains(mousePosition))
        {
            _setup.Focus(MultiplayerSetupInputField.PlayerName);
        }

        if (_setupRenderer.GetActionBounds(metrics, 0).Contains(mousePosition))
        {
            StartHostSession();
        }
        else if (_setupRenderer.GetActionBounds(metrics, 1)
            .Contains(mousePosition))
        {
            OpenJoinScreen();
        }
        else if (_setupRenderer.GetActionBounds(metrics, 2)
            .Contains(mousePosition))
        {
            _host.Navigate(ApplicationScreen.MainMenu);
        }
    }

    /// <summary>
    /// Processes a click on the local-game search and manual join screen.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void ProcessJoinClick(Point mousePosition, UiMetrics metrics)
    {
        if (_joinRenderer is null)
        {
            return;
        }

        _setup.ClearFocus();
        if (_joinRenderer.GetHostBounds(metrics).Contains(mousePosition))
        {
            _setup.Focus(MultiplayerSetupInputField.Host);
        }
        else if (_joinRenderer.GetPortBounds(metrics).Contains(mousePosition))
        {
            _setup.Focus(MultiplayerSetupInputField.Port);
        }

        for (int index = 0; index < _setup.DiscoveredHosts.Count; index++)
        {
            if (!_joinRenderer.GetDiscoveredHostBounds(metrics, index)
                .Contains(mousePosition))
            {
                continue;
            }

            _setup.SelectDiscoveredHost(index);
            LanGameHost host = _setup.DiscoveredHosts[index];
            _setup.SetStatus(GameText.Format("Selected {0} at {1}", host.HostName, host.DisplayAddress));
            return;
        }

        if (_joinRenderer.GetRefreshBounds(metrics).Contains(mousePosition))
        {
            RefreshLanDiscovery();
            return;
        }

        if (_joinRenderer.GetActionBounds(metrics, 0).Contains(mousePosition))
        {
            if (_setup.HasJoinTarget)
            {
                StartClientSession();
            }

            return;
        }

        if (_joinRenderer.GetActionBounds(metrics, 1).Contains(mousePosition))
        {
            ReturnFromJoinToSetup();
        }
    }

    /// <summary>
    /// Processes a left click on the lobby Back button, Start Game, or an editable cell.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void ProcessLobbyLeftClick(Point mousePosition, UiMetrics metrics)
    {
        if (_lobbyRenderer is null)
        {
            return;
        }

        if (_lobbyRenderer.Picker.IsOpen && Maps is not null)
        {
            if (_lobbyRenderer.Picker.Click(metrics, mousePosition, Maps.MapNames) is string name)
            {
                Session?.SelectLobbyMap(name);
            }
            return;
        }

        if (_lobbyRenderer.GetLobbyBackBounds(metrics).Contains(mousePosition))
        {
            LeaveLobby();
            return;
        }

        if (Session?.CanStartGame == true &&
            _lobbyRenderer.GetLobbyStartGameBounds(metrics)
                .Contains(mousePosition))
        {
            Session.StartGame();
            return;
        }

        if (MultiplayerLobbyRenderer.TryGetLobbyOption(
            metrics,
            mousePosition,
            out MultiplayerMatchOption option))
        {
            if (option == MultiplayerMatchOption.MapSelection && Session is { IsHost: true } && Maps is not null)
            {
                _lobbyRenderer.Picker.Open(Maps.MapNames, Session.MatchOptions.MapSelection);
            }
            else
            {
                Rectangle bounds = MultiplayerLobbyRenderer.ValueBounds(metrics, option);
                Session?.ChangeMatchOption(option, ChoiceField.Direction(bounds, mousePosition, false));
            }
            return;
        }

        ProcessLobbyCellClick(mousePosition, metrics, 1);
    }

    /// <summary>Closes the map selection before navigating away from the lobby.</summary>
    internal bool CloseMapPicker() => _lobbyRenderer?.Picker.Close() == true;

    /// <summary>
    /// Processes a right click on a match-option button or editable lobby cell.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void ProcessLobbyRightClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (CloseMapPicker()) return;

        if (MultiplayerLobbyRenderer.TryGetLobbyOption(metrics, mousePosition, out MultiplayerMatchOption option))
        {
            Session?.ChangeMatchOption(option, -1);
            return;
        }

        ProcessLobbyCellClick(mousePosition, metrics, -1);
    }

    /// <summary>
    /// Draws the multiplayer connection screen.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void DrawSetup(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics) =>
        _setupRenderer?.Draw(spriteBatch, font, _setup, mousePosition, metrics);

    /// <summary>
    /// Draws the local-game search and manual join screen.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void DrawJoin(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics) =>
        _joinRenderer?.Draw(spriteBatch, font, _setup, mousePosition, metrics);

    /// <summary>
    /// Draws the eight-slot lobby of the active session.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void DrawLobby(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics)
    {
        if (_lobbyRenderer is null || Session is null || Maps is null)
        {
            return;
        }

        _lobbyRenderer.DrawLobby(
            spriteBatch,
            font,
            new MultiplayerLobbyView(Session),
            Maps,
            mousePosition,
            metrics);
    }

    /// <summary>
    /// Loads MLTI_02 or the first available map and starts a host-versus-AI match.
    /// </summary>
    internal void StartDebugMatch()
    {
        try
        {
            Stop();
            Session = CreateHostSession(MultiplayerSession.DefaultPort, "Debug Player");
            Session.StartDebugMatchWithAi();

            // The debug match dictates its own map and participants. It is a shortcut past the
            // lobby, not a configuration somebody chose, so it must not overwrite theirs.
            _canRememberLobby = false;
            _host.EnterMultiplayerGame();
        }
        catch
        {
            Stop();
            throw;
        }
    }

    /// <summary>
    /// Stops the session of the lobby and returns to the screen it was opened from.
    /// </summary>
    private void LeaveLobby()
    {
        if (Session is { IsLocal: true })
        {
            Stop();
            _host.Navigate(ApplicationScreen.MainMenu);
            return;
        }

        ReturnToSetup();
    }

    /// <summary>
    /// Stops the current multiplayer session and returns to the connection screen.
    /// </summary>
    internal void ReturnToSetup()
    {
        Stop();
        PrepareSetupScreen();
        _host.Navigate(ApplicationScreen.MultiplayerSetup);
    }

    /// <summary>
    /// Leaves local-game search and returns to player settings without discarding them.
    /// </summary>
    internal void ReturnFromJoinToSetup()
    {
        PrepareSetupScreen();
        _host.Navigate(ApplicationScreen.MultiplayerSetup);
    }

    /// <summary>
    /// Stops the active multiplayer endpoint and releases its loaded maps.
    /// </summary>
    internal void Stop()
    {
        _host.ResetMatchState();
        _saves.Stop();
        ReleaseNetworkState();
    }

    /// <summary>
    /// Ends local-game search and releases the session together with its maps.
    /// </summary>
    private void ReleaseNetworkState()
    {
        StopLanDiscovery();
        _lobbyRenderer?.Reset();
        RememberLobby();
        _canRememberLobby = false;
        Session?.Dispose();
        Session = null;
        Maps?.Dispose();
        Maps = null;
    }

    /// <summary>
    /// Clears the keyboard focus of the connection fields.
    /// </summary>
    internal void ClearFocus() => _setup.ClearFocus();

    /// <summary>
    /// Releases the connection and lobby graphics.
    /// </summary>
    /// <remarks>
    /// This deliberately releases the network state directly instead of going through
    /// <see cref="Stop"/>: that would report the end of the match back to the host, whose own
    /// disposal is what brought us here and whose match screen has already been released.
    /// </remarks>
    public void Dispose()
    {
        ReleaseNetworkState();
        _lobbyRenderer?.Dispose();
        _connectionUi?.Dispose();
    }

    /// <summary>
    /// Cycles an editable lobby value when its cell is clicked.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="direction">One for a left click or minus one for a right click.</param>
    private void ProcessLobbyCellClick(
        Point mousePosition,
        UiMetrics metrics,
        int direction)
    {
        if (MultiplayerLobbyRenderer.GetLobbyEditableCell(metrics.Viewport, mousePosition, metrics.Scale)
            is { } cell && Session is not null && new MultiplayerLobbyView(Session).CanEdit(cell.SlotId, cell.Field))
        {
            Rectangle bounds = MultiplayerLobbyRenderer.FieldBounds(metrics, cell.SlotId, cell.Field);
            Session.CycleLobbyValue(cell.SlotId, cell.Field, ChoiceField.Direction(bounds, mousePosition, direction < 0));
        }
    }

    /// <summary>
    /// Starts a host session using the player settings from the role-selection screen.
    /// </summary>
    private void StartHostSession()
    {
        if (!_setup.TryGetPlayerSettings(out int port, out string playerName))
        {
            return;
        }

        StartSession(
            () => CreateHostSession(port, playerName),
            restartDiscoveryOnFailure: false);
    }

    /// <summary>
    /// Opens local-game search after validating the player settings and search port.
    /// </summary>
    private void OpenJoinScreen()
    {
        if (!_setup.TryGetPlayerSettings(out int port, out _))
        {
            return;
        }

        _setup.ClearFocus();
        StartLanDiscovery(port);
        _host.Navigate(ApplicationScreen.MultiplayerJoin);
    }

    /// <summary>Starts a client session using the selected or manually entered endpoint.</summary>
    private void StartClientSession()
    {
        if (!_setup.TryGetJoinConnection(
            out string host,
            out int port,
            out string playerName))
        {
            return;
        }

        StartSession(
            () => CreateClientSession(host, port, playerName),
            restartDiscoveryOnFailure: true);
    }

    /// <summary>
    /// Starts one prepared multiplayer session and reports recoverable connection failures.
    /// </summary>
    /// <param name="createSession">Creates the host or client session.</param>
    /// <param name="restartDiscoveryOnFailure">
    /// Whether a failed client connection should resume local-game search.
    /// </param>
    private void StartSession(
        Func<MultiplayerSession> createSession,
        bool restartDiscoveryOnFailure)
    {
        ArgumentNullException.ThrowIfNull(createSession);
        try
        {
            Stop();
            Session = createSession();
            _setup.ClearFocus();
            _host.Navigate(ApplicationScreen.MultiplayerLobby);
        }
        catch (Exception exception) when (
            exception is ArgumentException or IOException or InvalidOperationException or
                NotSupportedException or System.Net.Sockets.SocketException)
        {
            _logger.LogWarning(exception, "Could not start multiplayer session");
            Session = null;
            Maps?.Dispose();
            Maps = null;
            if (restartDiscoveryOnFailure &&
                _setup.TryGetPlayerSettings(out int port, out _))
            {
                StartLanDiscovery(port);
            }

            _setup.SetStatus(exception.Message);
        }
    }

    /// <summary>
    /// Loads the multiplayer maps and binds a hosting endpoint.
    /// </summary>
    /// <param name="port">The UDP port to bind.</param>
    /// <param name="playerName">The local player name.</param>
    /// <returns>The started host session.</returns>
    private MultiplayerSession CreateHostSession(int port, string playerName)
    {
        PrepareMatchAssets();
        MultiplayerSession session = MultiplayerSession.StartHost(
            port,
            playerName,
            Maps!.MapNames,
            _sessionLogger,
            _debugMode,
            _flowFieldsEnabled,
            Maps.MapIdentities);
        session.CombatBalancePath = GameSettingsStore.GetDefaultFilePath(CombatBalanceFile.FileName);
        RestoreRememberedLobby(session);
        return session;
    }

    /// <summary>
    /// Loads the maps and creates a session without a network endpoint.
    /// </summary>
    /// <param name="playerName">The local player name.</param>
    /// <returns>The started local session.</returns>
    private MultiplayerSession CreateLocalSession(string playerName)
    {
        PrepareMatchAssets();
        MultiplayerSession session = MultiplayerSession.StartLocal(
            playerName,
            Maps!.MapNames,
            _sessionLogger,
            _debugMode,
            _flowFieldsEnabled,
            Maps.MapIdentities);
        session.CombatBalancePath = GameSettingsStore.GetDefaultFilePath(CombatBalanceFile.FileName);
        RestoreRememberedLobby(session);
        return session;
    }

    /// <summary>
    /// Selects the file that holds the lobby of one kind of session.
    /// </summary>
    /// <param name="session">The session whose lobby is read or written.</param>
    /// <returns>The store of the session's lobby.</returns>
    private MultiplayerLobbyStore GetLobbyStore(MultiplayerSession session) =>
        session.IsLocal ? _singlePlayerLobbyStore : _lobbyStore;

    /// <summary>
    /// Applies the lobby this machine last configured to a fresh host session.
    /// </summary>
    /// <param name="session">The started host session.</param>
    /// <remarks>
    /// The session is usable either way, so an unreadable file is logged and forgotten rather
    /// than reported: nobody asked for it, and a fresh lobby is a complete answer.
    /// </remarks>
    private void RestoreRememberedLobby(MultiplayerSession session)
    {
        try
        {
            if (GetLobbyStore(session).TryLoad(
                out IReadOnlyList<MultiplayerLobbySlotDefaults> slots,
                out MultiplayerMatchOptions matchOptions))
            {
                session.RestoreLobbyDefaults(slots, matchOptions);
            }
        }
        catch (Exception exception) when (
            exception is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "Could not read the remembered multiplayer lobby");
        }

        // From here on this lobby may be written back, whether or not a file existed to read.
        // Only a host lobby somebody configures qualifies: a client is handed the host's lobby
        // and a resumed save carries the one its match was started with, so remembering either
        // would replace what this machine configured with somebody else's state.
        _canRememberLobby = true;
    }

    /// <summary>
    /// Remembers the host's lobby for the next run of the application.
    /// </summary>
    private void RememberLobby()
    {
        if (!_canRememberLobby || Session is not { IsHost: true } session)
        {
            return;
        }

        try
        {
            GetLobbyStore(session).Save(session.LobbyPlayers, session.MatchOptions);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "Could not remember the multiplayer lobby");
        }
    }

    /// <summary>
    /// Loads the multiplayer maps and connects to a remote endpoint.
    /// </summary>
    /// <param name="host">The remote host address.</param>
    /// <param name="port">The remote UDP port.</param>
    /// <param name="playerName">The local player name.</param>
    /// <returns>The started client session.</returns>
    private MultiplayerSession CreateClientSession(string host, int port, string playerName)
    {
        PrepareMatchAssets();
        return MultiplayerSession.StartClient(
            host,
            port,
            playerName,
            Maps!.MapNames,
            _sessionLogger,
            Maps.MapIdentities);
    }

    /// <summary>
    /// Publishes the loaded sprites to the match renderer and loads the multiplayer maps.
    /// </summary>
    private void PrepareMatchAssets()
    {
        Maps = _host.PrepareMatchAssets().CreateMultiplayerMaps(
            _graphicsDevice ?? throw new InvalidOperationException(
                "The multiplayer screens have not been loaded."));
    }

    /// <summary>Starts a fresh automatic search for games on the selected LAN port.</summary>
    /// <param name="port">The UDP port to search.</param>
    private void StartLanDiscovery(int port)
    {
        StopLanDiscovery();
        _setup.ClearDiscoveredHosts();
        _lastDiscoveryStatus = null;
        _setup.SetStatus("Searching for local games; manual address entry remains available");
        LanGameDiscovery? discovery = null;
        try
        {
            discovery = new LanGameDiscovery(port);
            if (!discovery.Start())
            {
                discovery.Dispose();
                _setup.SetStatus("LAN search unavailable; enter the host address manually");
                return;
            }

            _lanDiscovery = discovery;
            _lanDiscoveryPort = port;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or NotSupportedException or
                System.Net.Sockets.SocketException)
        {
            discovery?.Dispose();
            _logger.LogWarning(exception, "Could not start LAN game discovery");
            _setup.SetStatus("LAN search unavailable; enter the host address manually");
        }
    }

    /// <summary>Clears current results and asks local hosts to answer again.</summary>
    private void RefreshLanDiscovery()
    {
        if (!_setup.TryGetPlayerSettings(out int port, out _))
        {
            return;
        }

        if (_lanDiscovery is null || _lanDiscoveryPort != port)
        {
            StartLanDiscovery(port);
            return;
        }

        _lastDiscoveryStatus = null;
        _setup.ClearDiscoveredHosts();
        _setup.SetStatus("Searching for local games; manual address entry remains available");
        if (!_lanDiscovery.Refresh())
        {
            _setup.SetStatus("Could not send LAN search; enter the host address manually");
        }
    }

    /// <summary>
    /// Polls LAN discovery and publishes a changed search result to the setup screen.
    /// </summary>
    /// <param name="elapsed">The elapsed frame time.</param>
    private void UpdateLanDiscovery(TimeSpan elapsed)
    {
        if (_lanDiscovery is null)
        {
            return;
        }

        _lanDiscovery.Update(elapsed);
        _setup.SetDiscoveredHosts(_lanDiscovery.Hosts);
        string? status = _lanDiscovery.LastError;
        if (status is null && _setup.DiscoveredHosts.Count > 0)
        {
            status = _setup.DiscoveredHosts.Count == 1
                ? "Found 1 local game; select it or enter an address manually"
                : GameText.Format("Found {0} local games; select one to join", _setup.DiscoveredHosts.Count);
        }
        else if (status is null && _lanDiscovery.IsSearchComplete)
        {
            status = "No local games found; enter the host address manually or refresh";
        }

        if (status is not null && status != _lastDiscoveryStatus)
        {
            _lastDiscoveryStatus = status;
            _setup.SetStatus(status);
        }
    }

    /// <summary>Stops and releases the setup screen's discovery endpoint.</summary>
    private void StopLanDiscovery()
    {
        _lanDiscovery?.Dispose();
        _lanDiscovery = null;
        _lanDiscoveryPort = 0;
        _lastDiscoveryStatus = null;
        _setup.ClearDiscoveredHosts();
    }
}
