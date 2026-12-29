using System.Globalization;
using System.Text.Json;

namespace GameApp;

/// <summary>Translates display strings on the game thread, leaving user input and simulation data intact.</summary>
internal static class GameText
{
    private static readonly Dictionary<string, string> German = LoadGerman();

    /// <summary>Gets or sets the applied language for this game instance.</summary>
    internal static GameLanguage Language { get; set; }

    /// <summary>Looks up an English source label, preserving unknown labels.</summary>
    internal static string Get(string source) => Translate(source, Language);

    /// <summary>Looks up a label in a specific language without changing the active setting.</summary>
    internal static string Translate(string source, GameLanguage language) =>
        language == GameLanguage.German && German.TryGetValue(source, out string? translation)
            ? translation
            : source;

    /// <summary>Translates a template before inserting names and values.</summary>
    internal static string Format(string source, params object[] values) =>
        string.Format(CultureInfo.InvariantCulture, Get(source), values);

    /// <summary>Reads the packaged translations once at startup. English labels serve as keys.</summary>
    private static Dictionary<string, string> LoadGerman()
    {
        using Stream stream = typeof(GameText).Assembly.GetManifestResourceStream("Localization.de.json")
            ?? throw new InvalidDataException("Missing German translations.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidDataException("Empty German translations.");
    }
}
