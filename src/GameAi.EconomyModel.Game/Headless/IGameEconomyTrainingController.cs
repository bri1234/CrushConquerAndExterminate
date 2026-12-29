using GameCoreLib.Ai;

namespace GameAi.EconomyModel.Game;

/// <summary>Reuses a live bot's opening, placement and gathering while keeping demand and spending under the training host.</summary>
public interface IGameEconomyTrainingController
{
    /// <summary>Gets the live bot's deterministic placement and site-clearance provider.</summary>
    IGameEconomyBuildingPlacement Placement { get; }

    /// <summary>Prepares player-local manager state.</summary>
    void Prepare(AiWorldView world);

    /// <summary>Runs the opening and returns whether economic decisions may proceed.</summary>
    bool BeginDecision(AiWorldView world, AiCommandIssuer commands);

    /// <summary>Runs gathering after the economic decision so movement shares the live command order.</summary>
    void EndDecision(AiWorldView world, AiCommandIssuer commands);
}
