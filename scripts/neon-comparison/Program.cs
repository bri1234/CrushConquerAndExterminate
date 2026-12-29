using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using GameAi.AiBotHelium;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using NeonComparison;

// Reuse the exact CLI, importer, recorder and simulation loop of GameHeadlessApp.
// This separate entry point adds an evaluation switch without changing either bot.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--check-exploration-decision", var decisionPath])
    return ExplorationDecisionCheck.Run(decisionPath);

bool learning = !args.Contains("--learning-off");
string? diagnosticsPath = null;
int diagnosticsIndex = Array.IndexOf(args, "--mission-diagnostics");
if (diagnosticsIndex >= 0)
{
    if (diagnosticsIndex + 1 >= args.Length)
        throw new ArgumentException("--mission-diagnostics requires an output path.");
    diagnosticsPath = args[diagnosticsIndex + 1];
    args = args.Where((_, index) => index != diagnosticsIndex && index != diagnosticsIndex + 1).ToArray();
}
PlayerAiCatalog.Register(new EvaluationNeonFactory(learning, diagnosticsPath));
PlayerAiCatalog.Register(new HeliumPlayerAiFactory());

// The existing runner is internal. Reflection avoids a new production API or a
// second implementation of its map setup and simulation loop for this experiment.
Assembly headless = Assembly.Load("GameHeadlessApp");
Type optionsType = headless.GetType("GameHeadlessApp.HeadlessCommandLineOptions", throwOnError: true)!;
object options = optionsType.GetMethod("Parse", BindingFlags.NonPublic | BindingFlags.Static)!
    .Invoke(null, [args.Where(argument => argument != "--learning-off")])!;
Type runnerType = headless.GetType("GameHeadlessApp.HeadlessMatchRunner", throwOnError: true)!;
object run = runnerType.GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [options])!;
var result = (HeadlessMatchResult)run.GetType().GetProperty("Result")!.GetValue(run)!;
var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
json.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
Console.WriteLine(JsonSerializer.Serialize(result, json));

object? determinism = run.GetType().GetProperty("Determinism")!.GetValue(run);
if (determinism is not null && determinism.GetType().GetProperty("FirstDifferenceTick")!.GetValue(determinism) is int tick)
{
    Console.Error.WriteLine($"Replay differs at tick {tick}.");
    return 3;
}

return result.Outcome == HeadlessMatchOutcome.Decided ? 0 : 2;
