using System.Globalization;
using GameAi.AiBotArgon;
using GameApp.UI;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameApp.Application;

/// <summary>Edits and validates the bot settings before an arena match is created.</summary>
internal sealed class BotArenaSetupState
{
    private static readonly GameSpriteFaction[] Factions =
        [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];
    private static readonly MultiplayerAiSkill[] Skills = Enum.GetValues<MultiplayerAiSkill>();
    private static readonly string[] ArgonConfigurations =
    [
        "custom",
        .. ArgonConfiguration.Configurations.Select(option => option.Id),
    ];
    private readonly IReadOnlyList<IPlayerAiFactory> _factories = GetFactories();
    private string[] _mapNames = [];
    private int _mapIndex;
    private int _botIndex;
    private int _factionIndex;
    private int _skillIndex = Array.IndexOf(Skills, BotArenaOptions.Default.Skill);
    private int _configurationIndex = 1;

    /// <summary>Gets the focused numeric input row, or null when no input has focus.</summary>
    internal int? FocusedRow { get; private set; }

    /// <summary>Gets the settings currently shown in the setup window.</summary>
    internal IReadOnlyList<BotArenaSetting> VisibleSettings => UsesArgon
        ? UsesCustomPriorities
            ? [BotArenaSetting.Map, BotArenaSetting.Bot, BotArenaSetting.Faction, BotArenaSetting.Skill,
                BotArenaSetting.Configuration, BotArenaSetting.Defense, BotArenaSetting.Attack,
                BotArenaSetting.Economy, BotArenaSetting.Seed]
            : [BotArenaSetting.Map, BotArenaSetting.Bot, BotArenaSetting.Faction, BotArenaSetting.Skill,
                BotArenaSetting.Configuration, BotArenaSetting.Seed]
        : [BotArenaSetting.Map, BotArenaSetting.Bot, BotArenaSetting.Faction, BotArenaSetting.Skill,
            BotArenaSetting.Seed];

    /// <summary>Replaces the maps offered by the current asset set and retains a valid selection.</summary>
    internal void SetAvailableMaps(IReadOnlyList<string> mapNames)
    {
        ArgumentNullException.ThrowIfNull(mapNames);
        string selectedName = _mapNames.Length > 0
            ? _mapNames[_mapIndex]
            : BotArenaOptions.DefaultMapName;
        _mapNames = mapNames.ToArray();
        int selectedIndex = Array.FindIndex(_mapNames,
            name => string.Equals(name, selectedName, StringComparison.OrdinalIgnoreCase));
        _mapIndex = Math.Max(0, selectedIndex);
    }

    /// <summary>Gets whether the visible row accepts text input.</summary>
    internal bool IsTextInputRow(int row) => VisibleSettings[row] is BotArenaSetting.Seed or
        BotArenaSetting.Defense or BotArenaSetting.Attack or BotArenaSetting.Economy;

    /// <summary>Gets the three editable custom priorities.</summary>
    internal TextInputBuffer[] Priorities { get; } = [new("1"), new("1"), new("1")];

    /// <summary>Gets the editable match seed.</summary>
    internal TextInputBuffer Seed { get; } =
        new(BotArenaOptions.Default.RandomSeed.ToString(CultureInfo.InvariantCulture));

    /// <summary>Gets whether Argon is the selected bot.</summary>
    internal bool UsesArgon => SelectedFactory.Id == ArgonPlayerAiFactory.FactoryId;

    /// <summary>Gets whether custom priority inputs are active.</summary>
    internal bool UsesCustomPriorities => UsesArgon && _configurationIndex == 0;

    /// <summary>Gets the selected bot factory.</summary>
    internal IPlayerAiFactory SelectedFactory => _factories[_botIndex];

    /// <summary>Gets the currently displayed faction.</summary>
    internal GameSpriteFaction Faction => Factions[_factionIndex];

    /// <summary>Gets the currently displayed skill.</summary>
    internal MultiplayerAiSkill Skill => Skills[_skillIndex];

    /// <summary>Gets the selected configuration label.</summary>
    internal string ConfigurationLabel => UsesCustomPriorities
        ? "Custom priorities"
        : ArgonConfiguration.Configurations.Single(option =>
            option.Id == ArgonConfigurations[_configurationIndex]).DisplayName;

