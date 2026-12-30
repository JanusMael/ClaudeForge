using System.Reflection;
using Bennewitz.Ninja.ClaudeForge.Localization;
using Bennewitz.Ninja.ScopedEditors.ViewModels.Localization;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Localization;

/// <summary>
/// Every word the ScopedEditors package can show in this app is in the app's language.
/// </summary>
/// <remarks>
/// A key <see cref="EditorWords.Resolve"/> does not map shows the package's English in every language, and
/// nothing reports it: a key handed back is the documented way to say "not translated". The package adds
/// keys in its releases, so this asks the package for its list instead of holding one.
/// </remarks>
public sealed class EditorWordsTests
{
    private const string OwnRow = "only the package's own row shows it, and this app draws its own";
    private const string NoSuchControl = "it names a part of a control this app does not use";
    private const string OwnConverter = "this app has its own BytesToHumanReadableConverter";

    /// <summary>The keys that cannot show here, each with the reason.</summary>
    private static readonly Dictionary<string, string> NotShown = new(StringComparer.Ordinal)
    {
        [nameof(WrapperStrings.TipBrowse)] = OwnRow,
        [nameof(WrapperStrings.TipRemoveItem)] = OwnRow,
        [nameof(WrapperStrings.TipNewItem)] = OwnRow,
        [nameof(WrapperStrings.TipAddItem)] = OwnRow,
        [nameof(WrapperStrings.NameNewItem)] = OwnRow,
        [nameof(WrapperStrings.LabelNew)] = OwnRow,
        [nameof(WrapperStrings.NameReadOnly)] = OwnRow,
        [nameof(WrapperStrings.NameUndocumented)] = OwnRow,
        [nameof(WrapperStrings.NameNoStructuredEditor)] = OwnRow,
        [nameof(WrapperStrings.LabelObjectSettings)] = OwnRow,
        [nameof(WrapperStrings.TipObjectSettings)] = OwnRow,
        [nameof(WrapperStrings.LabelNoStructuredEditor)] =
            "the package's factory gives it, and this app's DefaultEditorFactory gives its own notice",
        [nameof(WrapperStrings.LabelBytes)] = OwnConverter,
        [nameof(WrapperStrings.LabelKilobytes)] = OwnConverter,
        [nameof(WrapperStrings.LabelMegabytes)] = OwnConverter,
        [nameof(WrapperStrings.LabelGigabytes)] = OwnConverter,
        [nameof(WrapperStrings.TipSliderThumb)] = NoSuchControl,
        [nameof(WrapperStrings.TipPrevious)] = NoSuchControl,
        [nameof(WrapperStrings.TipNext)] = NoSuchControl,
        [nameof(WrapperStrings.TipCalendarHeader)] = NoSuchControl,
        [nameof(WrapperStrings.TipOpenCalendar)] = NoSuchControl,
        [nameof(WrapperStrings.TipClearDate)] = NoSuchControl,
        [nameof(WrapperStrings.TipClearTime)] = NoSuchControl,
        [nameof(WrapperStrings.TipAccept)] = NoSuchControl,
        [nameof(WrapperStrings.TipDismiss)] = NoSuchControl,
        [nameof(WrapperStrings.TipMoreOptions)] = NoSuchControl,
        [nameof(WrapperStrings.TipPageList)] = NoSuchControl,
        [nameof(WrapperStrings.TipItemList)] = NoSuchControl,
        [nameof(WrapperStrings.TipResizeColumn)] = NoSuchControl,
    };

    private static string[] PackageKeys =>
    [
        .. typeof(WrapperStrings)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => p.Name),
    ];

    [Fact]
    public void EveryPackageWordIsMapped_OrListedAsNeverShown()
    {
        string[] keys = PackageKeys;
        Assert.True(keys.Length > 60, $"only {keys.Length} key(s) found on WrapperStrings, so this checks nothing");

        string[] unmapped = [.. keys.Where(k => EditorWords.Resolve(k) == k && !NotShown.ContainsKey(k))];
        Assert.True(unmapped.Length == 0,
            $"{unmapped.Length} of the package's words would show in English in every language: "
            + string.Join(", ", unmapped)
            + ". Map each in EditorWords, with a translation in every locale, or list it in NotShown with the reason.");

        string[] stale = [.. NotShown.Keys.Where(k => !keys.Contains(k, StringComparer.Ordinal) || EditorWords.Resolve(k) != k)];
        Assert.True(stale.Length == 0, $"listed as never shown, but mapped or gone: {string.Join(", ", stale)}");
    }

    /// <summary>
    /// A text that lacks one of the package's placeholders shows without its value, and one with a
    /// placeholder too many is refused for the package's English.
    /// </summary>
    [Fact]
    public void EveryMappedWordHoldsThePlaceholdersOfThePackagesOwn()
    {
        Func<string, string> before = WrapperStrings.Resolver;
        List<string> wrong = [];
        int withPlaceholder = 0;

        try
        {
            WrapperStrings.Resolver = static key => key;

            foreach (PropertyInfo property in typeof(WrapperStrings)
                         .GetProperties(BindingFlags.Public | BindingFlags.Static)
                         .Where(p => p.PropertyType == typeof(string) && !NotShown.ContainsKey(p.Name)))
            {
                string english = (string)property.GetValue(null)!;
                string ours = EditorWords.Resolve(property.Name);

                foreach (string placeholder in new[] { "{0}", "{1}" })
                {
                    withPlaceholder += english.Contains(placeholder, StringComparison.Ordinal) ? 1 : 0;
                    if (english.Contains(placeholder, StringComparison.Ordinal) != ours.Contains(placeholder, StringComparison.Ordinal))
                    {
                        wrong.Add($"{property.Name} {placeholder}: package \"{english}\", ours \"{ours}\"");
                    }
                }
            }
        }
        finally
        {
            WrapperStrings.Resolver = before;
        }

        Assert.True(withPlaceholder >= 8, $"only {withPlaceholder} placeholder(s) met, so this checks nothing");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
