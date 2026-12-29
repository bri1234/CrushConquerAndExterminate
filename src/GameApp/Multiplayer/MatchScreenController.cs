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
using GameApp.Application.Screens;
using GameApp.Audio;
using GameApp.GameScreen;
using GameApp.Networking;
using GameApp.Sidebar;
using GameApp.UI;
using GameApp.Simulation;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Multiplayer;

/// <summary>
/// Owns the in-match screen with its map input, modal dialogs, and synchronized pause state.
/// </summary>
internal sealed class MatchScreenController : ApplicationScreenBase, IDisposable
{
    private readonly IMatchScreenHost _host;
    private readonly MultiplayerGameController _mapController = new();
    private readonly GameplaySoundEventObserver _soundObserver = new();
    private readonly PlacementPlannerPlaybackController _placementPlannerDebug = new();
    private MultiplayerGameRenderer? _renderer;
    private GamePopupMenuRenderer? _popupMenuRenderer;
    private EndGameConfirmationDialogRenderer? _endGameConfirmationRenderer;
    private MatchRuntimeErrorDialogRenderer? _runtimeErrorRenderer;
    private MatchResultDialogRenderer? _matchResultRenderer;
    private RenderableLevel? _activeMap;
    private bool _isNetworkSimulationEnabled;
    private bool _isDebugOverlayVisible;
    private readonly ControlsDialog _controls = new();
    private readonly MatchDialogController _dialogs = new();
    private string? _saveStatusMessage;
    private readonly MatchMessageFeed _messageFeed = new();
    private readonly MatchAllianceNotifier _allianceNotifier = new();
    private readonly MatchChatInput _chatInput = new();
    private TimeSpan _saveStatusRemaining;

    /// <summary>The time a save confirmation stays available to the interface.</summary>
    private static readonly TimeSpan SaveStatusDuration = TimeSpan.FromSeconds(4);

    /// <summary>Excludes dialogs, chat and the diagnostics overlay from normal gameplay measurements.</summary>
    internal bool CanMeasureGraphics => !IsModalVisible && !_isDebugOverlayVisible && _renderer?.IsMessageInputOpen == false;

    /// <summary>Defers the notice while the pointer is captured by the camera.</summary>
    internal bool IsMapDragging => _mapController.IsMapDragging;

    /// <summary>Gets whether an interface layer above the match currently owns the input.</summary>
    internal bool IsModalVisible => _dialogs.Active(HasMatchResult) != MatchDialog.None;

    /// <summary>Gets whether an in-match runtime error is waiting for a player decision.</summary>
    internal bool HasRuntimeError => _dialogs.Error is not null;

    /// <summary>
    /// Gets the most recent save confirmation while it is still current.
    /// </summary>
    /// <value>The message, or <see langword="null"/> when none is pending.</value>
    internal string? SaveStatus => _saveStatusRemaining > TimeSpan.Zero ? _saveStatusMessage : null;

    /// <summary>
    /// Records the outcome of a save so that the interface can show it briefly.
    /// </summary>
    /// <param name="message">The player-facing outcome.</param>
    internal void SetSaveStatus(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        _saveStatusMessage = message;
        _saveStatusRemaining = SaveStatusDuration;
    }

    /// <summary>Gets whether the deterministic match result is ready for confirmation.</summary>
    internal bool HasMatchResult => _host.Session?.State?.Match.IsComplete == true;

    /// <summary>Gets whether a synchronized pause is currently in effect.</summary>
    internal bool IsSynchronizedPauseActive => _dialogs.IsPaused;

    /// <summary>Gets the observer detecting local gameplay transitions.</summary>
    internal GameplaySoundEventObserver SoundObserver => _soundObserver;

    /// <summary>Gets the current placement-planner debug overlay.</summary>
    internal PlacementPlannerDebugOverlay? PlacementPlannerOverlay =>
        _placementPlannerDebug.Overlay;

    /// <summary>
    /// Gets the world area the local player currently sees.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="visibleWorldArea">Receives the visible world rectangle.</param>
    /// <returns>Whether a map is attached and the area could be determined.</returns>
    /// <remarks>
    /// Positional sounds need it to decide how loud and how far to either side an event is.
    /// </remarks>
    internal bool TryGetVisibleWorldArea(
        UiMetrics metrics,
        out Rectangle visibleWorldArea) =>
        _mapController.TryGetVisibleWorldArea(metrics, out visibleWorldArea);

