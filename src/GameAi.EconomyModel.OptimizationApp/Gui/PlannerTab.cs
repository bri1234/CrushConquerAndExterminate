using System.Numerics;
using GameAi.BuildOrder;
using GameAi.BuildPlanner;
using GameCoreLib.SpriteFiles;
using GameToolsUi;
using ImGuiNET;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>
/// Lets the user set the three relative priorities of the build planner, plans a build order for the
/// selected faction and scenarios, and shows the reached axes and the simulated timeline.
/// </summary>
internal sealed class PlannerTab : IDisposable
{
    private static readonly Vector4 ErrorColor = new(1, 0.45f, 0.4f, 1);
    private static readonly BuildPlannerOptions Options = new();
    private readonly PlannerSession _session = new();
    private string _scenarioFile = Path.Combine(AppContext.BaseDirectory, "Configuration", "economy-scenario-variant1.json");
    private string _secondScenarioFile = "";
    private GameSpriteFaction _faction = GameSpriteFaction.Mechanoids;
    private float _defense;
    private float _attack;
    private float _economy = 1;
    private int _run;

    /// <summary>Gets whether a plan is being computed.</summary>
    public bool IsBusy => _session.IsBusy;

    /// <summary>Polls the worker for a completed plan.</summary>
    public void Poll() => _session.Poll();

    /// <summary>Requests cancellation of the running plan.</summary>
    public void Stop() => _session.Stop();

    /// <summary>Draws the inputs, the priority sliders, the plan summary and the timeline of the selected scenario.</summary>
    public void Draw(bool closing, ImGuiFileDialog fileDialog)
    {
        ImGui.TextUnformatted("Plan a build order from relative priorities. Only the ratio of the three sliders matters.");
        ImGui.BeginDisabled(closing || IsBusy);
        SimulationTab.DrawFileInput("Scenario JSON", "Start conditions and time limit the plan is rated in.",
            _scenarioFile, value => _scenarioFile = value, fileDialog);
        SimulationTab.DrawFileInput("Second scenario JSON (optional)",
            "A second scenario with the same start buildings and units, e.g. far oil; the plan is rated by the mean of both.",
            _secondScenarioFile, value => _secondScenarioFile = value, fileDialog);
        if (!string.IsNullOrWhiteSpace(_secondScenarioFile))
        {
            bool remove = ImGui.SmallButton("Remove second scenario");
            UiTooltip.Show("Plan with the first scenario only.");
            if (remove)
            {
                _secondScenarioFile = "";
            }
        }

        FactionSelector.Draw(ref _faction);
        bool replan = DrawSlider("Early defense", ref _defense, "Towers finished early; a tower counts less the later it is finished and nothing after 12 minutes.");
        replan |= DrawSlider("Early attack", ref _attack, "Combat units finished early, valued by their cost; nothing counts after 12 minutes.");
        replan |= DrawSlider("Economy", ref _economy, "Resource income until the end of the scenario.");
        ImGui.TextDisabled("Releasing a slider plans again. The first plan for a faction and scenarios also computes the references.");
        if (ImGui.Button("Plan build order") || replan)
        {
            _session.Start(_faction, ScenarioFiles(), new StrategyPriorities(_defense, _attack, _economy));
        }

        UiTooltip.Show("Plan a build order for the selected faction, scenarios and priorities.");
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!IsBusy);
        if (ImGui.Button("Stop planning"))
        {
            Stop();
        }

        UiTooltip.Show("Stop the current plan.");
        ImGui.EndDisabled();

        ImGui.TextUnformatted(IsBusy ? $"Status: {_session.Status}, {_session.Evaluations} simulations" : $"Status: {_session.Status}");
        if (_session.Error is { } error)
        {
            ImGui.TextColored(ErrorColor, error);
        }