    /// <summary>Gets a label and value for one visible setting.</summary>
    internal (string Label, string Value) GetSetting(int row)
    {
        BotArenaSetting setting = VisibleSettings[row];
        return setting switch
        {
            BotArenaSetting.Map => ("Multiplayer map", _mapNames.Length > 0
                ? _mapNames[_mapIndex] : "Loading maps..."),
            BotArenaSetting.Bot => ("AI bot", SelectedFactory.DisplayName),
            BotArenaSetting.Faction => ("Faction", Faction.ToString()),
            BotArenaSetting.Skill => ("AI skill", Skill.ToString()),
            BotArenaSetting.Configuration => ("Configuration", ConfigurationLabel),
            BotArenaSetting.Defense => ("Defense", Priorities[0].Value),
            BotArenaSetting.Attack => ("Attack", Priorities[1].Value),
            BotArenaSetting.Economy => ("Economy", Priorities[2].Value),
            BotArenaSetting.Seed => ("Random seed", Seed.Value),
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };
    }

    /// <summary>Changes one cyclic setting by one step in the requested direction.</summary>
    internal void Cycle(int row, int direction)
    {
        switch (VisibleSettings[row])
        {
            case BotArenaSetting.Map when _mapNames.Length > 0:
                _mapIndex = Wrap(_mapIndex + direction, _mapNames.Length);
                break;
            case BotArenaSetting.Bot:
                _botIndex = Wrap(_botIndex + direction, _factories.Count);
                _configurationIndex = 1;
                break;
            case BotArenaSetting.Faction:
                _factionIndex = Wrap(_factionIndex + direction, Factions.Length);
                break;
            case BotArenaSetting.Skill:
                _skillIndex = Wrap(_skillIndex + direction, Skills.Length);
                break;
            case BotArenaSetting.Configuration:
                _configurationIndex = Wrap(_configurationIndex + direction,
                    ArgonConfigurations.Length);
                break;
        }

        FocusedRow = null;
    }

    /// <summary>Focuses a visible custom priority or seed input.</summary>
    internal void Focus(int row)
    {
        FocusedRow = IsTextInputRow(row) ? row : null;
        FocusedInput?.SelectAll();
    }

    /// <summary>Gets the focused input buffer, if any.</summary>
    internal TextInputBuffer? FocusedInput => FocusedRow is int row
        ? VisibleSettings[row] switch
        {
            BotArenaSetting.Defense => Priorities[0],
            BotArenaSetting.Attack => Priorities[1],
            BotArenaSetting.Economy => Priorities[2],
            BotArenaSetting.Seed => Seed,
            _ => null,
        }
        : null;

    /// <summary>Applies a typed character to the focused numeric input.</summary>
    internal void ApplyCharacter(char character) =>
        FocusedInput?.ApplyCharacter(character, IsSeedFocused ? 11 : 12, IsAllowedCharacter);

    /// <summary>Applies pasted numeric text to the focused input.</summary>
    internal void ApplyText(string text) =>
        FocusedInput?.ApplyText(text, IsSeedFocused ? 11 : 12, IsAllowedCharacter);

    /// <summary>Builds a validated snapshot that can be passed to the arena.</summary>
    internal bool TryCreateOptions(out BotArenaOptions? options, out string? error)
    {
        options = null;
        error = null;
        if (_mapNames.Length == 0)
        {
            error = "No multiplayer maps are loaded.";
            return false;
        }

        if (!int.TryParse(Seed.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
        {
            error = "Seed must be a 32-bit integer.";
            return false;
        }

        string? configurationId = null;
        if (UsesArgon)
        {
            configurationId = UsesCustomPriorities
                ? "priorities:" + string.Join(':', Priorities.Select(input => input.Value))
                : ArgonConfigurations[_configurationIndex];
            try
            {
                ArgonConfiguration.Parse(configurationId);
            }
            catch (ArgumentException)
            {
                error = "Priorities must be numbers from 0 to 1 (use a decimal point).";
                return false;
            }
        }

        options = new BotArenaOptions(SelectedFactory.Id, Faction, Skill, configurationId, seed,
            _mapNames[_mapIndex]);
        return true;
    }

    private bool IsSeedFocused => FocusedRow is int row &&
        VisibleSettings[row] == BotArenaSetting.Seed;

    private bool IsAllowedCharacter(char value) => char.IsAsciiDigit(value) || value == '.' ||
        IsSeedFocused && value == '-';

    private static IReadOnlyList<IPlayerAiFactory> GetFactories()
    {
        IReadOnlyList<IPlayerAiFactory> factories = PlayerAiCatalog.All;
        return factories.Count > 0 ? factories : [new ArgonPlayerAiFactory()];
    }

    /// <summary>Wraps an index into a nonempty option list.</summary>
    private static int Wrap(int index, int length) => (index % length + length) % length;
}

/// <summary>Identifies one setting row in the bot arena setup window.</summary>
internal enum BotArenaSetting
{
    Map,
    Bot,
    Faction,
    Skill,
    Configuration,
    Defense,
    Attack,
    Economy,
    Seed,
}
