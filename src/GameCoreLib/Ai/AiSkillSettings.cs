using GameCoreLib.Multiplayer.Lobby;

namespace GameCoreLib.Ai;

/// <summary>Defines one bot's decision rate and production factors for a lobby skill level.</summary>
public class AiSkillSettings
{
    /// <summary>Gets the interval between decisions in milliseconds.</summary>
    public required int ThinkMs { get; init; }

    /// <summary>Gets the maximum number of commands per decision.</summary>
    public required int Commands { get; init; }

    /// <summary>Gets production costs as a percentage of normal costs.</summary>
    public required int CostPercent { get; init; }

    /// <summary>Gets production durations as a percentage of normal durations.</summary>
    public required int TimePercent { get; init; }

    /// <summary>Rejects invalid settings and intervals that cannot be represented by whole simulation ticks.</summary>
    public virtual void Validate()
    {
        long ticks = (long)ThinkMs * GameRules.TicksPerSecond;
        if (ThinkMs <= 0 || ticks % 1000 != 0 || ticks / 1000 > int.MaxValue)
        {
            throw new InvalidDataException("thinkMs must be positive and represent a whole number of simulation ticks.");
        }

        if (Commands <= 0 || CostPercent <= 0 || TimePercent <= 0)
        {
            throw new InvalidDataException("commands, costPercent and timePercent must be positive integers.");
        }
    }

    /// <summary>Converts the configured interval to the profile used by the AI director.</summary>
    public AiSkillProfile ToProfile(MultiplayerAiSkill skill) =>
        new(skill, checked((int)((long)ThinkMs * GameRules.TicksPerSecond / 1000)), Commands);

    /// <summary>Provides normal production for scripted and test factories without a settings file.</summary>
    public static AiSkillSettings Default(MultiplayerAiSkill skill)
    {
        AiSkillProfile profile = AiSkillProfile.FromSkill(skill);
        return new AiSkillSettings
        {
            ThinkMs = profile.ThinkIntervalTicks * 1000 / GameRules.TicksPerSecond,
            Commands = profile.CommandBudgetPerThink,
            CostPercent = 100,
            TimePercent = 100,
        };
    }
}