        if (_session.Outcome is { } outcome)
        {
            DrawOutcome(outcome, fileDialog);
        }
    }

    /// <summary>Draws one priority slider; returns true when the user has released it after a change.</summary>
    private static bool DrawSlider(string label, ref float value, string explanation)
    {
        ImGui.SetNextItemWidth(300);
        ImGui.SliderFloat(label, ref value, 0, 1, "%.2f", ImGuiSliderFlags.AlwaysClamp);
        UiTooltip.Show(explanation);
        return ImGui.IsItemDeactivatedAfterEdit();
    }

    /// <summary>Lists the selected scenario files.</summary>
    private string[] ScenarioFiles() => string.IsNullOrWhiteSpace(_secondScenarioFile) ? [_scenarioFile] : [_scenarioFile, _secondScenarioFile];

    /// <summary>Draws the axes, the plan parameters, and the timeline of one scenario.</summary>
    private void DrawOutcome(PlannerOutcome outcome, ImGuiFileDialog fileDialog)
    {
        var plan = outcome.Plan;
        _run = Math.Clamp(_run, 0, outcome.Runs.Count - 1);
        var run = outcome.Runs[_run];
        ImGui.SameLine();
        if (ImGui.Button("Save build order JSON..."))
        {
            string json = BuildOrderFormat.Write(plan.Strategy, run.Catalog);
            fileDialog.Open(FileDialogMode.Save, Path.Combine(AppContext.BaseDirectory, "planned-build-order.json"),
                path => File.WriteAllText(path, json), ".json");
        }

        UiTooltip.Show("Save the planned build order in the build-order-2 format, e.g. for the Simulation tab.");
        ImGui.Separator();
        ImGui.BeginChild("Plan results", Vector2.Zero, ImGuiChildFlags.Borders);
        DrawAxes(plan);
        ImGui.TextWrapped(Describe(plan.Candidate));
        if (outcome.Runs.Count > 1)
        {
            ImGui.SetNextItemWidth(300);
            if (ImGui.BeginCombo("Scenario", run.Scenario.Name))
            {
                for (int i = 0; i < outcome.Runs.Count; i++)
                {
                    if (ImGui.Selectable(outcome.Runs[i].Scenario.Name, i == _run))
                    {
                        _run = i;
                    }
                }

                ImGui.EndCombo();
            }

            UiTooltip.Show("Scenario whose simulation the timeline shows.");
        }

        ImGui.TextUnformatted($"{run.Scenario.Name}  |  {run.Faction}  |  Final tick: {run.Model.FinalTick}  |  " +
            $"Earned: {run.Model.TotalIncome:N0} (oil: {run.Model.TankerIncome:N0}, passive: {run.Model.PassiveIncome:N0})");
        EconomyTimelineChart.Draw(run);
        ImGui.EndChild();
    }

    /// <summary>Draws priority, value, reference and share of each axis.</summary>
    private static void DrawAxes(BuildPlan plan)
    {
        if (!ImGui.BeginTable("Plan axes", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit))
        {
            return;
        }

        foreach (string header in new[] { "Axis", "Priority", "Value", "Reference", "Share" })
        {
            ImGui.TableSetupColumn(header, ImGuiTableColumnFlags.WidthFixed, header == "Axis" ? 220 : 100);
        }

        ImGui.TableHeadersRow();
        string[] names = ["Economy (income)", "Early defense (tower value)", "Early attack (unit value)"];
        for (int axis = 0; axis < PlanAxes.Count; axis++)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(names[axis]);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{plan.Priorities[axis]:0.00}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{plan.Axes[axis]:N0}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{plan.References[axis]:N0}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{plan.Normalized[axis]:P0}");
        }

        ImGui.EndTable();
        ImGui.TextDisabled($"Score {plan.Score:0.000}  |  {plan.Evaluations} simulated candidates in this planner so far  |  " +
            "values are means over the scenarios; share = value / reference");
    }

    /// <summary>Describes the parameters of a plan in words.</summary>
    internal static string Describe(PlanCandidate candidate)
    {
        string backbone = $"Backbone: {(candidate.LowYieldFirst ? "low-yield first" : "high-yield first")}, " +
            $"{(candidate.EarlyResearch ? "early research" : "research after the power stations")}, " +
            $"third extractor: {candidate.ThirdExtractor.ToString().ToLowerInvariant()}, credit {Options.Credits[candidate.CreditIndex]}, " +
            $"order limit {Options.OrderLimits[candidate.OrderLimitIndex]}.";
        string defense = candidate.TowerCount == 0 ? "Defense: none." :
            $"Defense: {candidate.TowerCount} × {Options.TowerRoles[candidate.TowerIndex]} before backbone entry {candidate.TowerPosition + 1}.";
        string attack = candidate.AttackValueLevel == 0 ? "Attack: none." :
            $"Attack: {Options.AttackUnitRoles[candidate.AttackUnitIndex]} worth {candidate.AttackValueLevel * Options.AttackValueStep} " +
            $"from {candidate.AttackFactories} {(candidate.AttackFactories == 1 ? "factory" : "factories")} before entry {candidate.AttackPosition + 1} of the backbone with towers.";
        return $"{backbone} {defense} {attack}";
    }

    /// <summary>Stops and awaits the worker thread.</summary>
    public void Dispose() => _session.Dispose();
}
