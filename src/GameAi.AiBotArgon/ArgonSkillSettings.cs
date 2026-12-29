using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon;

/// <summary>Adds Argon's strategic handicaps to the common skill settings.</summary>
public sealed class ArgonSkillSettings : AiSkillSettings
{
    /// <summary>Gets the maximum number of oil routes requested by the strategy.</summary>
    public required int MaxOilRoutes { get; init; }

    /// <summary>Gets the strategic upgrade limit; the camp standard retains its own prerequisites.</summary>
    public required int MaxUpgradeLevel { get; init; }

    /// <summary>Gets the army size at which growth stops and an attack is considered.</summary>
    public required int MaxArmyUnits { get; init; }

    /// <summary>Gets the maximum number of tankers requested per oil route.</summary>
    public required int MaxTankersPerRoute { get; init; }

    /// <summary>Gets the earliest strategic attack time in simulation minutes.</summary>
    public required int EarliestAttackMinutes { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        if (MaxOilRoutes <= 0 || MaxArmyUnits <= 0 || MaxTankersPerRoute <= 0 ||
            MaxUpgradeLevel < 0 || MaxUpgradeLevel > UpgradeEffectResolver.MaximumUpgradeLevel ||
            EarliestAttackMinutes < 0 || (long)EarliestAttackMinutes * 60 * GameRules.TicksPerSecond > int.MaxValue)
        {
            throw new InvalidDataException("Invalid Argon route, upgrade, army, tanker or attack-time limit.");
        }
    }

    /// <summary>Creates the existing strategy contract from the configured limits.</summary>
    public SkillHandicap ToHandicap() => new(MaxOilRoutes, MaxUpgradeLevel, MaxArmyUnits,
        MaxTankersPerRoute, checked(EarliestAttackMinutes * 60 * GameRules.TicksPerSecond));
}
