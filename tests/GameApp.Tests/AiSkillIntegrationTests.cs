using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks all deployed bot skill files through real match creation and snapshot restoration.</summary>
public sealed class AiSkillIntegrationTests
{
    /// <summary>Gets the production columns for the lobby's initial economy checks.</summary>
    public static IEnumerable<object[]> ProductionCases() =>
        SkillCases().Select(values => new[] { values[0], values[1], values[4], values[5] });

    /// <summary>Gets the skill values shared by headless and lobby integration checks.</summary>
    public static IEnumerable<object[]> SkillCases()
    {
        string[] bots = ["argon", "helium", "neon"];
        // Check production factors across all computer players.
        int[] costs = [150, 120, 100, 90, 75];
        int[] times = [120, 110, 100, 95, 85];
        int[] intervals = [2000, 1500, 1000, 500, 250];
        int[] commands = [4, 6, 8, 12, 16];
        // Helium uses the same command budget at every skill level.
        const int heliumCommands = 64;
        MultiplayerAiSkill[] skills = Enum.GetValues<MultiplayerAiSkill>();

        for (int bot = 0; bot < bots.Length; bot++)
        {
            for (int level = 0; level < skills.Length; level++)
            {
                int budget = bots[bot] == "helium" ? heliumCommands : commands[level];
                yield return [bots[bot], skills[level], intervals[level], budget, costs[level], times[level]];
            }
        }
    }

    /// <summary>Uses the same selected level for decisions and production and preserves factors in snapshots.</summary>
    [Theory]
    [MemberData(nameof(SkillCases))]
    public void HeadlessMatchUsesConfiguredSkill(string bot, MultiplayerAiSkill skill, int thinkMs,
        int commands, int costPercent, int timePercent)
    {
        var level = new GameLevel(new GameMap(100, 100));
        level.AddStartPosition(new StartPosition { PosX = 320, PosY = 320 });
        level.AddStartPosition(new StartPosition { PosX = 960, PosY = 960 });
        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [
            new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1, skill, new PlayerAiSelection(bot)),
            new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, 2),
        ]));

        IPlayerAi player = Assert.Single(match.ComputerPlayers);
        Assert.Equal(thinkMs * GameRules.TicksPerSecond / 1000, player.Profile.ThinkIntervalTicks);
        Assert.Equal(commands, player.Profile.CommandBudgetPerThink);
        Assert.Equal(skill, player.Profile.Skill);
        Assert.Equal(costPercent, match.State.Production.Players[1].ProductionCostPercent);
        Assert.Equal(timePercent, match.State.Production.Players[1].ProductionTimePercent);
        Assert.Equal(100, match.State.Production.Players[2].ProductionCostPercent);
        Assert.Equal(100, match.State.Production.Players[2].ProductionTimePercent);

        for (int tick = 0; tick <= player.Profile.ThinkIntervalTicks; tick++)
        {
            match.AdvanceTick();
        }
        HeadlessMatchResult result = match.CreateResult();
        Assert.Empty(result.AiFailures);
        Assert.Empty(result.DisabledPlayerIds);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(match.State));
        Assert.Equal(costPercent, restored.Production.Players[1].ProductionCostPercent);
        Assert.Equal(timePercent, restored.Production.Players[1].ProductionTimePercent);
        Assert.Equal(GameStateHasher.Compute(match.State), GameStateHasher.Compute(restored));
    }
}
