using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Builds a fixed training-only budget/transport stress grid for Mechanoids.</summary>
internal static class MechanoidsStressCurriculum
{
    /// <summary>Varies two physical factors while preserving the original training task and map family.</summary>
    internal static EconomyHeadlessEpisode[] Create(HeadlessTrainingConfiguration configuration)
    {
        var original = configuration.Episodes();
        var cases = new List<EconomyHeadlessEpisode>();
        foreach (string category in new[] { "expansion-scarcity", "saving-urgent" })
        {
            var template = original.Training.Single(episode => episode.Faction == GameSpriteFaction.Mechanoids && episode.Category == category);
            foreach (int resources in new[] { 3500, 6500 })
            {
                foreach (int distance in new[] { 8, 12 })
                {
                    var episode = template with
                    {
                        Name = $"training-Mechanoids-stress-{category}-{resources}-{distance:D2}",
                        Seed = checked(configuration.ScenarioSeed + 100000 + cases.Count),
                        Resources = resources, SourceDistance = distance,
                    };
                    episode.Validate();
                    cases.Add(episode);
                }
            }
        }
        if (cases.Any(episode => original.Training.Concat(original.Validation).Concat(original.Evaluation)
            .Any(existing => existing.Seed == episode.Seed || existing.Name == episode.Name)))
        {
            throw new ArgumentException("Stress cases must use independent names and seeds.");
        }
        return cases.ToArray();
    }
}
