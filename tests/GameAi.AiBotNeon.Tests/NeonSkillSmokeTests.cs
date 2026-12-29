using GameAi.AiBotNeon.Managers.Economy;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks real income and production under every configured skill, including the smallest command budget.</summary>
public sealed class NeonSkillSmokeTests
{
    /// <summary>Enumerates every faction and the five lobby difficulty levels.</summary>
    public static IEnumerable<object[]> Cases()
    {
        foreach (var faction in new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
            foreach (var skill in Enum.GetValues<MultiplayerAiSkill>())
                yield return [faction, skill];
    }

    /// <summary>The embedded default must establish a useful economy and manufacture military units without failures.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [MemberData(nameof(Cases))]
    public void EverySkillStartsAWorkingArmy(GameSpriteFaction faction, MultiplayerAiSkill skill)
    {
        var level = new GameLevel(new GameMap(128, 128));
        foreach (int home in new[] { 20, 100 })
        {
            level.AddStartPosition(new StartPosition { PosX = home * 32, PosY = home * 32 });
            level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((home + 12) * 32, (home + 6) * 32), 0, 16,
                new Guid(home, 0, 0, new byte[8])));
        }
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, faction, 1, skill, new PlayerAiSelection("neon")), new HeadlessPlayerSetup(2, faction, 2)])
            { Resources = 26000, RandomSeed = 21080101, StartingForce = HeadlessStartingForce.Standard,
                FogOfWarMode = MultiplayerFogOfWarMode.LineOfSight,
                StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 } });
        var player = (NeonPlayerAi)match.ComputerPlayers.Single();
        var economy = player.Commander.Managers.OfType<EconomyManager>().Single();
        var initial = match.State.Map.Entities.OfType<MobileEntity>().Select(unit => unit.Id).ToHashSet();
        Assert.True(NeonTestMatch.AdvanceUntil(match, () => match.State.Production.Players[1].EarnedResources > 0 &&
            match.State.Map.Entities.OfType<MobileEntity>().Any(unit => unit.OwnerId == 1 && !unit.IsDestroyed &&
                !initial.Contains(unit.Id) && Composition.ArmyCapabilities.IsCombatUnit(unit.DefinitionId)), 30000),
            $"{faction}/{skill} did not establish income and military production.");
        Assert.Empty(match.CreateResult().AiFailures);
        Assert.True(economy.AcceptedActions > 0);
        Assert.Empty(match.CreateResult().DisabledPlayerIds);
    }
}
