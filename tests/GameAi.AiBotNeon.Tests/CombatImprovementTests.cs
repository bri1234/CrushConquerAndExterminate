using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Placement;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises matchup estimates, flight, repair ownership and route estimates in the real engine.</summary>
public sealed class CombatImprovementTests
{
    /// <summary>Far-away reserves must not make a small exposed vanguard appear stronger.</summary>
    [Fact]
    public void DistantReinforcementsDoNotInflateLocalStrength()
    {
        var match = Create(GameSpriteFaction.Remnants);
        int infantry = GameEconomyDefinitions.Capture().Roles[BuildOrderRoles.InfantryType1];
        var front = Add(match, infantry, 1, 40, 40);
        var enemy = Add(match, infantry, 2, 46, 40);
        for (int index = 0; index < 8; index++) Add(match, infantry, 1, 5 + index * 2, 5);
        Inspect(match, world =>
        {
            var unit = world.OwnUnitObservations.Single(unit => unit.Id == front.Id);
            var alone = CombatCandidates.Create(world, [unit], unit.Position, null, new Dictionary<Guid, int>())
                .Single(choice => choice.Action == CombatAction.AttackUnit && choice.Target == enemy.Id);
            var together = CombatCandidates.Create(world, world.OwnUnitObservations, unit.Position, null, new Dictionary<Guid, int>())
                .Single(choice => choice.Action == CombatAction.AttackUnit && choice.Target == enemy.Id);
            Assert.Equal(alone.Features[CombatFeatures.LocalPowerShare], together.Features[CombatFeatures.LocalPowerShare], 10);
            Assert.Equal(alone.Features[CombatFeatures.NearbyEnemyShare], together.Features[CombatFeatures.NearbyEnemyShare], 10);
        });
    }

