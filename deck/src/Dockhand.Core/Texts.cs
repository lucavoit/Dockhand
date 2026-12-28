using System.Globalization;
using System.Text.RegularExpressions;
using Dockhand.Core.Configuration;

namespace Dockhand.Core;

/// <summary>
/// English and German. A text in the code is a pair, <c>T("Save", "Speichern")</c>. Texts in attributes and in the
/// lists of actions, cards and menus can't call that: they stay English there, and <see cref="Of"/> looks up their
/// German in <see cref="GermanTexts"/>.
/// </summary>
public static partial class Texts
{
    private static readonly CultureInfo _austrian = CultureInfo.GetCultureInfo("de-AT");
    private static volatile bool _german;
    private static bool _systemIsGerman = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de";

    public static bool German => _german;

    /// <summary>For tests, which shouldn't depend on the PC.</summary>
    internal static void UseForSystem(string language)
    {
        _systemIsGerman = language == AppSettings.InGerman;
        Use(null);
    }

    /// <summary>For dates and numbers on the screen.</summary>
    public static CultureInfo Culture => _german ? _austrian : CultureInfo.InvariantCulture;

    /// <summary>Takes the language of the settings; null or "system" is the one Windows or the desktop is in.</summary>
    public static void Use(string? language)
    {
        _german = language switch
        {
            AppSettings.InGerman => true,
            AppSettings.InEnglish => false,
            _ => _systemIsGerman,
        };
    }

    /// <summary>For the clock and the date on keys: as Windows shows them, unless it isn't German but Dockhand is.</summary>
    public static CultureInfo ClockCulture => _german && CultureInfo.CurrentCulture.TwoLetterISOLanguageName != "de" ? _austrian : CultureInfo.CurrentCulture;

    private static readonly (string English, string German)[] _keys =
    [
        ("Ctrl", "Strg"), ("Shift", "Umschalt"), ("Space", "Leertaste"), ("Backspace", "Rücktaste"), ("Delete", "Entf"), ("Insert", "Einfg"),
        ("Home", "Pos1"), ("End", "Ende"), ("PageUp", "BildAuf"), ("PageDown", "BildAb"), ("Left", "Links"), ("Right", "Rechts"), ("Up", "Auf"), ("Down", "Ab"),
    ];

    /// <summary>A shortcut as it is printed on the keyboard: "Strg+Umschalt+M". Profiles always have the English names.</summary>
    public static string Keys(string chord) => _german ? Named(chord, key => _keys.FirstOrDefault(k => k.English.Equals(key, StringComparison.OrdinalIgnoreCase)).German) : chord;

    /// <summary>What was typed for a shortcut, with the names profiles have.</summary>
    public static string FromKeys(string typed) => Named(typed, key => _keys.FirstOrDefault(k => k.German.Equals(key, StringComparison.OrdinalIgnoreCase)).English);

    private static string Named(string chord, Func<string, string?> name) => Key().Replace(chord, m => name(m.Value) ?? m.Value);

    [GeneratedRegex("[^+ ]+")]
    private static partial Regex Key();

    public static string T(string english, string german) => _german ? german : english;

    /// <summary>The text in the language in use, for one that is written down in English only. Unknown ones come back as they are.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(english))]
    public static string? Of(string? english) => _german && english is not null ? GermanTexts.All.GetValueOrDefault(english, english) : english;
}