    /// <summary>Gets whether the hardware cursor must stay visible.</summary>
    internal bool IsMouseVisible => IsModalVisible || _mapController.IsMouseVisible;

    /// <summary>
    /// Creates the in-match screen controller.
    /// </summary>
    /// <param name="host">The application services the in-match screen depends on.</param>
    internal MatchScreenController(IMatchScreenHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
    }

    /// <summary>
    /// Creates the match graphics after the graphics device became available.
    /// </summary>
    /// <param name="graphicsDevice">The device the match textures are created on.</param>
    /// <param name="content">The content manager used to load shared graphics.</param>
    /// <param name="settings">Live settings shared with the preferences dialog.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice, ContentManager content, GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _renderer = new MultiplayerGameRenderer(graphicsDevice, content, settings);
        _popupMenuRenderer = new GamePopupMenuRenderer(graphicsDevice);
        _endGameConfirmationRenderer = new EndGameConfirmationDialogRenderer(graphicsDevice);
        _runtimeErrorRenderer = new MatchRuntimeErrorDialogRenderer(graphicsDevice);
        _matchResultRenderer = new MatchResultDialogRenderer(graphicsDevice);
    }

    /// <summary>
    /// Discards cached textures after the runtime asset set was replaced.
    /// </summary>
    internal void InvalidateGameAssets() => _renderer?.InvalidateGameAssets();

    /// <summary>
    /// Releases the per-match state without touching the session itself.
    /// </summary>
    internal void Reset()
    {
        _mapController.Reset();
        _soundObserver.Reset();
        _placementPlannerDebug.Reset();
        _activeMap = null;
        _isNetworkSimulationEnabled = false;
        _isDebugOverlayVisible = false;
        _controls.Close();
        _dialogs.Reset();
        _saveStatusMessage = null;
        _saveStatusRemaining = TimeSpan.Zero;
        _messageFeed.Clear();
        _allianceNotifier.Reset();
        _chatInput.Clear();
    }

    /// <summary>
    /// Prepares the selected lobby map and enters the running match.
    /// </summary>
    /// <param name="session">The session whose match starts.</param>
    /// <param name="maps">The loaded multiplayer maps of the session.</param>
    /// <param name="assets">The loaded runtime asset set.</param>
    /// <param name="audio">The audio controller configured for the local faction.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Enter(
        MultiplayerSession session,
        MultiplayerMapCatalog maps,
        Assets.GameAssetSet assets,
        GameAudioController audio,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(audio);
        RenderableLevel selectedMap = maps.FindMap(session.MatchOptions.MapSelection)
            ?? throw new InvalidOperationException(
                $"The selected multiplayer map '{session.MatchOptions.MapSelection}' is unavailable.");
        MultiplayerMapRules.ApplyTechBunkerRule(
            selectedMap.Level,
            session.MatchOptions.BunkersEnabled);
        session.EnsureGameplayLevel(selectedMap.Level);
        GameSpriteFaction localFaction = session.LobbyPlayers
            .Single(player => player.SlotId == session.LocalPlayerId)
            .Faction;
        audio.SetFaction(localFaction);
        _renderer?.SetSidebarFaction(localFaction);
        _activeMap = selectedMap;
        _placementPlannerDebug.Attach(selectedMap.Level, []);
        _isDebugOverlayVisible = false;
        _controls.Close();
        _dialogs.Reset();
        StartPosition localStartPosition = session.LocalStartPosition
            ?? throw new InvalidOperationException(
                "The gameplay level has no assigned local start position.");
        _mapController.Enter(
            session,
            selectedMap,
            _renderer ?? throw new InvalidOperationException(
                "The multiplayer renderer has not been loaded."),
            localStartPosition,
            metrics);
        _soundObserver.Reset(session.State, session.LocalPlayerId);
    }

    /// <summary>
    /// Advances the map input and the match hotkeys of the current frame.
    /// </summary>
    /// <param name="mouseState">The mouse state of the current frame.</param>
    /// <param name="previousMouseState">The mouse state of the previous frame.</param>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    /// <param name="isActiveScreen">Whether the match screen currently owns the input.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="elapsed">The non-negative elapsed interface time.</param>
    internal void Update(
        MouseState mouseState,
        MouseState previousMouseState,
        KeyboardEdge keyboard,
        bool isActiveScreen,
        UiMetrics metrics,
        TimeSpan elapsed)
    {
        _renderer?.UpdateSidebarHover(
            metrics,
            mouseState.Position,
            elapsed,
            isActiveScreen && !IsModalVisible);

        if (_saveStatusRemaining > TimeSpan.Zero)
        {
            _saveStatusRemaining -= elapsed;
        }

        UpdateMessageFeed(elapsed);

        if (_dialogs.Active(HasMatchResult) is MatchDialog.RuntimeError or MatchDialog.Result)
        {
            return;
        }

        _mapController.Update(
            mouseState,
            previousMouseState,
            keyboard,
            isActiveScreen && !IsModalVisible,
            metrics,
            _host.MapDragMode,
            _host.MinimapSize,
            GetPresentationTime());

        if (!isActiveScreen || IsModalVisible)
        {
            return;
        }

        _placementPlannerDebug.Update(elapsed);
        if (_renderer?.IsMessageInputOpen == true)
        {
            // The keys belong to the message line now, not to the hotkeys of the match.
            ProcessMessageInputKeys(keyboard);
            return;
        }

        // Keep simultaneous-key processing in its original order: planner, selection,
        // debug spawning, unloading, then the remaining debug controls.
        if (_host.Session is { IsHost: true } speedSession &&
            SimulationSpeedControls.Read(keyboard, speedSession.MatchSpeed) is { } speed)
        {
            speedSession.SetMatchSpeed(speed);
        }

        ProcessPlacementPlannerDebugHotkeys(keyboard);
        ProcessGameplaySelectionHotkeys(keyboard);
        ProcessSidebarHotkeys(keyboard, metrics);
        ProcessDebugUnitHotkeys(keyboard);
        ProcessGameplayTransportHotkeys(keyboard);
        ProcessDebugHotkeys(keyboard);
    }

    /// <summary>
    /// Brings received messages and alliance news into the feed and ages its lines.
    /// </summary>
    /// <param name="elapsed">The elapsed interface time.</param>
    private void UpdateMessageFeed(TimeSpan elapsed)
    {
        _messageFeed.Update(elapsed);
        if (_host.Session is not { } session)
        {
            return;
        }

        while (session.TryTakeChatMessage(out string? message))
        {
            _messageFeed.Add($"{session.RemotePlayerName}: {message}");
        }

        if (session.State is { } state && !session.IsObserver)
        {
            _allianceNotifier.Update(state.Match, session.LocalPlayerId, session.LobbyPlayers, _messageFeed);
        }
    }

    /// <summary>
    /// Sends the typed message when the player confirms it; the line stays open for the next.
    /// </summary>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    private void ProcessMessageInputKeys(KeyboardEdge keyboard)
    {
        if (!keyboard.IsNewPress(Keys.Enter) || _chatInput.TakeMessage() is not string message)
        {
            return;
        }

        if (_host.Session is { } session)
        {
            session.SendChatMessage(message);
            _messageFeed.Add($"{session.LocalPlayerName}: {message}");
        }
    }

    /// <summary>
    /// Applies one typed character to the open message line.
    /// </summary>
    /// <param name="character">The typed character.</param>
    internal void ApplyCharacter(char character)
    {
        if (IsMessageLineFocused)
        {
            _chatInput.ApplyCharacter(character);
        }
    }

    /// <summary>
    /// Applies clipboard shortcuts and caret navigation to the open message line.
    /// </summary>
    /// <param name="textInput">The shared text input controller.</param>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    internal void ProcessTextNavigation(TextInputController textInput, KeyboardEdge keyboard)
    {
        ArgumentNullException.ThrowIfNull(textInput);
        if (IsMessageLineFocused)
        {
            textInput.ProcessKeys(_chatInput.Buffer, keyboard, _chatInput.ApplyText);
        }
    }

    /// <summary>Gets whether the message line is open with nothing above it taking the input.</summary>
    private bool IsMessageLineFocused => _dialogs.Layers(HasMatchResult, _renderer?.IsMessageInputOpen == true).ChatFocused;

    /// <summary>Handles the debug planner overlay before gameplay hotkeys.</summary>
    private void ProcessPlacementPlannerDebugHotkeys(KeyboardEdge keyboard)
    {
        if (_host.Session?.State?.DebugMode == true && keyboard.IsNewPress(Keys.F7))
        {
            if (keyboard.IsShiftDown)
            {
                // Shift+F7 selects the next faction and keeps the diagnostics visible.
                _placementPlannerDebug.CycleFaction();
                if (_placementPlannerDebug.Overlay is null)
                {
                    _placementPlannerDebug.ToggleAllLayers();
                }
            }
            else
            {
                _placementPlannerDebug.ToggleAllLayers();
            }
        }
    }

    /// <summary>Handles stopping, the minimap, research selection, and control groups in their existing order.</summary>
    private void ProcessGameplaySelectionHotkeys(KeyboardEdge keyboard)
    {
        if (keyboard.IsNewPress(Keys.Space))
        {
            _mapController.StopSelectedUnitMovement();
        }

        if (keyboard.IsNewPress(Keys.Tab))
        {
            _renderer?.ToggleMinimap();
        }

        if (keyboard.IsNewPress(Keys.Insert))
        {
            _mapController.SelectResearchBuilding();
        }

        if (UnitControlGroups.TryGetControlGroupInput(
                keyboard,
                out int controlGroup,
                out bool isControlGroupAssignment))
        {
            if (isControlGroupAssignment)
            {
                _mapController.AssignControlGroup(controlGroup);
            }
            else
            {
                _mapController.SelectControlGroup(controlGroup);
            }
        }
    }

    /// <summary>Presses the sidebar button of a bare letter key, as a click on it would.</summary>
    private void ProcessSidebarHotkeys(KeyboardEdge keyboard, UiMetrics metrics)
    {
        if (keyboard.IsShiftDown || keyboard.IsControlDown || keyboard.IsAltDown)
        {
            return;
        }

        bool isDebugMatch = _host.Session?.State?.DebugMode == true;
        foreach (GameSidebarMenuItem item in GameSidebarLayout.MenuItems)
        {
            if (item.Hotkey != Keys.None &&
                keyboard.IsNewPress(item.Hotkey) &&
                !(isDebugMatch && IsDebugHotkey(item.Hotkey)))
            {
                PlayInputFeedback(_mapController.PressSidebarButton(item.Row, metrics));
            }
        }
    }

    /// <summary>
    /// Determines whether a debug match keeps a letter key for placing units or upgrading.
    /// </summary>
    /// <param name="key">The key to inspect.</param>
    /// <returns>Whether the debug controls own the key.</returns>
    internal static bool IsDebugHotkey(Keys key) => key is Keys.I or Keys.A or Keys.V or Keys.B;

    /// <summary>Handles modifier-selected debug unit requests without changing command eligibility checks.</summary>
    private void ProcessDebugUnitHotkeys(KeyboardEdge keyboard)
    {
        int debugUnitVariant = GetDebugUnitVariant(keyboard);
        if (keyboard.IsNewPress(Keys.I))
        {
            TrySpawnDebugUnit(ProductionProductKind.Infantry, debugUnitVariant);
        }

        if (keyboard.IsNewPress(Keys.A))
        {
            TrySpawnDebugUnit(ProductionProductKind.Aircraft, debugUnitVariant);
        }

        if (keyboard.IsNewPress(Keys.V))
        {
            TrySpawnDebugUnit(ProductionProductKind.Vehicle, debugUnitVariant);
        }
    }

    /// <summary>Handles unloading after debug unit requests, preserving simultaneous-key command order.</summary>
    private void ProcessGameplayTransportHotkeys(KeyboardEdge keyboard)
    {
        if (keyboard.IsNewPress(Keys.U))
        {
            _mapController.UnloadSelectedTransports();
        }
    }

    /// <summary>Handles debug upgrades, network simulation, performance display, and desynchronization requests.</summary>
    private void ProcessDebugHotkeys(KeyboardEdge keyboard)
    {
        // The debug upgrade used to sit on U and moved here when unloading claimed that key.
        if (keyboard.IsNewPress(Keys.B))
        {
            _host.Session?.Commands?.SubmitDebugBuildingUpgrades();
        }

        if (keyboard.IsNewPress(Keys.F9))
        {
            _isNetworkSimulationEnabled = !_isNetworkSimulationEnabled;
            _host.Session?.EnableNetworkSimulation(
                _isNetworkSimulationEnabled ? 100 : 0,
                _isNetworkSimulationEnabled ? 5 : 0);
        }

        if (keyboard.IsNewPress(Keys.F10))
        {
            _isDebugOverlayVisible = !_isDebugOverlayVisible;
            if (_isDebugOverlayVisible)
            {
                _host.ResetPerformanceMetrics();
            }
        }

        if (keyboard.IsNewPress(Keys.F12))
        {
            _host.Session?.InjectLocalDesyncForTesting();
        }
    }

    /// <summary>
    /// Encodes Shift, Control, and Alt as three independent debug variant bits.
    /// </summary>
    /// <param name="keyboard">The current keyboard edge and modifier state.</param>
    /// <returns>A variant index from zero through seven.</returns>
    internal static int GetDebugUnitVariant(KeyboardEdge keyboard) =>
        (keyboard.IsShiftDown ? 1 : 0) |
        (keyboard.IsControlDown ? 2 : 0) |
        (keyboard.IsAltDown ? 4 : 0);

    /// <summary>
    /// Selects one modifier-addressed unit and submits it through the first owned producer.
    /// </summary>
    /// <param name="kind">The infantry, aircraft, or vehicle hotkey category.</param>
    /// <param name="variantIndex">The encoded modifier combination.</param>
    private void TrySpawnDebugUnit(ProductionProductKind kind, int variantIndex)
    {
        MultiplayerSession? session = _host.Session;
        if (session?.State is not LockstepGameState { DebugMode: true } state ||
            !state.Production.Players.TryGetValue(
                session.LocalPlayerId,
                out PlayerProductionState? player))
        {
            return;
        }

        ProductionDefinition product = DebugUnitSpawnCatalog.GetProduct(
            player.Faction,
            kind,
            variantIndex);
        int producerDefinitionId = DebugUnitSpawnCatalog.GetProducerDefinitionId(
            player.Faction,
            kind);
        Building? producer = state.Map.Entities
            .OfType<Building>()
            .Where(building =>
                building.OwnerId == session.LocalPlayerId &&
                building.DefinitionId == producerDefinitionId &&
                building.State == StructureState.Operational)
            .OrderBy(building => building.Id)
            .FirstOrDefault();
        if (producer is not null)
        {
            session.Commands?.SubmitDebugUnit(producer.Id, product.DefinitionId);
        }
    }

    /// <summary>
    /// Shows or hides the in-match popup according to the host's canonical pause state.
    /// </summary>
    /// <returns>Whether the match screen must become the active screen.</returns>
    internal bool SynchronizePauseUi()
    {
        MultiplayerSession? session = _host.Session;
        if (session?.IsMatchPaused != true) _controls.Close();
        return _dialogs.SynchronizePause(session?.Phase == MultiplayerSessionPhase.Playing,
            session?.IsMatchPaused == true);
    }

    /// <summary>
    /// Shows the in-match popup again after the settings dialog closed during a pause.
    /// </summary>
    internal void ShowPopupMenu() => _dialogs.ShowPopup(true);

    /// <summary>
    /// Suspends normal match presentation and shows an in-match runtime error.
    /// </summary>
    /// <param name="message">The concise exception description shown to the player.</param>
    /// <param name="canResume">
    /// Whether retrying presentation is safe after the synchronized pause became active.
    /// </param>
    internal void ShowRuntimeError(string message, bool canResume)
    {
        _dialogs.ShowError(message, canResume);
    }

    /// <summary>
    /// Takes the spoken response the map interaction owes the player, if any.
    /// </summary>
    /// <returns>The pending response, which is cleared by this call.</returns>
    internal UnitVoiceRequest? TakePendingUnitVoice() => _mapController.TakePendingUnitVoice();

    /// <inheritdoc />
    public override ApplicationScreen Id => ApplicationScreen.MultiplayerGame;

    /// <inheritdoc />
    public override void ProcessLeftClick(Point mousePosition, UiMetrics metrics)
    {
        switch (_dialogs.Active(HasMatchResult))
        {
            case MatchDialog.RuntimeError:
                ProcessRuntimeErrorClick(mousePosition, metrics);
                return;
            case MatchDialog.Result:
                ProcessMatchResultClick(mousePosition, metrics);
                return;
            case MatchDialog.Confirmation:
                ProcessEndGameConfirmationClick(mousePosition, metrics);
                return;
            case MatchDialog.Popup:
                if (_controls.HandleClick(metrics, mousePosition)) return;
                ProcessPopupMenuClick(mousePosition, metrics);
                return;
        }

        if (GameSidebarLayout.IsPopupMenuButton(metrics, mousePosition))
        {
            _host.Session?.RequestMatchPause(isPaused: true);
            return;
        }

        PlayInputFeedback(_mapController.ProcessLeftPress(mousePosition, metrics));
    }

    /// <summary>
    /// Plays the sound answering a click or a sidebar hotkey.
    /// </summary>
    /// <param name="outcome">How the input was answered.</param>
    private void PlayInputFeedback(MatchInputOutcome outcome)
    {
        switch (outcome)
        {
            case MatchInputOutcome.Accepted:
                _host.PlayUiSelectionSound();
                break;

            case MatchInputOutcome.Rejected:
                _host.PlayUiRejectionSound();
                break;
        }
    }

    /// <inheritdoc />
    public override void ProcessRightClick(Point mousePosition, UiMetrics metrics)
    {
        if (!IsModalVisible)
        {
            _mapController.ProcessRightPress(mousePosition, metrics);
        }
    }

    /// <summary>
    /// Handles escape or gamepad-back while the match screen is active.
    /// </summary>
    internal void ProcessBackAction()
    {
        if (_controls.Close()) return;

        switch (_dialogs.Active(HasMatchResult))
        {
            case MatchDialog.RuntimeError:
                return;
            case MatchDialog.Result:
                _host.ReturnToMainMenu();
                return;
            case MatchDialog.Confirmation:
                _dialogs.ConfirmEnd(false);
                return;
        }

        if (IsMessageLineFocused)
        {
            _renderer!.CloseMessageInput();
            return;
        }

        if (_dialogs.IsPaused)
        {
            ResumeSynchronizedMatch();
        }
        else
        {
            _host.Session?.RequestMatchPause(isPaused: true);
        }
    }

    /// <summary>
    /// Asks the pause owner to close the synchronized popup and resume simulation for every peer.
    /// </summary>
    internal void ResumeSynchronizedMatch()
    {
        MultiplayerSession? session = _host.Session;
        if (session is not null && session.PausedByPlayerId == session.LocalPlayerId)
        {
            session.RequestMatchPause(isPaused: false);
        }
    }

    /// <summary>
    /// Draws the running match and the modal interface layers above it.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="drawModalLayers">Whether the popup and confirmation dialogs are drawn.</param>
    internal void DrawMatch(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics,
        bool drawModalLayers)
    {
        MatchLayers layers = _dialogs.Layers(HasMatchResult, _renderer?.IsMessageInputOpen == true, drawModalLayers);
        if (layers.Active == MatchDialog.RuntimeError)
        {
            _runtimeErrorRenderer?.Draw(
                spriteBatch,
                font,
                _dialogs.Error!,
                CanResumeRuntimeError(),
                mousePosition,
                metrics);
            return;
        }

        if (_renderer is null || _host.Session is null || _activeMap is null)
        {
            return;
        }

        _renderer.Draw(spriteBatch, font, new MatchFrameView(
            _host.Session,
            _activeMap,
            _mapController.Camera,
            // While the viewport is dragged the pointer is held at its anchor, so the cursor
            // belongs where the player last saw it rather than where the mouse now is.
            _mapController.IsMapDragging && _host.MapDragMode == MapDragMode.MoveViewport
                ? _mapController.MapDragAnchor
                : mousePosition,
            _mapController.CursorMode,
            _isDebugOverlayVisible,
            _placementPlannerDebug.Overlay,
            _host.GetPerformanceMetrics(),
            _mapController.GetBuildingPlacementPreview(mousePosition, metrics),
            _mapController.GetSelectedEntityStatuses(),
            _mapController.GetEntitySelectionRectangle(),
            _mapController.TargetSelectionFeedback,
            GetPresentationTime(),
            _host.MinimapSize,
            metrics)
        {
            SelectedIds = _mapController.SelectedIds,
        });

        DrawSpeedIndicator(spriteBatch, font, metrics);
        MatchMessagesRenderer.DrawFeed(spriteBatch, font, metrics, _messageFeed);
        if (layers.ShowChat)
        {
            MatchMessagesRenderer.DrawInput(spriteBatch, font, metrics, _chatInput.Buffer);
        }

        if (layers.Active == MatchDialog.Result && _host.Session.State is { } resultState)
        {
            _matchResultRenderer?.Draw(
                spriteBatch,
                font,
                MatchResultDialogView.Create(
                    resultState,
                    _host.Session.LobbyPlayers),
                mousePosition,
                metrics);
            return;
        }

        if (layers.ShowPopup && _controls.IsOpen)
        {
            _controls.Draw(spriteBatch, font, metrics, mousePosition);
            return;
        }

        if (layers.ShowPopup)
        {
            _popupMenuRenderer?.Draw(spriteBatch, font, mousePosition, metrics,
                _host.Session.MatchSpeed, _host.Session.IsHost);
        }

        if (layers.Active == MatchDialog.Confirmation)
        {
            _endGameConfirmationRenderer?.Draw(
                spriteBatch,
                font,
                mousePosition,
                metrics);
        }

        DrawSaveStatus(spriteBatch, font, metrics);
    }

    /// <summary>Shows pacing in the match HUD without scaling interface or camera time.</summary>
    private void DrawSpeedIndicator(SpriteBatch spriteBatch, SpriteFont font, UiMetrics metrics)
    {
        if (_host.Session is not { } session)
        {
            return;
        }

        string label = GameText.Format("Speed {0}", SimulationSpeeds.Label(session.MatchSpeed));
        float scale = 0.45f * metrics.Scale;
        int padding = metrics.ScalePixels(6);
        Vector2 size = font.MeasureString(label) * scale;
        Rectangle resources = GameResourceCounterRenderer.GetBounds(metrics);
        var bounds = new Rectangle(resources.Right + padding, resources.Y,
            (int)Math.Ceiling(size.X) + padding * 2, Math.Max(resources.Height, (int)Math.Ceiling(size.Y) + padding));
        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(IndustrialUiTextures.GetWhitePixel(spriteBatch.GraphicsDevice), bounds, new Color(2, 8, 9, 220));
        spriteBatch.DrawString(font, label, new Vector2(bounds.X + padding, bounds.Center.Y - size.Y / 2),
            Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        spriteBatch.End();
    }

    /// <summary>
    /// Draws the pending save confirmation above the match.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <remarks>
    /// A save the player does not see is a save they do not trust, so the confirmation is drawn
    /// above every layer including the popup the save was triggered from. It fades out on its
    /// own instead of asking for a click.
    /// </remarks>
    private void DrawSaveStatus(
        SpriteBatch spriteBatch,
        SpriteFont font,
        UiMetrics metrics)
    {
        if (SaveStatus is not string message)
        {
            return;
        }

        float scale = 0.52f * metrics.Scale;
        Vector2 size = font.MeasureString(message) * scale;
        int padding = metrics.ScalePixels(12);
        var bounds = new Rectangle(
            metrics.Viewport.X + (metrics.Viewport.Width - (int)size.X) / 2 - padding,
            metrics.Viewport.Y + metrics.ScalePixels(96),
            (int)size.X + padding * 2,
            (int)size.Y + padding);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(
            IndustrialUiTextures.GetWhitePixel(spriteBatch.GraphicsDevice),
            bounds,
            new Color(2, 8, 9, 220));
        spriteBatch.DrawString(
            font,
            message,
            new Vector2(bounds.X + padding, bounds.Y + padding / 2f),
            new Color(158, 214, 190),
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
        spriteBatch.End();
    }

    /// <inheritdoc />
    public override void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics) =>
        DrawMatch(spriteBatch, font, mousePosition, metrics, drawModalLayers: true);

    /// <summary>
    /// Releases the match graphics.
    /// </summary>
    public void Dispose()
    {
        _matchResultRenderer?.Dispose();
        _runtimeErrorRenderer?.Dispose();
        _endGameConfirmationRenderer?.Dispose();
        _popupMenuRenderer?.Dispose();
        _renderer?.Dispose();
    }

    /// <summary>
    /// Returns to the main menu when the completed-match result is confirmed.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void ProcessMatchResultClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (MatchResultDialogRenderer.IsConfirm(metrics, mousePosition))
        {
            _host.ReturnToMainMenu();
        }
    }

    /// <summary>
    /// Gets presentation time from deterministic match ticks so every gameplay animation
    /// freezes while the match is paused.
    /// </summary>
    /// <returns>The elapsed deterministic match time.</returns>
    internal TimeSpan GetPresentationTime()
    {
        int currentTick = _host.Session?.State?.CurrentTick ?? 0;
        return TimeSpan.FromTicks(
            (long)currentTick * TimeSpan.TicksPerSecond / GameCoreLib.GameRules.TicksPerSecond);
    }

    /// <summary>
    /// Executes the selected in-game popup-menu action.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void ProcessPopupMenuClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (!GamePopupMenuRenderer.TryGetItem(
            metrics,
            mousePosition,
            out GamePopupMenuItem item))
        {
            return;
        }

        switch (item)
        {
            case GamePopupMenuItem.Controls:
                _controls.IsOpen = true;
                break;
            case GamePopupMenuItem.Speed:
                if (_host.Session is { IsHost: true } session)
                {
                    Rectangle bounds = GamePopupMenuRenderer.GetItemBounds(metrics, (int)GamePopupMenuItem.Speed);
                    int direction = ChoiceField.Direction(bounds, mousePosition, false);
                    session.SetMatchSpeed(SimulationSpeeds.Step(session.MatchSpeed, direction, wrap: true));
                }

                break;

            case GamePopupMenuItem.Options:
                _dialogs.ShowPopup(false);
                _host.OpenSettings();
                break;

            case GamePopupMenuItem.SaveGame:
                // The popup keeps the match paused, so the state cannot move while it is
                // written, and the player sees the confirmation without leaving the menu.
                _host.SaveMatch();
                break;

            case GamePopupMenuItem.Back:
                ResumeSynchronizedMatch();
                break;

            case GamePopupMenuItem.EndGame:
                _dialogs.ConfirmEnd(true);
                break;

            default:
                throw new InvalidOperationException($"Unsupported game popup item {item}.");
        }
    }

    /// <summary>
    /// Executes one action from the modal end-game confirmation dialog.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void ProcessEndGameConfirmationClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (!EndGameConfirmationDialogRenderer.TryGetAction(
            metrics,
            mousePosition,
            out EndGameConfirmationAction action))
        {
            return;
        }

        _dialogs.ConfirmEnd(false);
        if (action == EndGameConfirmationAction.Yes)
        {
            _host.ReturnToMainMenu();
        }
    }

    /// <summary>
    /// Executes one action from the runtime-error dialog.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void ProcessRuntimeErrorClick(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (!MatchRuntimeErrorDialogRenderer.TryGetAction(
            metrics,
            mousePosition,
            out MatchRuntimeErrorAction action))
        {
            return;
        }

        if (action == MatchRuntimeErrorAction.EndGame)
        {
            _host.ReturnToMainMenu();
            return;
        }

        if (!CanResumeRuntimeError())
        {
            return;
        }

        _dialogs.Retry();
        ResumeSynchronizedMatch();
    }

    /// <summary>
    /// Determines whether the local player may retry rendering and resume the paused match.
    /// </summary>
    /// <returns>Whether the Continue action is currently enabled.</returns>
    private bool CanResumeRuntimeError()
    {
        MultiplayerSession? session = _host.Session;
        return session is not null &&
            _dialogs.CanResumeError(session.IsMatchPaused, session.PausedByPlayerId, session.LocalPlayerId);
    }
}
