using System.Globalization;
using System.Numerics;
using System.Text.Json;
using GameAi.BuildOrder;
using GameToolsUi;
using ImGuiNET;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Hosts the optimization, simulation, analysis, and planner tabs of the economy-model application.</summary>
internal sealed class OptimizationDashboard : IDisposable
{
    private static readonly Vector4 ErrorColor = new(1, 0.45f, 0.4f, 1);
    private readonly SearchGuiSettings _settings = new();
    private readonly SearchSession _session = new();
    private readonly SimulationTab _simulation = new();
    private readonly PlannerTab _planner = new();
    private readonly TestPlanRunner _testPlan = new();
    private readonly ImGuiFileDialog _fileDialog = new();
    private string _settingsFile = Path.Combine(AppContext.BaseDirectory, "Configuration", "optimization-settings.json");
    private TimeSpan _nextRefresh;
    private string _testPlanFile = "";
    private string? _error;
    private bool _formValid;
    private bool _searchValid;

    /// <summary>Loads the example objective when it exists, so the form starts ready to search.</summary>
    public OptimizationDashboard()
    {
        if (File.Exists(_settings.ObjectiveFile))
        {
            TryAction(() => _settings.Load(_settings.ObjectiveFile));
        }
    }

    /// <summary>Gets whether closing must wait for a running search, test plan, simulation or plan.</summary>
    public bool IsBusy => _session.IsBusy || _simulation.IsBusy || _testPlan.IsRunning || _planner.IsBusy;

    /// <summary>Copies the search progress at most five times per second and advances a running test plan.</summary>
    public void Update(TimeSpan now)
    {
        if (now < _nextRefresh)
        {
            return;
        }

        _nextRefresh = now + TimeSpan.FromMilliseconds(200);
        _session.Poll();
        _testPlan.Update(_session);
        _simulation.Poll();
        _planner.Poll();
    }

