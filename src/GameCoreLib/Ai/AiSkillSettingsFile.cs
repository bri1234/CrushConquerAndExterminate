using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Multiplayer.Lobby;

namespace GameCoreLib.Ai;

/// <summary>Loads the five named skill levels from a bot's deployed JSON file.</summary>
public static class AiSkillSettingsFile
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Reads and validates a file; relative paths are resolved against the executable directory.</summary>
    public static IReadOnlyDictionary<MultiplayerAiSkill, T> Load<T>(string path) where T : AiSkillSettings
    {
        string fullPath = Path.GetFullPath(path, AppContext.BaseDirectory);
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(fullPath));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Expected an object containing the five skill levels.");
            }

            var settings = new Dictionary<MultiplayerAiSkill, T>();
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (!Enum.TryParse(property.Name, ignoreCase: true, out MultiplayerAiSkill skill) ||
                    !Enum.IsDefined(skill) || property.Name != skill.ToString().ToLowerInvariant())
                {
                    throw new InvalidDataException($"Unknown skill level '{property.Name}'.");
                }

                T entry = property.Value.Deserialize<T>(Json)
                    ?? throw new InvalidDataException($"Skill level '{property.Name}' must not be null.");
                entry.Validate();
                if (!settings.TryAdd(skill, entry))
                {
                    throw new InvalidDataException($"Duplicate skill level '{property.Name}'.");
                }
            }

            if (settings.Count != Enum.GetValues<MultiplayerAiSkill>().Length)
            {
                throw new InvalidDataException("Expected minimal, low, normal, high and extreme exactly once.");
            }

            return settings.AsReadOnly();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Cannot load AI skill settings '{fullPath}': {exception.Message}", exception);
        }
    }
}
