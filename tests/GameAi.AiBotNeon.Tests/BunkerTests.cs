using GameAi.AiBotNeon.Exploration;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises actual bunker entry, safe selection and saved ownership for all factions.</summary>
public sealed class BunkerTests
{
    /// <summary>A reachable bunker is opened by the reserved technician after a controller restore.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void TechnicianClaimsBunker(GameSpriteFaction faction)
    {
        var (match, bunker, technician) = Create(faction);
        var manager = ((Player)match.ComputerPlayers.Single()).Manager;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => technician.TargetEntityId == bunker.Id, 100));
        Assert.True(manager.IsReserved(technician.Id));
        var saved = manager.SaveState();
        manager.RestoreState(saved);
        Assert.Equal(saved.GetRawText(), manager.SaveState().GetRawText());
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => bunker.IsOpened, 2400));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Hidden or visibly defended bunkers cannot trigger a technician dispatch.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnsafeOrHiddenBunkerIsNotClaimed(bool fog)
    {
        var (match, bunker, technician) = Create(GameSpriteFaction.Remnants, fog);
        if (!fog)
        {
            var definition = UnitDefinitionCatalog.Get(6);
            match.State.Map.AddEntity(new Infantry(FixedVector2.FromPixels(38 * 32, 25 * 32), definition.MaximumHitPoints, 2, 6, definition.SpriteId));
        }
        NeonTestMatch.AdvanceUntil(match, () => false, 200);
        Assert.False(bunker.IsOpened);
        Assert.NotEqual(bunker.Id, technician.TargetEntityId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Creates an isolated real-game bunker controller without ordinary combat interference.</summary>
    private static (HeadlessMatch Match, TechBunker Bunker, MobileEntity Technician) Create(GameSpriteFaction faction, bool fog = false)
    {
        var factory = new Factory();
        PlayerAiCatalog.Register(factory);
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, faction, 1, aiSelection: new(factory.Id)), new HeadlessPlayerSetup(2, faction, 2)])
        {
            StartingForce = HeadlessStartingForce.DeployedBase, RandomSeed = 147,
            FogOfWarMode = fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        });
        var bunker = new TechBunker(FixedVector2.FromPixels((fog ? 60 : 35) * 32, 25 * 32), 0, 18);
        match.State.Map.AddEntity(bunker);
        int id = CampBuildingSet.Resolve(faction).TechnicianDefinitionId;
        var definition = UnitDefinitionCatalog.Get(id);
        var technician = new Infantry(FixedVector2.FromPixels(26 * 32, 25 * 32), definition.MaximumHitPoints, 1, id, definition.SpriteId);
        match.State.Map.AddEntity(technician);
        return (match, bunker, technician);
    }

    /// <summary>Registers an isolated controller without replacing the normal Neon implementation.</summary>
    private sealed class Factory : IPlayerAiFactory
    {
        public string Id { get; } = "neon-bunker-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new Player(setup);
    }

    /// <summary>Forwards the normal borrowed world and command budget to the bunker manager.</summary>
    private sealed class Player(AiPlayerSetup setup) : IPlayerAi
    {
        public int PlayerId => setup.PlayerId;
        public AiSkillProfile Profile => AiSkillProfile.FromSkill(setup.Skill);
        public BunkerManager Manager { get; } = new(_ => false);
        /// <inheritdoc/>
        public void Prepare(AiWorldView world) => Manager.Prepare(world);
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands) => Manager.Decide(world, commands);
    }
}
