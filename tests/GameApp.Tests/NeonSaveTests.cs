using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Models;
using GameApp.Networking;
using GameApp.Saves;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies the lobby's real save-container path captures AI memory at the same tick as the simulation.</summary>
public sealed class NeonSaveTests
{
    /// <summary>Manual saves and autosaves preserve the neural bundle and resume the same simulation and decisions.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LobbySavesAndRestoresNeonMemory(bool autosave)
    {
        var factory = new ReleaseFactory();
        PlayerAiCatalog.Register(factory);
        using var host = MultiplayerSession.StartHost(Port(), "Host", ["MLTI_01"]);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.SetAiSelection(2, new PlayerAiSelection(factory.Id));
        host.StartGame();
        host.AttachGameplayLevel(Level());
        for (int tick = 0; tick < 401; tick++) host.Update(TimeSpan.FromMilliseconds(50));
        ulong hash = GameStateHasher.Compute(host.State!);
        var document = GameSaveCodec.Deserialize(GameSaveCodec.Serialize(host.CreateSave(autosave ? GameSaveKind.Autosave : GameSaveKind.Manual, "Neon resume")));
        Assert.Equal(host.State!.CurrentTick, document.Header.CurrentTick);
        Assert.Single(document.AiStates);
        using (var state = JsonDocument.Parse(document.AiStates[2]))
            Assert.Equal(NeonModelBundle.LoadEmbedded().Id, state.RootElement.GetProperty("Bundle").GetString());

        using var resumed = MultiplayerSession.StartHost(Port(), "Host", ["MLTI_01"]);
        resumed.LoadSave(document, Level());
        Assert.Equal(hash, GameStateHasher.Compute(resumed.State!));
        resumed.StartResumedMatch();
        for (int tick = 0; tick < 100; tick++) resumed.Update(TimeSpan.FromMilliseconds(50));
        var next = resumed.CreateSave(GameSaveKind.Manual, "Neon continued");
        Assert.Single(next.AiStates);
        Assert.Equal(document.Header.CurrentTick + 100, next.Header.CurrentTick);

        for (int tick = 0; tick < 100; tick++) host.Update(TimeSpan.FromMilliseconds(50));
        Assert.Equal(GameStateHasher.Compute(host.State!), GameStateHasher.Compute(resumed.State!));
        Assert.Equal(host.CreateSave(GameSaveKind.Manual, "Uninterrupted").AiStates[2], next.AiStates[2]);
    }

    /// <summary>A missing or mismatched bundle fails during load instead of quietly discarding the saved brain.</summary>
    [Fact]
    public void MissingPersistentMemoryIsRejected()
    {
        var factory = new ReleaseFactory();
        PlayerAiCatalog.Register(factory);
        using var host = MultiplayerSession.StartHost(Port(), "Host", ["MLTI_01"]);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.SetAiSelection(2, new PlayerAiSelection(factory.Id));
        host.StartGame(); host.AttachGameplayLevel(Level());
        var document = host.CreateSave(GameSaveKind.Manual, "Missing brain") with { AiStates = new Dictionary<int, string>() };
        using var resumed = MultiplayerSession.StartHost(Port(), "Host", ["MLTI_01"]);
        Assert.Throws<InvalidDataException>(() => resumed.LoadSave(document, Level()));
    }

    /// <summary>Saved controllers cannot be restored with other weights, schemas or incomplete manager data.</summary>
    [Theory]
    [InlineData("Bundle")]
    [InlineData("Format")]
    [InlineData("Managers")]
    public void IncompatibleNeonMemoryIsRejected(string field)
    {
        var factory = new ReleaseFactory();
        PlayerAiCatalog.Register(factory);
        using var host = MultiplayerSession.StartHost(Port(), "Host", ["MLTI_01"]);
        host.CycleLobbyValue(2, MultiplayerLobbyField.Control, 1);
        host.SetAiSelection(2, new PlayerAiSelection(factory.Id));
        host.StartGame();
        host.AttachGameplayLevel(Level());
        var document = host.CreateSave(GameSaveKind.Manual, "Invalid brain");
        var state = JsonNode.Parse(document.AiStates[2])!;
        if (field == "Managers") state[field] = new JsonObject();
        else state[field] = "incompatible";
        document = document with { AiStates = new Dictionary<int, string> { [2] = state.ToJsonString() } };

        using var resumed = MultiplayerSession.StartHost(Port(), "Host", ["MLTI_01"]);
        Assert.Throws<InvalidDataException>(() => resumed.LoadSave(document, Level()));
    }

    /// <summary>Creates an ordinary eight-start connected-land lobby fixture with visible nearby oil.</summary>
    private static GameLevel Level()
    {
        var level = new GameLevel(new GameMap(128, 128));
        for (int index = 0; index < GameRules.MaximumPlayerCount; index++)
        {
            int x = 20 + index % 4 * 24, y = 24 + index / 4 * 64;
            level.AddStartPosition(new StartPosition { PosX = x * 32, PosY = y * 32 });
            level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((x + 8) * 32, (y + 5) * 32), 0, 16,
                new Guid(20880101, (short)index, 0, new byte[8])));
        }
        return level;
    }

    /// <summary>Reserves a loopback test endpoint without relying on fixed machine ports.</summary>
    private static int Port()
    {
        using var socket = new UdpClient(0, AddressFamily.InterNetwork);
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }

    /// <summary>Exercises ordinary production factory creation with the embedded prototype.</summary>
    private sealed class ReleaseFactory : IPlayerAiFactory
    {
        private readonly NeonPlayerAiFactory _factory = new();
        /// <inheritdoc/>
        public string Id { get; } = "neon-save-test-" + Guid.NewGuid().ToString("N");
        /// <inheritdoc/>
        public string DisplayName => "Neon save test";
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => _factory.Create(setup, configurationId);
    }
}
