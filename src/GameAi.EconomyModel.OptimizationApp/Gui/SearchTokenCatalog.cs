using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Lists the step tokens a build-order search can use for each faction.</summary>
internal static class SearchTokenCatalog
{
    private const string UpgradePrefix = "Upgrade:";
    private static readonly Dictionary<GameSpriteFaction, string[]> Cache = [];

    /// <summary>
    /// Gets every role name of the faction in role order, each upgradeable building followed by its upgrade token.
    /// </summary>
    public static IReadOnlyList<string> For(GameSpriteFaction faction)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(faction, out var tokens))
            {
                Cache[faction] = tokens = Create(faction);
            }

            return tokens;
        }
    }

    /// <summary>Derives the tokens from the faction's captured economy definitions.</summary>
    private static string[] Create(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var tokens = new List<string>();
        foreach (var (role, id) in definitions.Roles)
        {
            tokens.Add(role);
            if (definitions.Products[id] is { IsBuilding: true, Upgradeable: true })
            {
                tokens.Add(UpgradePrefix + role);
            }
        }
        return tokens.ToArray();
    }
}