    /// <summary>Aircraft are real airborne entities; only suitable weapons contribute damage against them.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void AirDefenseRecognizesAirborneTargets(GameSpriteFaction faction)
    {
        var match = Create(faction);
        var definitions = GameEconomyDefinitions.Capture(faction);
        var aircraft = (Aircraft)Add(match, definitions.Roles[BuildOrderRoles.AircraftType1], 2, 45, 40);
        aircraft.EnterFlightState(AircraftFlightState.Flying);
        var defense = Add(match, ArmyCapabilities.AirDefense(definitions)!.Id, 1, 40, 40);
        var ground = definitions.Products.Values.First(product => ArmyCapabilities.IsCombatUnit(product.Id) &&
            CombatDefinitionCatalog.Get(product.Id).WeaponIds.Select(WeaponCatalog.Get).All(weapon =>
                !weapon.Flags.HasFlag(WeaponFlags.CanTargetAir) && !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly)));
        var infantry = Add(match, ground.Id, 1, 39, 40);
        Inspect(match, world =>
        {
            var target = world.VisibleEnemyUnitObservations.Single(unit => unit.Id == aircraft.Id);
            Assert.Equal(0, CombatStrength.DamageRate(world.OwnUnitObservations.Single(unit => unit.Id == infantry.Id), target));
            Assert.True(CombatStrength.DamageRate(world.OwnUnitObservations.Single(unit => unit.Id == defense.Id), target) > 0);
        });
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => aircraft.HitPoints < aircraft.MaximumHitPoints, 1200));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Air units receive executable military orders and damage ground opponents.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void AircraftParticipateInCombat(GameSpriteFaction faction)
    {
        var match = Create(faction);
        var definitions = GameEconomyDefinitions.Capture(faction);
        for (int index = 0; index < 4; index++) Add(match, definitions.Roles[BuildOrderRoles.AircraftType1], 1, 38 + index * 3, 38);
        var target = Add(match, definitions.Roles[BuildOrderRoles.InfantryType1], 2, 52, 40);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => target.HitPoints < target.MaximumHitPoints, 2000));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A repair reservation survives manager serialization and prevents military commands from cancelling the visit.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void DamagedVehiclesActuallyRepair(GameSpriteFaction faction)
    {
        var match = Create(faction);
        var definitions = GameEconomyDefinitions.Capture(faction);
        var bay = NeonTestMatch.CreateBuilding(definitions.Roles[BuildOrderRoles.RepairBuilding], 40, 40);
        match.State.Map.AddEntity(bay);
        var vehicle = (Vehicle)Add(match, definitions.Roles[BuildOrderRoles.VehicleType1], 1, 40, 50);
        vehicle.ApplyDamage(vehicle.MaximumHitPoints * 7 / 10);
        int damaged = vehicle.HitPoints;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => vehicle.RepairBayEntityId == bay.Id, 200));
        var player = (Player)match.ComputerPlayers.Single();
        var manager = player.Manager;
        manager.RestoreState(manager.SaveState());
        player.ReserveAll = true;
        int nextDecision = match.CurrentTick + 40;
        NeonTestMatch.AdvanceUntil(match, () => match.CurrentTick >= nextDecision, nextDecision);
        Assert.DoesNotContain(vehicle.Id, manager.ClaimedUnits);
        player.ReserveAll = false;
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => vehicle.HitPoints > damaged, 3000));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A cliff detour increases transport cost despite unchanged straight-line distance.</summary>
    [Fact]
    public void TankerEstimateIncludesTerrainDetours()
    {
        var match = Create(GameSpriteFaction.Remnants);
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        var station = NeonTestMatch.CreateBuilding(definitions.Roles[BuildOrderRoles.PowerStation], 28, 24);
        match.State.Map.AddEntity(station);
        var destination = FixedVector2.FromPixels(70 * 32, 24 * 32);
        double? direct = null, detour = null;
        Inspect(match, world => direct = new TankerRoutes(world, definitions.Roles[BuildOrderRoles.Tanker],
            world.OwnStructureObservations.Where(building => building.Id == station.Id)).Distance(destination));
        for (int y = 0; y < 75; y++) match.State.Map.Tiles[50, y].Terrain = TerrainAttribute.CliffSouth;
        Inspect(match, world => detour = new TankerRoutes(world, definitions.Roles[BuildOrderRoles.Tanker],
            world.OwnStructureObservations.Where(building => building.Id == station.Id)).Distance(destination));
        Assert.NotNull(direct);
        Assert.NotNull(detour);
        Assert.True(detour > direct + 30);
    }

    /// <summary>Creates a combat-only player with ample repair funds and no scripted tactical policy.</summary>
    private static HeadlessMatch Create(GameSpriteFaction faction)
    {
        var factory = new Factory();
        PlayerAiCatalog.Register(factory);
        var level = new GameLevel(new GameMap(96, 96));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, faction, 1, aiSelection: new(factory.Id)), new HeadlessPlayerSetup(2, faction, 2)])
        { Resources = 100000, RandomSeed = 91315, StartingForce = HeadlessStartingForce.DeployedBase,
            FogOfWarMode = MultiplayerFogOfWarMode.Off, StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 } });
    }

    /// <summary>Inserts the actual engine unit kind, including aircraft flight behavior.</summary>
    private static MobileEntity Add(HeadlessMatch match, int definition, int owner, int x, int y)
    {
        var unit = UnitFactory.Create(UnitDefinitionCatalog.Get(definition), FixedVector2.FromPixels(x * 32, y * 32), owner,
            new Guid(owner * 1000000 + x * 1000 + y, 0, 0, new byte[8]), 0);
        match.State.Map.AddEntity(unit);
        return unit;
    }

    /// <summary>Limits borrowed observation access to one explicit decision scope.</summary>
    private static void Inspect(HeadlessMatch match, Action<AiWorldView> inspect)
    {
        var scope = new AiDecisionScope();
        try { inspect(new AiWorldView(match.State, match.State.Production.Players[1], scope)); }
        finally { scope.Invalidate(); }
    }

    /// <summary>Registers a private real-model fixture.</summary>
    private sealed class Factory : IPlayerAiFactory
    {
        public string Id { get; } = "neon-improvement-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => Id;
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new Player(setup);
    }

    /// <summary>Exercises the same combat manager as the default bot.</summary>
    private sealed class Player : IPlayerAi
    {
        public int PlayerId { get; }
        public AiSkillProfile Profile { get; }
        public bool ReserveAll { get; set; }
        public CombatManager Manager { get; }
        /// <summary>Allows a higher-priority construction owner to reserve a visiting vehicle.</summary>
        public Player(AiPlayerSetup setup)
        {
            PlayerId = setup.PlayerId;
            Profile = AiSkillProfile.FromSkill(setup.Skill);
            Manager = new(NeonModelBundle.LoadEmbedded().CombatModel!, _ => ReserveAll);
        }
        /// <inheritdoc/>
        public void Prepare(AiWorldView world) => Manager.Prepare(world);
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands) => Manager.Decide(world, commands);
    }
}
