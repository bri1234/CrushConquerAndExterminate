using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameAi.BuildOrder;

/// <summary>Reads and writes build orders in the JSON format <c>build-order-2</c>.</summary>
public static class BuildOrderFormat
{
    /// <summary>The schema identifier every build-order file carries.</summary>
    public const string Schema = "build-order-2";

    private const string WaitToken = "Wait", CreditPrefix = "Credit:", LimitPrefix = "Limit:", UpgradePrefix = "Upgrade:";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Reads object steps and legacy string tokens, resolving product names against the catalog.</summary>
    public static BuildOrderStrategy Read(string json, BuildOrderCatalog catalog)
    {
        var file = JsonSerializer.Deserialize<BuildOrderFile>(json, Options) ?? throw new InvalidDataException("The build order is empty.");
        if (file.Schema != Schema)
        {
            throw new InvalidDataException($"Expected the schema {Schema}.");
        }

        var steps = file.Steps.SelectMany(entry => entry.ValueKind == JsonValueKind.String
            ? Expand(entry.GetString()!, catalog) : [ParseStep(entry, catalog)]).ToArray();
        var sustain = file.Sustain.Select(token => Product(token, catalog, token)).Select(product => product.IsBuilding
            ? throw new InvalidDataException($"Sustain entries must be units: {product.Id}.") : product.Id).ToArray();
        try
        {
            return new(steps, sustain, file.Credit, file.MaxOrdersPerProducer);
        }
        catch (ArgumentException error) { throw new InvalidDataException(error.Message, error); }
    }

    /// <summary>Writes readable step objects, preferring role names over definition identifiers.</summary>
    public static string Write(BuildOrderStrategy strategy, BuildOrderCatalog catalog)
    {
        var names = Names(catalog);
        return JsonSerializer.Serialize(new
        {
            Schema = Schema,
            Credit = strategy.Credit,
            MaxOrdersPerProducer = strategy.MaxOrdersPerProducer,
            Steps = strategy.Steps.Select(step => WriteStep(step, names)).ToArray(),
            Sustain = strategy.Sustain.Select(id => Name(id, names)).ToArray(),
        }, Options);
    }

