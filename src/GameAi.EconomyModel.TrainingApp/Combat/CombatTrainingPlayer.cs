using GameAi.AiBotNeon.Combat;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Isolates tactical demonstrations from spending while preserving the ordinary manager lifecycle.</summary>
internal sealed class CombatTrainingPlayer(AiPlayerSetup setup, NeuralCombatModel model) : IPlayerAi
{
    public int PlayerId => setup.PlayerId;
    public AiSkillProfile Profile => AiSkillProfile.FromSkill(setup.Skill);
    internal CombatManager Manager { get; } = new(model, knowledge: new GameAi.AiBotNeon.Exploration.EnemyKnowledge());
    /// <inheritdoc/>
    public void Prepare(AiWorldView world) => Manager.Prepare(world);
    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands) => Manager.Decide(world, commands);
}
