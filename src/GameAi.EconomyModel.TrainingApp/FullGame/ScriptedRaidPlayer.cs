using GameCoreLib.Ai;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Runs a declared ground raid at a public start position using only permitted targeting information.</summary>
internal sealed class ScriptedRaidPlayer(AiPlayerSetup setup, FixedVector2 destination, int raidTick) : IPlayerAi
{
    public int PlayerId => setup.PlayerId;
    public AiSkillProfile Profile { get; } = AiSkillProfile.FromSkill(setup.Skill);

    /// <summary>Moves registered reinforcements toward the objective, attacking only currently visible enemies.</summary>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        if (world.CurrentTick < raidTick || world.CurrentTick % 80 != 0) return;
        var units = world.OwnUnitObservations.Where(unit => unit.Id.ToByteArray()[3] == 0x70).Select(unit => unit.Id).ToArray();
        var target = world.VisibleEnemyUnitObservations.Select(unit => unit.Id)
            .Concat(world.VisibleEnemyStructureObservations.Select(building => building.Id)).FirstOrDefault();
        if (target != Guid.Empty) commands.AttackGroup(units, target);
        else commands.MoveGroup(units, destination);
    }
}
