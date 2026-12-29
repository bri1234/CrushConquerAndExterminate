using GameAi.EconomyModel.TrainingApp;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks command routing without running training or creating artifacts.</summary>
public sealed class TrainingCommandTests
{
    /// <summary>Every advertised command resolves to one handler in help order.</summary>
    [Fact]
    public void HelpListsEachCommandOnce()
    {
        using var output = new StringWriter();
        TrainingCommand.WriteHelp(output);
        using var lines = new StringReader(output.ToString());
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (TrainingCommand command in TrainingCommand.All)
        {
            Assert.True(names.Add(command.Name));
            Assert.Equal($"{command.Name} {command.Usage}", lines.ReadLine());
            Assert.Equal(command.Handler, TrainingCommand.Resolve(command.Name));
        }

        Assert.Equal("Output directories must be new or empty.", lines.ReadLine());
        Assert.Null(lines.ReadLine());
    }

    /// <summary>Grouped names share a handler, while exact matches override each family fallback.</summary>
    [Theory]
    [InlineData("combat-train", "combat-evaluate", "composition-train")]
    [InlineData("neon-specialists", "neon-memory", "neon-report")]
    [InlineData("headless-train", "headless-unknown", "headless-recover")]
    [InlineData("strategy-train", "strategy-unknown", "strategy-correct")]
    [InlineData("train", "unknown", "strategy-train")]
    public void RoutesByExactNameBeforeFallback(string first, string related, string different)
    {
        Assert.Equal(TrainingCommand.Resolve(first), TrainingCommand.Resolve(related));
        Assert.NotEqual(TrainingCommand.Resolve(first), TrainingCommand.Resolve(different));
    }

    /// <summary>Bad arguments reach the original strict parsers.</summary>
    [Theory]
    [InlineData("unknown")]
    [InlineData("headless-unknown")]
    [InlineData("strategy-unknown")]
    [InlineData("evaluate")]
    [InlineData("neon-widen")]
    public void InvalidCommandsFailBeforeWritingOutput(string name) =>
        Assert.Throws<ArgumentException>(() => TrainingCommand.Execute([name], CancellationToken.None));

    /// <summary>Cancellation reaches the entry point even for synchronous handlers.</summary>
    [Fact]
    public void CancellationPreventsDispatch() =>
        Assert.Throws<OperationCanceledException>(() =>
            TrainingCommand.Execute(["neon-widen"], new CancellationToken(canceled: true)));
}
