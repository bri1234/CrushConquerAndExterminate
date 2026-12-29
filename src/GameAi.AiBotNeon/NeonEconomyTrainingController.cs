using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Gathering;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon;

/// <summary>Runs Neon's actual opening, placement and gathering inside isolated economic training matches.</summary>
public sealed class NeonEconomyTrainingController : IGameEconomyTrainingController
{
    private readonly OpeningManager _opening;
    private readonly GatheringManager _gathering;
    private readonly NeonBuildingPlacement _placement;

    /// <inheritdoc/>
    public IGameEconomyBuildingPlacement Placement => _placement;

    /// <summary>Creates manager state owned by one learner, independent of immutable network weights.</summary>
    public NeonEconomyTrainingController(int seed)
    {
        _opening = new(seed);
        _placement = new(_opening);
        _gathering = new(id => _opening.UnitsClearingHeadquartersSite.Contains(id) || _placement.ClearingUnitIds.Contains(id));
    }

    /// <inheritdoc/>
    public void Prepare(AiWorldView world)
    {
        _opening.Prepare(world);
        _gathering.Prepare(world);
    }

    /// <inheritdoc/>
    public bool BeginDecision(AiWorldView world, AiCommandIssuer commands)
    {
        _placement.BeginDecision(world.CurrentTick);
        _opening.Decide(world, commands);
        return _opening.CanRunEconomy(world);
    }

    /// <inheritdoc/>
    public void EndDecision(AiWorldView world, AiCommandIssuer commands) => _gathering.Decide(world, commands);
}
