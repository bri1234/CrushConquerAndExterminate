using GameCoreLib.Entity;
using GameCoreLib.Headless;

namespace GameAi.EconomyModel.Validation;

/// <summary>Applies explicit depletion interventions outside the actor's permitted observation interface.</summary>
public static class ExplorationScenarioSetup
{
    /// <summary>Empties the chosen rig and patch, retaining the deployed structure and normal tanker behavior.</summary>
    public static void Deplete(HeadlessMatch match, Guid patchId)
    {
        var patch = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == patchId);
        patch.RestoreOilState(0, false);
        foreach (var rig in match.State.Map.Entities.OfType<Building>().Where(building => building.Id == patch.OccupyingExtractorId))
            rig.RestoreOilState(0, false);
    }
}
