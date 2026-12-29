using GameCoreLib.Headless;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Shadow feature measured only from currently visible forces. It never changes live scores.</summary>
internal sealed record BalanceChange(int Tick, double Share, double Change, GameAi.AiBotNeon.Combat.CombatAction Action);

/// <summary>Functional results and replay identity, with explicit losses and failed commands.</summary>
internal sealed record CombatRunResult(CombatEpisode Episode, HeadlessMatchResult Match,
    Dictionary<string, int> Actions, int RejectedCommands, int AcceptedCommands, int StalledTargets,
    double RetreatDistance, int? FirstAttackTick, int? FirstDefenseTick, int? FirstRetreatTick,
    IReadOnlyList<GameAi.AiBotNeon.Combat.CombatChoice> InitialChoices, int InitialSelection, string DecisionSha256)
{
    public IReadOnlyList<BalanceChange> BalanceChanges { get; init; } = [];

    public bool Passed => Match.AiFailures.Count == 0 && RejectedCommands == 0 && Episode.Kind switch
    {
        "reengage" => FirstRetreatTick <= 160 && RetreatDistance >= 4 && FirstAttackTick is >= 400 and <= 1000,
        "retreat" => FirstRetreatTick <= 160 && RetreatDistance >= 4,
        "defense" => FirstDefenseTick <= 160 && Match.Players.Single(player => player.PlayerId == 2).Losses > 0,
        "attack" => FirstAttackTick <= 160 && Match.Players.Single(player => player.PlayerId == 2).Losses > 0,
        "ambush" => FirstRetreatTick is >= 240 and <= 400,
        "mixed" or "economic" => FirstAttackTick is not null && Match.Players.Single(player => player.PlayerId == 2).Losses > 0,
        "air" => AirResponsePassed(),
        "endgame" => FirstAttackTick <= 160 && Match.Players.Single(player => player.PlayerId == 2).Losses > 0,
        "camp" or "opening" => Match.WinningPlayerIds.Contains(1),
        _ => false,
    };

    /// <summary>Requires withdrawal from locally superior aircraft, or an effective attack when the initial force can engage.</summary>
    private bool AirResponsePassed()
    {
        var attacks = InitialChoices.Where(choice => choice.Action == GameAi.AiBotNeon.Combat.CombatAction.AttackUnit &&
            choice.Features[GameAi.AiBotNeon.Combat.CombatFeatures.EnemyAircraft] > 0).ToArray();
        bool outmatched = attacks.Length > 0 && attacks.All(choice =>
            choice.Features[GameAi.AiBotNeon.Combat.CombatFeatures.LocalPowerShare] < 0.5);
        return outmatched ? FirstRetreatTick <= 160 && RetreatDistance >= 4 && Match.Players.Single(player => player.PlayerId == 1).Losses == 0
            : FirstAttackTick is not null && Match.Players.Single(player => player.PlayerId == 2).Losses > 0;
    }
}
