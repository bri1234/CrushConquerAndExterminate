using System.Numerics;
using System.Text.Json;
using GameAi.BuildOrder;
using GameCoreLib.SpriteFiles;
using GameToolsUi;
using ImGuiNET;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Lets the user select a faction, scenario, and build order and inspect one model run.</summary>
internal sealed class SimulationTab : IDisposable
{
    private readonly SimulationSession _session = new();
    private string _scenarioFile = Path.Combine(AppContext.BaseDirectory, "Configuration", "economy-scenario-variant1.json");
    private string _strategyFile = Path.Combine(AppContext.BaseDirectory, "Configuration", "economy-build-order-variant1.json");
    private string _objectiveFile = "";
    private GameSpriteFaction _faction = GameSpriteFaction.Mechanoids;

    /// <summary>Gets whether the selected simulation is still running.</summary>
    public bool IsBusy => _session.IsBusy;

    /// <summary>Gets the last successful simulation for the analysis tab.</summary>
    public SimulationOutcome? Outcome => _session.Outcome;

    /// <summary>Polls the worker for a completed simulation.</summary>
    public void Poll() => _session.Poll();

    /// <summary>Requests cancellation of the running simulation.</summary>
    public void Stop() => _session.Stop();

    /// <summary>Draws file selection, run controls, a resource chart, and the build-step timeline.</summary>
    public void Draw(bool closing, ImGuiFileDialog fileDialog)
    {
        ImGui.TextUnformatted("Simulate a build order with the selected faction and scenario.");
        ImGui.BeginDisabled(closing || IsBusy);
        DrawFileInput("Scenario JSON", "Scenario and time limit for this simulation.",
            _scenarioFile, value => _scenarioFile = value, fileDialog);
        DrawFileInput("Build order JSON", "Build order to simulate.",
            _strategyFile, value => _strategyFile = value, fileDialog);
        DrawFileInput("Objective JSON (optional)", "Optional objective used to score the result.",
            _objectiveFile, value => _objectiveFile = value, fileDialog);
        if (!string.IsNullOrWhiteSpace(_objectiveFile))
        {
            bool remove = ImGui.SmallButton("Remove objective");
            UiTooltip.Show("Run without scoring an objective.");
            if (remove)
            {
                _objectiveFile = "";
            }
        }
        ImGui.TextDisabled("Runs until the scenario time limit. An objective adds a score at that time.");

        FactionSelector.Draw(ref _faction);

        if (ImGui.Button("Run simulation"))
        {
            _session.Start(_scenarioFile, _strategyFile, _faction, _objectiveFile);
        }

        UiTooltip.Show("Run the selected build order until the scenario time limit.");
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!IsBusy);
        if (ImGui.Button("Stop simulation"))
        {
            Stop();
        }

        UiTooltip.Show("Stop the current simulation.");
        ImGui.EndDisabled();

        ImGui.TextUnformatted($"Status: {_session.Status}");
        if (_session.Error is { } error)
        {
            ImGui.TextColored(new Vector4(1, 0.45f, 0.4f, 1), error);
        }

        if (Outcome is not { } outcome)
        {
            return;
        }

        ImGui.SameLine();
        if (ImGui.Button("Save run JSON..."))
        {
            SaveRun(outcome, fileDialog);
        }

        UiTooltip.Show("Save the simulated economy, build order, and score as JSON.");

        ImGui.Separator();
        ImGui.BeginChild("Simulation results", Vector2.Zero, ImGuiChildFlags.Borders);
        ImGui.TextUnformatted($"{outcome.Scenario.Name}  |  {outcome.Faction}  |  Final tick: {outcome.Model.FinalTick}");
        ImGui.TextUnformatted($"Resources: {outcome.Model.Resources:N0}    Total earned: {outcome.Model.TotalIncome:N0} " +
            $"(oil: {outcome.Model.TankerIncome:N0}, passive: {outcome.Model.PassiveIncome:N0})");
        if (outcome.Score is { } score)
        {
            ImGui.TextUnformatted($"Requirements: {(score.RequirementsMet ? "met" : "not met")}  |  Fulfillment: {score.Fulfillment:0.###}  |  Value: {score.Value:N2}");
        }
        else
        {
            ImGui.TextDisabled("No objective selected: simulation without evaluation.");
        }

        EconomyTimelineChart.Draw(outcome);
        ImGui.EndChild();
    }

    /// <summary>Draws an editable path and a file chooser for one JSON input.</summary>
    internal static void DrawFileInput(string label, string explanation, string path, Action<string> setPath, ImGuiFileDialog fileDialog)
    {
        ImGui.PushID(label);
        ImGui.TextUnformatted(label);
        string edited = path;
        ImGui.SetNextItemWidth(-110f);
        if (ImGui.InputText("##Path", ref edited, 4096))
        {
            setPath(edited);
        }

        UiTooltip.Show(explanation);
        ImGui.SameLine();
        if (ImGui.Button("Browse..."))
        {
            fileDialog.Open(FileDialogMode.Open, path, setPath);
        }

        UiTooltip.Show($"Choose a {label.ToLowerInvariant()} file.");
        ImGui.PopID();
    }

    /// <summary>Saves the model result with its normalized build order and step timestamps.</summary>
    private static void SaveRun(SimulationOutcome outcome, ImGuiFileDialog fileDialog)
    {
        using var strategy = JsonDocument.Parse(BuildOrderFormat.Write(outcome.Strategy, outcome.Catalog));
        string json = JsonSerializer.Serialize(new EconomyRunResult(outcome.Model, strategy.RootElement, outcome.Steps, outcome.Objective, outcome.Score),
            EconomyConfigurationFormat.JsonOptions);
        fileDialog.Open(FileDialogMode.Save, Path.Combine(AppContext.BaseDirectory, "economy-simulation.json"),
            path => File.WriteAllText(path, json), ".json");
    }

    /// <summary>Stops and awaits the worker thread.</summary>
    public void Dispose() => _session.Dispose();
}
