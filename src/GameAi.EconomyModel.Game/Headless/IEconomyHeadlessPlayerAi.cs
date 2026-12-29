using GameCoreLib.Ai;

namespace GameAi.EconomyModel.Game;

/// <summary>Economic execution diagnostics shared by scripted-demand and learned-strategy headless hosts.</summary>
public interface IEconomyHeadlessPlayerAi : IPlayerAi
{
    /// <summary>Gets accepted economic submissions.</summary>
    int Actions { get; }
    /// <summary>Gets rejected economic submissions and failed effects.</summary>
    int Rejections { get; }
    /// <summary>Gets the most recent detached economic decision context.</summary>
    EconomyDecisionContext? LastContext { get; }
}
