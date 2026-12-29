namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Parses the named value options shared by training and diagnostic commands.</summary>
internal static class TrainingArguments
{
    /// <summary>Reads each allowed option once and checks the required options before loading any inputs.</summary>
    /// <param name="args">The command name followed by option and value pairs.</param>
    /// <param name="allowedOptions">The option names accepted by this command.</param>
    /// <param name="requiredOptions">The options that must be supplied.</param>
    internal static Dictionary<string, string> Parse(string[] args, string[] allowedOptions,
        params string[] requiredOptions)
    {
        if (args.Length == 0 || args.Length % 2 != 1)
        {
            throw new ArgumentException("Use a command followed by --name value pairs.");
        }

        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int index = 1; index < args.Length; index += 2)
        {
            string name = args[index];
            if (!allowedOptions.Contains(name, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Unknown option for {args[0]}: {name}");
            }

            string value = args[index + 1];
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException($"Option {name} requires a nonempty value.");
            }

            if (!options.TryAdd(name, value))
            {
                throw new ArgumentException($"Repeated option: {name}");
            }
        }

        foreach (string name in requiredOptions)
        {
            if (!options.ContainsKey(name))
            {
                throw new ArgumentException($"Required option is missing: {name}");
            }
        }

        return options;
    }

    /// <summary>Reads a command whose named options are all required.</summary>
    internal static Dictionary<string, string> ParseRequired(string[] args, params string[] optionNames) =>
        Parse(args, optionNames, optionNames);
}