    /// <summary>Reads one object entry, checking that it describes exactly one action.</summary>
    private static BuildStep ParseStep(JsonElement entry, BuildOrderCatalog catalog)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Build-order steps must be objects.");
        }

        var fields = entry.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        string[] actions = ["Build", "Produce", "Deploy", "Upgrade", "WaitFor", "SetCredit", "SetOrderLimit"];
        var chosen = actions.Where(fields.ContainsKey).ToArray();
        if (chosen.Length != 1)
        {
            throw new InvalidDataException("A build-order step must name exactly one action.");
        }

        string action = chosen[0];
        string[] allowed = action switch
        {
            "Build" => ["Build", "UntilCount"],
            "Produce" => ["Produce", "UntilCount"],
            "Deploy" => ["Deploy", "UntilCount"],
            "Upgrade" => ["Upgrade", "ToLevel", "Buildings"],
            _ => [action],
        };
        if (fields.Keys.Any(key => !allowed.Contains(key)))
        {
            throw new InvalidDataException($"Unknown field in {action} step.");
        }

        if (action == "WaitFor")
        {
            return fields[action].ValueKind == JsonValueKind.String && fields[action].GetString() == "PreviousSteps"
                ? new(BuildStepKind.Wait, 0) : throw new InvalidDataException("WaitFor must be PreviousSteps.");
        }

        if (action is "SetCredit" or "SetOrderLimit")
        {
            return new(action == "SetCredit" ? BuildStepKind.Credit : BuildStepKind.Limit, Integer(fields[action], action));
        }

        string productName = String(fields[action], action);
        var product = Product(productName, catalog, productName);
        bool hasTarget = fields.TryGetValue(action == "Upgrade" ? "ToLevel" : "UntilCount", out var targetField);
        int target = hasTarget ? Integer(targetField, action) : 0;
        if (hasTarget && target < 1)
        {
            throw new InvalidDataException($"The target of {action} must be positive.");
        }

        if (action == "Upgrade")
        {
            if (!product.IsBuilding)
            {
                throw new InvalidDataException($"Only buildings can be upgraded: {productName}.");
            }

            int buildings = fields.TryGetValue("Buildings", out var buildingsField) ? Integer(buildingsField, "Buildings") : 1;
            if (buildings < 1)
            {
                throw new InvalidDataException("The number of buildings of an upgrade must be positive.");
            }

            return new(BuildStepKind.Upgrade, product.Id, target, buildings);
        }
        if (action == "Build" && (!product.IsBuilding || product.IsExtractor) ||
            action == "Produce" && product.IsBuilding || action == "Deploy" && !product.IsExtractor)
        {
            throw new InvalidDataException($"{action} does not match {productName}.");
        }

        return new(action == "Build" ? BuildStepKind.Building : action == "Deploy" ? BuildStepKind.Extractor : BuildStepKind.Unit,
            product.Id, target);
    }

    /// <summary>Writes one step object, preserving explicit targets and the number of upgraded buildings.</summary>
    private static Dictionary<string, object> WriteStep(BuildStep step, Dictionary<int, string> names)
    {
        var fields = new Dictionary<string, object>();
        switch (step.Kind)
        {
            case BuildStepKind.Wait:
                fields["WaitFor"] = "PreviousSteps";
                break;
            case BuildStepKind.Credit:
                fields["SetCredit"] = step.Value;
                break;
            case BuildStepKind.Limit:
                fields["SetOrderLimit"] = step.Value;
                break;
            case BuildStepKind.Upgrade:
                fields["Upgrade"] = Name(step.Value, names);
                if (step.TargetCount > 0)
                {
                    fields["ToLevel"] = step.TargetCount;
                }

                if (step.Buildings > 1)
                {
                    fields["Buildings"] = step.Buildings;
                }

                break;
            default:
                fields[step.Kind == BuildStepKind.Unit ? "Produce" : step.Kind == BuildStepKind.Extractor ? "Deploy" : "Build"] = Name(step.Value, names);
                if (step.TargetCount > 0)
                {
                    fields["UntilCount"] = step.TargetCount;
                }

                break;
        }
        return fields;
    }

    /// <summary>Reads a JSON string field.</summary>
    private static string String(JsonElement value, string field) => value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : throw new InvalidDataException($"{field} must be a nonempty string.");

    /// <summary>Reads a JSON integer field.</summary>
    private static int Integer(JsonElement value, string field) => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
        ? number : throw new InvalidDataException($"{field} must be an integer.");

    /// <summary>Parses one token of the step list, expanding <c>token*n</c> into n copies.</summary>
    private static IEnumerable<BuildStep> Expand(string token, BuildOrderCatalog catalog)
    {
        int star = token.LastIndexOf('*');
        if (star < 0)
        {
            return [ParseToken(token, catalog)];
        }

        if (!int.TryParse(token[(star + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1)
        {
            throw new InvalidDataException($"Invalid repetition: {token}.");
        }

        var step = ParseToken(token[..star], catalog);
        if (!step.IsStep)
        {
            throw new InvalidDataException($"Repetition is only allowed for steps: {token}.");
        }

        return Enumerable.Repeat(step, count);
    }

    /// <summary>Resolves one token without repetition shorthand, such as <c>Tanker</c>, <c>Upgrade:VehicleFactory</c> or <c>Wait</c>.</summary>
    /// <exception cref="InvalidDataException">The token is unknown or malformed.</exception>
    public static BuildStep ParseToken(string token, BuildOrderCatalog catalog)
    {
        if (token == WaitToken)
        {
            return new(BuildStepKind.Wait, 0);
        }

        if (token.StartsWith(CreditPrefix, StringComparison.Ordinal))
        {
            return new(BuildStepKind.Credit, Number(token[CreditPrefix.Length..], token));
        }

        if (token.StartsWith(LimitPrefix, StringComparison.Ordinal))
        {
            return new(BuildStepKind.Limit, Number(token[LimitPrefix.Length..], token));
        }

        if (token.StartsWith(UpgradePrefix, StringComparison.Ordinal))
        {
            var building = Product(token[UpgradePrefix.Length..], catalog, token);
            return building.IsBuilding ? new(BuildStepKind.Upgrade, building.Id) : throw new InvalidDataException($"Only buildings can be upgraded: {token}.");
        }
        var product = Product(token, catalog, token);
        return new(product.IsExtractor ? BuildStepKind.Extractor : product.IsBuilding ? BuildStepKind.Building : BuildStepKind.Unit, product.Id);
    }

    /// <summary>Resolves a role name or a definition identifier.</summary>
    private static BuildOrderProduct Product(string name, BuildOrderCatalog catalog, string token) =>
        (catalog.Roles.TryGetValue(name, out int id) || int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out id)) &&
        catalog.Products.TryGetValue(id, out var product) ? product : throw new InvalidDataException($"Unknown build-order token: {token}.");

    /// <summary>Parses a signed parameter value.</summary>
    private static int Number(string text, string token) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? value
            : throw new InvalidDataException($"Invalid parameter value: {token}.");

    /// <summary>Formats one entry as a token without repetition shorthand, preferring role names.</summary>
    public static string WriteToken(BuildStep step, BuildOrderCatalog catalog) => Token(step, Names(catalog));

    /// <summary>Formats one resolved step for progress displays, including its count, level and number of upgraded buildings.</summary>
    public static string DescribeStep(BuildStep step, BuildOrderCatalog catalog)
    {
        string name = step.IsStep ? Name(step.Value, Names(catalog)) : "";
        return step.Kind switch
        {
            BuildStepKind.Building => $"Build {name}{(step.TargetCount > 1 ? $" (count {step.TargetCount})" : "")}",
            BuildStepKind.Unit => $"Produce {name}{(step.TargetCount > 1 ? $" (count {step.TargetCount})" : "")}",
            BuildStepKind.Extractor => $"Deploy {name}{(step.TargetCount > 1 ? $" (count {step.TargetCount})" : "")}",
            BuildStepKind.Upgrade => $"Upgrade {name}{(step.TargetCount > 0 ? $" to level {step.TargetCount}" : "")}{(step.Buildings > 1 ? $" ({step.Buildings} buildings)" : "")}",
            BuildStepKind.Wait => "Wait for previous steps",
            BuildStepKind.Credit => $"Set credit to {step.Value}",
            BuildStepKind.Limit => $"Set order limit to {step.Value}",
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };
    }

    /// <summary>Maps every definition that has a role to its alphabetically first role name.</summary>
    private static Dictionary<int, string> Names(BuildOrderCatalog catalog)
    {
        var names = new Dictionary<int, string>();
        foreach (var role in catalog.Roles)
        {
            if (!names.TryGetValue(role.Value, out string? current) ||
                StringComparer.Ordinal.Compare(role.Key, current) < 0)
            {
                names[role.Value] = role.Key;
            }
        }
        return names;
    }

    /// <summary>Formats one entry as a token.</summary>
    private static string Token(BuildStep step, Dictionary<int, string> names) => step.Kind switch
    {
        BuildStepKind.Wait => WaitToken,
        BuildStepKind.Credit => CreditPrefix + step.Value.ToString(CultureInfo.InvariantCulture),
        BuildStepKind.Limit => LimitPrefix + step.Value.ToString(CultureInfo.InvariantCulture),
        BuildStepKind.Upgrade => UpgradePrefix + Name(step.Value, names),
        _ => Name(step.Value, names),
    };

    /// <summary>Uses the role name of a definition when one exists.</summary>
    private static string Name(int id, Dictionary<int, string> names) =>
        names.TryGetValue(id, out var name) ? name : id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Serialized file layout.</summary>
    private sealed record BuildOrderFile
    {
        public string Schema { get; init; } = "";
        public int Credit
        {
            get; init;
        }
        public int MaxOrdersPerProducer { get; init; } = 1;
        public JsonElement[] Steps { get; init; } = [];
        public string[] Sustain { get; init; } = [];
    }
}