    /// <summary>Draws the full-window tab layout and its shared file dialog.</summary>
    public void Draw(bool closing)
    {
        Vector2 size = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(size);
        ImGui.Begin("Build-order optimization", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        ImGui.TextUnformatted("ECONOMY MODEL / BUILD ORDERS");
        if (closing)
        {
            ImGui.TextColored(new Vector4(1, 0.8f, 0.3f, 1), "Closing after the active operation has stopped...");
        }

        ImGui.Separator();

        if (ImGui.BeginTabBar("Build-order workflows"))
        {
            if (ImGui.BeginTabItem("Optimization"))
            {
                DrawOptimization(closing);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Simulation"))
            {
                _simulation.Draw(closing, _fileDialog);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Analysis"))
            {
                SimulationAnalysisTab.Draw(_simulation.Outcome, _session.Outcome);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Planner"))
            {
                _planner.Draw(closing, _fileDialog);
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        _fileDialog.Draw();
        ImGui.End();
    }

    /// <summary>Draws the search inputs beside the narrower status panel when space allows.</summary>
    private void DrawOptimization(bool closing)
    {
        _formValid = true;
        _searchValid = true;
        Vector2 available = ImGui.GetContentRegionAvail();
        bool sideBySide = available.X >= 1100f;
        float settingsWidth = sideBySide ? MathF.Floor(available.X * 0.66f) : available.X;
        float settingsHeight = sideBySide ? 0f : available.Y * 0.62f;

        ImGui.BeginDisabled(closing);
        ImGui.BeginChild("Settings", new Vector2(settingsWidth, settingsHeight), ImGuiChildFlags.Borders);
        DrawSettingsFileActions();
        DrawSettingsColumns();
        DrawActions();
        DrawTestPlan();
        ImGui.EndChild();
        ImGui.EndDisabled();
        if (sideBySide)
        {
            ImGui.SameLine();
        }

        ImGui.BeginChild("Status", Vector2.Zero, ImGuiChildFlags.Borders);
        DrawTestPlanStatus();
        DrawProgress();
        if (_session.Outcome is { } outcome)
        {
            DrawOutcome(outcome);
        }

        ImGui.EndChild();
    }

    /// <summary>Offers a file picker to save or restore all Optimization tab inputs.</summary>
    private void DrawSettingsFileActions()
    {
        ImGui.BeginDisabled(IsBusy);
        if (ImGui.Button("Save settings..."))
        {
            TryAction(() => _fileDialog.Open(FileDialogMode.Save, _settingsFile, path =>
            {
                _settings.SaveSettings(path);
                _settingsFile = path;
                _error = null;
            }, ".json"));
        }

        UiTooltip.Show("Save the Optimization inputs and search settings as JSON.");
        ImGui.SameLine();
        if (ImGui.Button("Load settings..."))
        {
            TryAction(() => _fileDialog.Open(FileDialogMode.Open, _settingsFile, path =>
            {
                _settings.LoadSettings(path);
                _settingsFile = path;
                _error = null;
            }));
        }

        UiTooltip.Show("Restore Optimization inputs and search settings from JSON.");
        ImGui.EndDisabled();
        ImGui.Separator();
    }

    /// <summary>Groups input files and search controls into columns that fit the available width.</summary>
    private void DrawSettingsColumns()
    {
        int columns = ImGui.GetContentRegionAvail().X >= 720f ? 2 : 1;
        if (ImGui.BeginTable("Settings columns", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted("INPUTS");
            ImGui.Separator();
            DrawObjective();
            DrawScenarios();
            DrawStrategies();

            ImGui.TableNextColumn();
            ImGui.TextUnformatted("SEARCH CONTROLS");
            ImGui.Separator();
            DrawSearchSettings();
            ImGui.EndTable();
        }
    }

    /// <summary>Draws the objective file selection and a summary of the objective.</summary>
    private void DrawObjective()
    {
        ImGui.TextUnformatted("Objective JSON");
        ImGui.BeginDisabled(IsBusy);
        ImGui.PushItemWidth(-1);
        ImGui.InputText("##Objective", ref _settings.ObjectiveFile, 4096);
        UiTooltip.Show("Path to the objective JSON that scores build orders.");
        ImGui.PopItemWidth();
        if (ImGui.Button("Browse...##Objective"))
        {
            TryAction(() => _fileDialog.Open(FileDialogMode.Open, _settings.ObjectiveFile, _settings.Load));
        }

        UiTooltip.Show("Choose and load an objective JSON file.");
        ImGui.SameLine();
        if (ImGui.Button("Reload"))
        {
            TryAction(() => _settings.Load(_settings.ObjectiveFile));
        }

        UiTooltip.Show("Reload the objective from the path above.");
        ImGui.EndDisabled();
        if (_settings.Objective is not { } objective)
        {
            ImGui.TextColored(ErrorColor, "Load an objective.");
            _formValid = false;
            return;
        }
        ImGui.TextWrapped($"Requirements: {objective.Requirements.Length}    Terms: {objective.Terms.Length}    Aggregate: {objective.Aggregate}");
    }

    /// <summary>Draws the required first scenario and optional second scenario independently of the search configuration.</summary>
    private void DrawScenarios()
    {
        ImGui.Separator();
        ImGui.TextUnformatted("Scenarios");
        ImGui.BeginDisabled(IsBusy);
        FactionSelector.Draw(ref _settings.Faction);
        ImGui.TextDisabled("The scenarios must use the definition IDs of this faction.");
        DrawScenarioFile("Scenario 1", ref _settings.ScenarioFile, path => _settings.ScenarioFile = path);
        DrawScenarioFile("Scenario 2 (optional)", ref _settings.SecondScenarioFile, path => _settings.SecondScenarioFile = path);
        if (!string.IsNullOrWhiteSpace(_settings.SecondScenarioFile))
        {
            bool remove = ImGui.SmallButton("Remove second scenario");
            UiTooltip.Show("Search using only the first scenario.");
            if (remove)
            {
                _settings.SecondScenarioFile = "";
            }
        }
        ImGui.EndDisabled();
        if (string.IsNullOrWhiteSpace(_settings.ScenarioFile))
        {
            ImGui.TextColored(ErrorColor, "Select the first scenario to start a search.");
        }
    }

    /// <summary>Draws an editable scenario path and a file chooser.</summary>
    private void DrawScenarioFile(string label, ref string path, Action<string> setPath)
    {
        ImGui.PushID(label);
        ImGui.TextUnformatted(label);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##Path", ref path, 4096);
        UiTooltip.Show(label == "Scenario 1"
            ? "Required scenario JSON used to evaluate every build order."
            : "Optional second scenario JSON evaluated alongside the first.");
        if (ImGui.Button("Browse..."))
        {
            string initial = string.IsNullOrWhiteSpace(path) ? _settings.ScenarioFile : path;
            TryAction(() => _fileDialog.Open(FileDialogMode.Open, initial, setPath));
        }
        UiTooltip.Show("Choose a scenario JSON file.");
        ImGui.PopID();
    }

    /// <summary>Draws the list of start strategy files.</summary>
    private void DrawStrategies()
    {
        ImGui.Separator();
        ImGui.TextUnformatted("Start build orders");
        ImGui.BeginDisabled(IsBusy);
        for (int i = 0; i < _settings.StrategyFiles.Count; i++)
        {
            bool remove = ImGui.SmallButton($"Remove##Strategy{i}");
            UiTooltip.Show("Remove this starting build order from the search.");
            if (remove)
            {
                _settings.StrategyFiles.RemoveAt(i--);
                continue;
            }
            ImGui.SameLine();
            ImGui.TextUnformatted(Path.GetFileName(_settings.StrategyFiles[i]));
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(_settings.StrategyFiles[i]);
            }
        }
        if (_settings.StrategyFiles.Count == 0)
        {
            ImGui.TextDisabled("None: the search starts from an empty build order.");
        }

        if (ImGui.Button("Add build order..."))
        {
            TryAction(() => _fileDialog.Open(FileDialogMode.Open, _settings.StrategyFiles.LastOrDefault() ?? _settings.ObjectiveFile,
                path => _settings.StrategyFiles.Add(path)));
        }

        UiTooltip.Show("Add a build order as a starting candidate.");
        ImGui.EndDisabled();
    }

    /// <summary>Draws the search parameters maintained independently of the objective file.</summary>
    private void DrawSearchSettings()
    {
        ImGui.BeginDisabled(IsBusy);
        ImGui.PushItemWidth(-150);
        ImGui.TextDisabled("Evolution");
        ImGui.InputInt("Seed", ref _settings.Seed);
        UiTooltip.Show("Random seed; the same seed repeats the same search.");
        IntegerInput("Generations", ref _settings.Generations, 0, "Maximum number of evolution rounds.");
        IntegerInput("Parents (mu)", ref _settings.Parents, 1, "Candidates kept for the next generation.");
        IntegerInput("Children (lambda)", ref _settings.Children, 1, "New candidates created each generation.");
        IntegerInput("Tournament size", ref _settings.TournamentSize, 1, "Candidates compared when selecting a parent.");
        ImGui.InputDouble("Crossover rate", ref _settings.CrossoverRate, 0, 0, "%.2f");
        UiTooltip.Show("Chance to combine two parents when creating a child.");
        FieldError(_settings.CrossoverRate is >= 0 and <= 1, "Crossover rate must be between 0 and 1.");
        ImGui.Separator();
        ImGui.TextDisabled("Build order limits");
        IntegerInput("Maximum steps", ref _settings.MaximumSteps, 1, "Maximum build steps in a candidate.");
        IntegerInput("Credit step", ref _settings.CreditStep, 0, "Amount by which a mutation changes credit; zero disables it.");
        ImGui.Separator();
        ImGui.TextDisabled("Stagnation handling");
        ImGui.Checkbox("Stop on stagnation", ref _settings.UseStagnation);
        UiTooltip.Show("Stop when the best score has not improved for a while.");
        if (_settings.UseStagnation)
        {
            IntegerInput("Stagnation", ref _settings.Stagnation, 1,
            "Generations without improvement before stopping.");
        }

        ImGui.Checkbox("Restart on stagnation", ref _settings.UseRestart);
        UiTooltip.Show("Replace weaker candidates after a period without improvement.");
        if (_settings.UseRestart)
        {
            IntegerInput("Restart after", ref _settings.RestartAfter, 1,
            "Generations without improvement before a soft restart.");
        }

        ImGui.PopItemWidth();
        ImGui.Separator();
        DrawTokens();
        ImGui.EndDisabled();
    }

    /// <summary>Draws one checkbox per step token of the selected faction.</summary>
    private void DrawTokens()
    {
        IReadOnlyList<string> tokens;
        try
        {
            tokens = SearchTokenCatalog.For(_settings.Faction);
        }
        catch (Exception exception)
        {
            FieldError(false, $"Tokens unavailable: {exception.Message}");
            return;
        }
        ImGui.TextUnformatted("Tokens");
        ImGui.SameLine();
        if (ImGui.SmallButton("All"))
        {
            _settings.Tokens.UnionWith(tokens);
        }

        UiTooltip.Show("Allow every available step in the search.");
        ImGui.SameLine();
        if (ImGui.SmallButton("None"))
        {
            _settings.Tokens.Clear();
        }

        UiTooltip.Show("Clear all allowed steps.");
        if (ImGui.BeginTable("Tokens", 2, ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY, new Vector2(-1, 220)))
        {
            foreach (string token in tokens)
            {
                ImGui.TableNextColumn();
                bool selected = _settings.Tokens.Contains(token);
                bool changed = ImGui.Checkbox(token, ref selected);
                UiTooltip.Show("Allow this step in generated build orders.");
                if (!changed)
                {
                    continue;
                }

                if (selected)
                {
                    _settings.Tokens.Add(token);
                }
                else
                {
                    _settings.Tokens.Remove(token);
                }
            }
            ImGui.EndTable();
        }
        FieldError(_settings.SelectedTokens().Length > 0, "Select at least one token.");
    }

    /// <summary>Draws the search controls and the last error.</summary>
    private void DrawActions()
    {
        ImGui.Separator();
        ImGui.BeginDisabled(IsBusy || !_formValid || !_searchValid || string.IsNullOrWhiteSpace(_settings.ScenarioFile));
        if (ImGui.Button("Start search"))
        {
            TryAction(() => _session.Start(_settings.Create(), _settings.Faction, _settings.ScenarioFiles(), _settings.StrategyFiles));
        }

        UiTooltip.Show("Optimize build orders with the selected inputs and settings.");
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!IsBusy);
        if (ImGui.Button("Stop"))
        {
            Stop();
        }

        UiTooltip.Show("Stop the current search and a running test plan.");
        ImGui.EndDisabled();
        if (_error is not null)
        {
            ErrorText(_error);
        }
    }

    /// <summary>Draws the test plan path, its load and start buttons, and the state of every test.</summary>
    private void DrawTestPlan()
    {
        ImGui.Separator();
        ImGui.TextUnformatted("TEST PLAN");
        ImGui.BeginDisabled(IsBusy);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##TestPlan", "Test plan JSON", ref _testPlanFile, 4096);
        UiTooltip.Show("Path to the test plan JSON: a list of searches, each with faction, objective, scenarios and result files.");
        if (ImGui.Button("Load Testplan..."))
        {
            TryAction(() => _fileDialog.Open(FileDialogMode.Open,
                string.IsNullOrWhiteSpace(_testPlanFile) ? _settings.ObjectiveFile : _testPlanFile, path =>
                {
                    _testPlan.Load(path);
                    _testPlanFile = path;
                    _error = null;
                }));
        }

        UiTooltip.Show("Choose and load a test plan JSON file.");
        ImGui.SameLine();
        ImGui.BeginDisabled(!_searchValid || string.IsNullOrWhiteSpace(_testPlanFile));
        if (ImGui.Button("Start Testplan"))
        {
            TryAction(() =>
            {
                _testPlan.Load(_testPlanFile);
                _testPlan.Start(_session, _settings.CreateSearch());
            });
        }

        UiTooltip.Show("Reload the test plan from the path above and run its searches one after another with the search controls above. " +
            "Tests whose build order file exists are skipped.");
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if (_testPlan.Plan is not { } plan)
        {
            return;
        }

        ImGui.TextDisabled($"{plan.Tests.Count} tests in {Path.GetFileName(plan.File)}");
        if (!ImGui.BeginTable("Test plan", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY |
            ImGuiTableFlags.SizingFixedFit, new Vector2(-1, Math.Min(300, 30 + 22 * plan.Tests.Count))))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 30);
        ImGui.TableSetupColumn("Build order", ImGuiTableColumnFlags.WidthFixed, 300);
        ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();
        for (int i = 0; i < plan.Tests.Count; i++)
        {
            ImGui.TableNextRow();
            Cell((i + 1).ToString(CultureInfo.InvariantCulture));
            Cell(plan.Tests[i].Name);
            Cell(_testPlan.States[i]);
        }
        ImGui.EndTable();
    }

    /// <summary>Shows which test of a running plan the search below belongs to.</summary>
    private void DrawTestPlanStatus()
    {
        if (!_testPlan.IsRunning || _testPlan.Plan is not { } plan)
        {
            return;
        }

        string current = _testPlan.Active is int index ? $"test {index + 1} of {plan.Tests.Count}: {plan.Tests[index].Name}" : "finishing";
        ImGui.TextWrapped($"Test plan running, {current}");
        ImGui.Separator();
    }

    /// <summary>Shows the state of the search, the best score and its course over the generations.</summary>
    private void DrawProgress()
    {
        ImGui.TextUnformatted($"Status: {_session.Status}");
        if (_session.Error is { } error)
        {
            ErrorText(error);
        }

        var history = _session.History;
        if (history.Count == 0)
        {
            ImGui.TextDisabled(IsBusy ? "Rating the start build orders..." : "Start a search to see its progress.");
            return;
        }
        var last = history[^1];
        double seconds = Math.Max(_session.Elapsed.TotalSeconds, 0.001);
        ImGui.TextUnformatted($"Elapsed: {_session.Elapsed:hh\\:mm\\:ss}    Evaluations: {last.Evaluations} ({last.Evaluations / seconds:0}/s)");
        ImGui.TextUnformatted($"Cache hits: {last.CacheHits}");
        int generations = Math.Max(1, _session.Generations);
        ImGui.ProgressBar(Math.Min(1, last.Generation / (float)generations), new Vector2(-1, 0), $"Generation {last.Generation} / {_session.Generations}");
        ImGui.TextWrapped(Format("Best: fulfillment {0:0.###}, value {1:#,0.##}", last.Best.Fulfillment, last.Best.Value));
        ImGui.TextWrapped(Format("Population: mean value {0:#,0.##}, worst value {1:#,0.##}, diversity {2:0.#}, restarts {3}",
            last.Mean.Value, last.Worst.Value, last.Diversity, last.Restarts));
        ImGui.Separator();
        ImGui.TextUnformatted("Best value per generation");
        float[] values = history.Select(p => (float)p.Best.Value).ToArray();
        ImGui.PlotLines("##Value", ref values[0], values.Length, 0, null, float.MaxValue, float.MaxValue, new Vector2(-1, 140));
        ImGui.TextUnformatted("Mean population value per generation");
        float[] means = history.Select(p => (float)p.Mean.Value).ToArray();
        ImGui.PlotLines("##Mean", ref means[0], means.Length, 0, null, float.MaxValue, float.MaxValue, new Vector2(-1, 100));
        ImGui.TextWrapped("Diversity per generation (mean edit distance to the best build order)");
        float[] diversity = history.Select(p => (float)p.Diversity).ToArray();
        ImGui.PlotLines("##Diversity", ref diversity[0], diversity.Length, 0, null, 0, float.MaxValue, new Vector2(-1, 80));
        if (history.Any(p => p.Best.Fulfillment < 1))
        {
            ImGui.TextUnformatted("Best fulfillment per generation");
            float[] fulfillment = history.Select(p => (float)p.Best.Fulfillment).ToArray();
            ImGui.PlotLines("##Fulfillment", ref fulfillment[0], fulfillment.Length, 0, null, 0, 1, new Vector2(-1, 80));
        }
    }

    /// <summary>Shows the best build order, its timeline in every scenario and the save operations.</summary>
    private void DrawOutcome(SearchOutcome outcome)
    {
        var result = outcome.Result;
        ImGui.Separator();
        string resultLabel = outcome.IsPartial ? "Best candidate at stop" : "Result after local optimization";
        ImGui.TextWrapped(Format("{0} | {1}: fulfillment {2:0.###}, value {3:#,0.##}",
            outcome.Faction, resultLabel, result.Score.Fulfillment, result.Score.Value));
        if (ImGui.Button("Save build order..."))
        {
            SaveFile("best-build-order.json", outcome.StrategyJson);
        }

        UiTooltip.Show("Save the best build order as JSON.");
        ImGui.SameLine();
        if (ImGui.Button("Save report..."))
        {
            SaveFile("economy-search-report.json", JsonSerializer.Serialize(outcome.CreateReport(), EconomyConfigurationFormat.JsonOptions));
        }

        UiTooltip.Show("Save scores, history, and the best build order as JSON.");
        ImGui.SameLine();
        if (ImGui.Button("Copy build order"))
        {
            ImGui.SetClipboardText(outcome.StrategyJson);
        }

        UiTooltip.Show("Copy the best build order JSON to the clipboard.");
        var strategy = result.Strategy;
        ImGui.TextDisabled($"Credit: {strategy.Credit}    Orders per producer: {strategy.MaxOrdersPerProducer}");
        ImGui.TextWrapped("Sustain: " + (outcome.SustainTokens.Count == 0 ? "none" : string.Join(", ", outcome.SustainTokens)));
        if (outcome.IsPartial)
        {
            ImGui.TextDisabled("Stopped: completed scenario runs are not available for this candidate.");
        }
        else
        {
            DrawScenarioSummary(outcome.Runs);
            DrawTimeline(outcome);
        }
        bool showBuildOrder = ImGui.CollapsingHeader("Build order file");
        UiTooltip.Show("Show or hide the best build order JSON.");
        if (showBuildOrder)
        {
            ImGui.TextUnformatted(outcome.StrategyJson);
        }
    }

    /// <summary>Draws the economic outcome of the best build order per scenario.</summary>
    private static void DrawScenarioSummary(IReadOnlyList<ScenarioRun> runs)
    {
        if (!ImGui.BeginTable("Scenarios", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg |
            ImGuiTableFlags.ScrollX | ImGuiTableFlags.SizingFixedFit,
            new Vector2(0, 48 + 24 * runs.Count)))
        {
            return;
        }

        foreach (string header in new[] { "Scenario", "Resources", "Income", "Units produced", "Stalled order ticks" })
        {
            ImGui.TableSetupColumn(header, ImGuiTableColumnFlags.WidthFixed, header == "Scenario" ? 140 : 120);
        }

        ImGui.TableHeadersRow();
        foreach (var run in runs)
        {
            ImGui.TableNextRow();
            Cell(run.Name);
            Cell(Format("{0:#,0}", run.Model.Resources));
            Cell(Format("{0:#,0}", run.Model.TotalIncome));
            Cell(Format("{0:#,0}", run.Model.Units.Values.Sum(u => u.Produced)));
            Cell(Format("{0:#,0}", run.Model.StalledOrderTicks));
        }
        ImGui.EndTable();
    }

    /// <summary>Draws every step of the best build order with its start and completion tick in each scenario.</summary>
    private static void DrawTimeline(SearchOutcome outcome)
    {
        ImGui.TextUnformatted("Steps (start - completion tick)");
        if (!ImGui.BeginTable("Timeline", 2 + outcome.Runs.Count, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg |
            ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit,
            new Vector2(0, Math.Min(400, 30 + 22 * outcome.StepTokens.Count))))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 30);
        ImGui.TableSetupColumn("Step", ImGuiTableColumnFlags.WidthFixed, 170);
        foreach (var run in outcome.Runs)
        {
            ImGui.TableSetupColumn(run.Name, ImGuiTableColumnFlags.WidthFixed, 150);
        }

        ImGui.TableHeadersRow();
        for (int i = 0; i < outcome.StepTokens.Count; i++)
        {
            ImGui.TableNextRow();
            Cell((i + 1).ToString(CultureInfo.InvariantCulture));
            Cell(outcome.StepTokens[i]);
            foreach (var run in outcome.Runs)
            {
                Cell(i < run.Steps.Count ? Describe(run.Steps[i]) : "");
            }
        }
        ImGui.EndTable();
    }

    /// <summary>Formats the start and completion of one step, or why it was skipped.</summary>
    private static string Describe(BuildStepProgress step) =>
        step.SkipReason is { } reason ? $"skipped: {reason}"
            : step.StartTick is not { } start ? "not started"
            : step.CompletionTick is { } completion ? $"{start} - {completion}" : $"{start} - open";

    /// <summary>Writes text to a file chosen in the save dialog.</summary>
    private void SaveFile(string name, string text) =>
        TryAction(() => _fileDialog.Open(FileDialogMode.Save, Path.Combine(Path.GetDirectoryName(_settings.ObjectiveFile) ?? "", name),
            path => File.WriteAllText(path, text), ".json"));

    /// <summary>Draws a wrapped error message.</summary>
    private static void ErrorText(string message)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ErrorColor);
        ImGui.TextWrapped(message);
        ImGui.PopStyleColor();
    }

    /// <summary>Draws one table cell.</summary>
    private static void Cell(string text)
    {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(text);
    }

    /// <summary>Formats numbers independently of the system culture.</summary>
    private static string Format(string format, params object[] values) => string.Format(CultureInfo.InvariantCulture, format, values);

    /// <summary>Draws an explained integer input and its validation message.</summary>
    private void IntegerInput(string label, ref int value, int minimum, string explanation)
    {
        ImGui.InputInt(label, ref value);
        UiTooltip.Show(explanation);
        FieldError(value >= minimum, $"{label} must be at least {minimum}.");
    }

    /// <summary>Marks the search controls invalid and displays an adjacent error when a rule fails.</summary>
    private void FieldError(bool valid, string message)
    {
        if (valid)
        {
            return;
        }

        _searchValid = false;
        ImGui.TextColored(ErrorColor, message);
    }

    /// <summary>Converts action failures into a visible message while keeping the window responsive.</summary>
    private void TryAction(Action action)
    {
        try
        {
            action();
            _error = null;
        }
        catch (Exception exception) { _error = exception.Message; }
    }

    /// <summary>Stops a running test plan, search, simulation and plan.</summary>
    public void Stop()
    {
        _testPlan.Stop();
        _session.Stop();
        _simulation.Stop();
        _planner.Stop();
    }

    /// <summary>Stops and awaits any running search, simulation or plan.</summary>
    public void Dispose()
    {
        _session.Dispose();
        _simulation.Dispose();
        _planner.Dispose();
    }
}
