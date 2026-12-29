/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks combat timing through the shared simulation and actual headless matches.</summary>
public sealed class OriginalCombatClockTests
{
    /// <summary>The lightning tower fires on frame 27 and finishes after 65 combat steps in both directions.</summary>
    [Theory]
    [InlineData(64, 336, 176)]
    [InlineData(128, 176, 336)]
    public void LightningTowerHasTheOriginalWindup(byte angle, int targetX, int targetY)
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(781);
        var tower = (Tower)StructureFactory.Create(BuildingDefinitionCatalog.Get(114),
            FixedVector2.FromPixels(176, 176), 1);
        tower.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        tower.SecondarySprite!.Angle = angle;
        var victim = new Vehicle(FixedVector2.FromPixels(targetX, targetY), 1_000_000, 2, 48, 237);
        map.AddEntity(tower);
        map.AddEntity(victim);
        tower.TargetEntityId = victim.Id;
        var combat = new CombatSystem(map);
        for (int tick = 1; tick <= 37; tick++)
        {
            combat.AdvanceTick();
            Assert.Equal(0u, tower.ShotSequence);
        }
        combat.AdvanceTick();
        Assert.Equal(1u, tower.ShotSequence);
        for (int tick = 39; tick <= 44; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.False(tower.IsFiring);
        Assert.True(tower.AttackCooldownSteps > 0);
        Assert.True(victim.HitPoints < victim.MaximumHitPoints);
    }

    /// <summary>Repeated short delays retain their fractional simulation ticks, at every veteran rank.</summary>
    [Theory]
    [InlineData(0, 11)]
    [InlineData(1, 10)]
    [InlineData(2, 8)]
    public void SustainedFireMatchesOriginalTimelineWithoutAccumulatedRounding(int rank, int reloadSteps)
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(781);
        Vehicle attacker = AddBehemoth(map, rank);
        attacker.AssignGroundAttack(FixedVector2.FromPixels(336, 176));
        var combat = new CombatSystem(map);
        var expectedShotSteps = new List<int>();
        int start = 1;
        for (int volley = 0; start <= 900; volley++)
        {
            // Frames 0, 2, 4 and 7: three gun shots, then two simultaneous rockets.
            expectedShotSteps.AddRange([start, start + 4, start + 7, start + 12, start + 12]);
            start += 16 + (volley % 10 == 9 ? reloadSteps : 1);
        }
        for (int tick = 1; tick <= 600; tick++)
        {
            combat.AdvanceTick();
            Assert.Equal((uint)expectedShotSteps.Count(step => step <= tick * 3 / 2), attacker.ShotSequence);
            Assert.Equal(tick % 2 == 0 ? 0 : 10, attacker.CombatStepRemainder);
        }
    }

    /// <summary>The module table has shared blocks, including all three LTA variants.</summary>
    [Theory]
    [InlineData(133, 30)]
    [InlineData(134, 31)]
    [InlineData(135, 32)]
    public void SharedModuleBlocksSupplyTheirActualFiringRate(int chassis, int weapon)
    {
        Assert.Equal(4, MuzzleCatalog.GetFiringDurationSteps(chassis, 0, weapon, 64));
    }

    /// <summary>Frame selection reads combat state and ignores wall time without mutating snapshots.</summary>
    [Fact]
    public void FiringRendererReadsTheSimulationClock()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 781);
        var map = new GameMap(40, 40);
        state.AttachGameplayMap(map);
        Vehicle attacker = AddBehemoth(map, 0);
        attacker.AssignGroundAttack(FixedVector2.FromPixels(336, 176));
        var animation = new GameSpriteAnimation(0, 0, 0x10000000, 0,
            Enumerable.Range(0, 9).Select(frame => new GameSpriteFrame(frame,
                new Rectangle(0, 0, 1, 1), 0, 0, [], [], GameSpritePaletteBinding.LpkDefault, ["test"])));
        var sprite = new GameSprite(248, "Mount", GameSpriteCategory.Other, GameSpriteFaction.None,
            [animation], [], new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>());
        int[] expectedFrames = [0, 1, 1, 2, 3, 4, 5, 6, 7, 8, 8, 0];
        for (int tick = 1; tick <= expectedFrames.Length; tick++)
        {
            state.ApplyTick(tick, []);
            ulong before = GameStateHasher.Compute(state);
            foreach (TimeSpan time in new[] { TimeSpan.Zero, TimeSpan.FromHours(5) })
            {
                Assert.Same(animation.Frames[expectedFrames[tick - 1]], LegacyFrameSelection.GetFrame(
                    sprite, 0, -1, 0, 0, attacker, "secondary", time, useMobdTiming: true));
            }
            Assert.Equal(before, GameStateHasher.Compute(state));
        }
    }

    /// <summary>Real headless combat damages its target and agrees with a restored lockstep state each tick.</summary>
    [Fact]
    public void HeadlessDamageAndSnapshotContinuationUseTheSameClock()
    {
        var level = new GameLevel(new GameMap(100, 100));
        for (int index = 0; index < GameRules.MaximumPlayerCount; index++)
        {
            level.AddStartPosition(new StartPosition { PosX = 320 + index % 4 * 640, PosY = 320 + index / 4 * 1280 });
        }
        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1),
             new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, 2)])
        {
            RandomSeed = 781
        });
        Vehicle attacker = AddBehemoth(match.State.Map, 0);
        var victim = new Vehicle(FixedVector2.FromPixels(336, 176), 1_000_000, 2, 48, 237);
        match.State.Map.AddEntity(victim);
        attacker.AssignGroundAttack(victim.Position);
        match.AdvanceTick();
        Assert.Equal(10, attacker.CombatStepRemainder);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(match.State));
        for (int tick = 2; tick <= 80; tick++)
        {
            match.AdvanceTick();
            restored.ApplyTick(tick, []);
            Assert.Equal(GameStateHasher.Compute(match.State), GameStateHasher.Compute(restored));
        }
        Assert.True(victim.HitPoints < victim.MaximumHitPoints);
        Assert.True(attacker.ShotSequence > 5);
    }

    /// <summary>Creates a stationary shooter whose mounted weapon already points east.</summary>
    private static Vehicle AddBehemoth(GameMap map, int rank)
    {
        var attacker = new Vehicle(FixedVector2.FromPixels(176, 176), 1200, 1, 57, 230)
        {
            SecondarySprite = new SecondarySpriteState(248) { Angle = 64, Direction = 4 },
        };
        attacker.RestorePersistentState(new Guid("11111111-1111-1111-1111-111111111111"));
        attacker.RestoreCombatState(0, 0, 0, veteranRank: rank);
        map.AddEntity(attacker);
        return attacker;
    }
}
