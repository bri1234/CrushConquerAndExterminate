using System.Numerics;
using System.Runtime.CompilerServices;
using GameAi.EconomyModel;
using ImGuiNET;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Shows totals and a chronological event log for the most recent simulation.</summary>
internal static class SimulationAnalysisTab
{
    private static readonly ConditionalWeakTable<SimulationOutcome, IReadOnlyList<EconomyEvent>> EventCache = new();

    /// <summary>Draws the current simulation's totals and event log, plus the last search score when available.</summary>
    public static void Draw(SimulationOutcome? simulation, SearchOutcome? search)
    {
        if (search is not null)
        {
            ImGui.TextUnformatted($"{(search.IsPartial ? "Stopped optimization" : "Last optimization")}: fulfillment {search.Result.Score.Fulfillment:0.###}, " +
                $"value {search.Result.Score.Value:N2}, evaluations {search.Result.Evaluations:N0}");
            ImGui.Separator();
        }

        if (simulation is null)
        {
            ImGui.TextDisabled("Run a build order in the Simulation tab to see its analysis.");
            return;
        }

        var model = simulation.Model;
        long spent = simulation.Scenario.InitialResources + model.TotalIncome - model.Resources;
        ImGui.TextUnformatted($"Scenario: {simulation.Scenario.Name} ({simulation.Faction})");
        ImGui.TextUnformatted($"Initial: {simulation.Scenario.InitialResources:N0}    Earned: {model.TotalIncome:N0} " +
            $"(oil {model.TankerIncome:N0}, passive {model.PassiveIncome:N0})");
        ImGui.TextUnformatted($"Spent: {spent:N0}    Remaining: {model.Resources:N0}    " +
            $"Produced units: {model.Units.Values.Sum(unit => unit.Produced):N0}");
        ImGui.TextUnformatted($"Completed build-order steps: {simulation.Steps.Count(step => step.CompletionTick is not null)} " +
            $"of {simulation.Steps.Count}    Final tick: {model.FinalTick}");

        if (simulation.Score is { } score)
        {
            ImGui.TextUnformatted($"Requirements: {(score.RequirementsMet ? "met" : "not met")}  |  Fulfillment: {score.Fulfillment:0.###}  |  Value: {score.Value:N2}");
        }
        else
        {
            ImGui.TextDisabled("No objective selected: simulation without evaluation.");
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Accepted orders and completed construction, upgrades, and units");
        DrawEvents(simulation);
    }

    /// <summary>Draws all model events in chronological order with faction-specific product names.</summary>
    private static void DrawEvents(SimulationOutcome outcome)
    {
        var events = EventCache.GetValue(outcome, BuildEvents);
        if (!ImGui.BeginTable("Economy events", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg |
            ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable, new Vector2(0, 0)))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Tick", ImGuiTableColumnFlags.WidthFixed, 80f);
        ImGui.TableSetupColumn("Event", ImGuiTableColumnFlags.WidthFixed, 150f);
        ImGui.TableSetupColumn("Product");
        ImGui.TableHeadersRow();

        foreach (var entry in events)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(entry.Tick.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(entry.Kind);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(entry.Product);
        }
        ImGui.EndTable();
    }

    /// <summary>Combines accepted commands and completions while distinguishing upgrades from new products.</summary>
    private static IReadOnlyList<EconomyEvent> BuildEvents(SimulationOutcome outcome)
    {
        var model = outcome.Model;
        var definitions = outcome.Definitions.Products;
        var buildings = model.Buildings.ToDictionary(building => building.Id);
        var roles = new Dictionary<int, string>();
        foreach (var role in outcome.Catalog.Roles)
        {
            if (!roles.TryGetValue(role.Value, out string? current) ||
                StringComparer.Ordinal.Compare(role.Key, current) < 0)
            {
                roles[role.Value] = role.Key;
            }
        }
        var started = new Dictionary<int, EconomyCommand>();
        foreach (EconomyCommand command in model.Commands)
        {
            if (command.OrderId != 0)
            {
                started.TryAdd(command.OrderId, command);
            }
        }

        var events = new List<EconomyEvent>();

        // Show the portable build-order role together with the faction-specific product name.
        string Label(int id)
        {
            string name = definitions.TryGetValue(id, out var product) ? product.Name : $"#{id}";
            return roles.TryGetValue(id, out string? role)
                ? name == id.ToString() ? role : $"{role} ({name})"
                : name;
        }

        foreach (var command in model.Commands)
        {
            if (command.Action.Kind is not (EconomyActionKind.Produce or EconomyActionKind.Upgrade or EconomyActionKind.Deploy))
            {
                continue;
            }

            int product = command.Action.Kind == EconomyActionKind.Upgrade
                ? buildings.GetValueOrDefault(command.Action.TargetId)?.DefinitionId ?? 0
                : command.Action.ProductId;
            string kind = command.Action.Kind switch
            {
                EconomyActionKind.Upgrade => "Upgrade started",
                EconomyActionKind.Deploy => "Deployment started",
                _ => "Production started",
            };
            events.Add(new(command.Tick, kind, Label(product)));
        }

        foreach (var completion in model.Completions)
        {
            bool upgrade = started.TryGetValue(completion.OrderId, out var command) &&
                command.Action.Kind == EconomyActionKind.Upgrade;
            var product = definitions[completion.ProductId];
            string kind = upgrade ? "Upgrade completed" : product.IsBuilding ? "Building completed" : "Unit completed";
            events.Add(new(completion.Tick, kind, Label(completion.ProductId)));
        }

        return events.OrderBy(entry => entry.Tick).ThenBy(entry => entry.Kind).ToArray();
    }

    /// <summary>One timestamped description in the analysis table.</summary>
    private sealed record EconomyEvent(int Tick, string Kind, string Product);
}
