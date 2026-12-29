using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameApp.Application;

/// <summary>The bot settings used for one deterministic arena run.</summary>
/// <param name="BotId">The registered computer player selected for the arena.</param>
/// <param name="Faction">The faction controlled by the bot.</param>
/// <param name="Skill">The AI skill profile.</param>
/// <param name="ConfigurationId">The bot-specific configuration identifier, when supported.</param>
/// <param name="RandomSeed">The match seed, also used for reproducible bot choices.</param>
/// <param name="MapName">The multiplayer map selected for the match.</param>
internal sealed record BotArenaOptions(string BotId, GameSpriteFaction Faction, MultiplayerAiSkill Skill,
    string? ConfigurationId, int RandomSeed, string MapName)
{
    /// <summary>The multiplayer map selected when the setup first opens.</summary>
    internal const string DefaultMapName = "MLTI_02";

    /// <summary>Creates options for the default Argon bot.</summary>
    internal BotArenaOptions(GameSpriteFaction faction, MultiplayerAiSkill skill,
        string configurationId, int randomSeed)
        : this("argon", faction, skill, configurationId, randomSeed, DefaultMapName)
    {
    }

    /// <summary>The initial settings shown before the first run.</summary>
    internal static BotArenaOptions Default { get; } =
        new("argon", GameSpriteFaction.Remnants, MultiplayerAiSkill.Normal, "balanced", 0x4152454E,
            DefaultMapName);
}
