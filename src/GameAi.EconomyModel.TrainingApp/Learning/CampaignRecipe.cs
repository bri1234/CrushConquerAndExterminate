using GameAi.AiBotNeon.Models;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Recreates a selected pair of residual networks without rerunning training games.</summary>
internal sealed record CampaignRecipe(string Reference, OutcomeStudy.Adjustment Combat, CampaignStudy.Gains Army, string Candidate)
{
    /// <summary>Verifies the starting and final manifest hashes. The output is an ordinary offline Neon bundle.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--recipe", "--output");
        var recipe = ExperienceStore.Read<CampaignRecipe>(options["--recipe"]);
        var source = NeonModelBundle.LoadEmbedded();
        if (recipe.Reference != source.Id) throw new InvalidDataException("This recipe requires a different embedded bundle.");
        token.ThrowIfCancellationRequested();
        string path = options["--output"];
        ExperimentDirectory.Create(path);
        string parent = Path.Combine(path, "parent");
        Directory.CreateDirectory(parent);
        CombatContinuation.Save(parent, source, OutcomeStudy.Adapt(source.CombatModel!, recipe.Combat));
        var origin = NeonModelBundle.Load(Path.Combine(parent, "bundle.json"));
        var model = CampaignStudy.Build(path, origin, recipe.Army);
        if (model.Id != recipe.Candidate) throw new InvalidDataException("Export differs from the selected checkpoint.");
        Console.WriteLine(model.Id);
    }
}
