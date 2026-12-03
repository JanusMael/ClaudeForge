using System.Text.RegularExpressions;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Architecture;

/// <summary>
/// No code under <c>src/</c> produces a default <c>ConfigScope</c> or <c>FootprintCategory</c>
/// (plans/00008 step 13b, decision 10).
/// </summary>
/// <remarks>
/// <para>
/// A default instance of either type names no ladder or catalog and throws from every member but
/// <c>ToString</c>. Until step 13b it silently meant Claude's <c>Managed</c> or
/// <c>SessionTranscripts</c>, and a dozen uninitialised <c>_lastScope</c> fields relied on that
/// without saying so. The failure has moved from a wrong answer to a runtime throw; this guard
/// moves it again, to review.
/// </para>
/// <para>
/// It is a source scan with comments stripped, so it sees syntax, not types: what it bans is the
/// shapes that produce a default — <c>default(T)</c>, a <c>T x = default</c> declaration,
/// <c>new T[n]</c>, a zero-argument <c>GetValueOrDefault()</c> anywhere (none exists in
/// <c>src/</c>; pass the value you mean instead), and a field of either type that is neither
/// initialised nor assigned in a constructor of a type the file declares (an
/// <c>[ObservableProperty]</c> field also counts its generated property's setter).
/// </para>
/// </remarks>
public sealed class NoDefaultScopeOrCategoryTests
{
    private const string Types = "(?:ConfigScope|FootprintCategory)";

    private static readonly (string Rule, Regex Pattern)[] BannedShapes =
    [
        ("default(T)", new Regex(@"\bdefault\s*\(\s*" + Types + @"\s*\)")),
        ("T x = default", new Regex(@"\b" + Types + @"\s+\w+\s*=\s*default\b")),
        ("new T[", new Regex(@"\bnew\s+" + Types + @"\s*\[")),
        ("GetValueOrDefault()", new Regex(@"\.GetValueOrDefault\(\s*\)")),
    ];

    private static readonly Regex FieldWithoutInitialiser = new(
        @"^\s*(?<observable>\[ObservableProperty\]\s*)?(?:\[[^\]]*\]\s*)*"
        + @"(?:(?:private|internal|protected|public|readonly|static|volatile)\s+)+"
        + Types + @"\s+(?<name>_?\w+)\s*;");

    [Fact]
    public void NoSourceProducesADefaultScopeOrCategory()
    {
        List<string> offenders = [.. Offenders(RepoRoot())];

        Assert.True(offenders.Count == 0,
            "A default ConfigScope or FootprintCategory names no ladder or catalog and throws on use "
            + "(plans/00008 step 13b). Take the value from a ladder or catalog, or initialise the field "
            + "to the scope you mean:\n  " + string.Join("\n  ", offenders));
    }

    /// <summary>The offending sites under <paramref name="root"/>'s <c>src/</c>, as <c>path:line rule</c>.</summary>
    internal static IEnumerable<string> Offenders(string root)
    {
        foreach (string file in Sources(root))
        {
            string code = ProductNeutralityTests.StripComments(File.ReadAllText(file));
            string[] lines = code.Split('\n');
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');

            for (int i = 0; i < lines.Length; i++)
            {
                foreach ((string rule, Regex pattern) in BannedShapes)
                {
                    if (pattern.IsMatch(lines[i]))
                    {
                        yield return $"{relative}:{i + 1} {rule}";
                    }
                }

                Match field = FieldWithoutInitialiser.Match(lines[i]);
                if (field.Success && !IsAssignedInAConstructor(code, field.Groups["name"].Value, field.Groups["observable"].Success))
                {
                    yield return $"{relative}:{i + 1} field '{field.Groups["name"].Value}' neither initialised nor assigned in a constructor";
                }
            }
        }
    }

    private static bool IsAssignedInAConstructor(string code, string fieldName, bool observable)
    {
        Regex assignment = new(@"\b" + Regex.Escape(fieldName) + @"\s*=(?!=)");
        Regex? propertyAssignment = null;
        if (observable)
        {
            string trimmed = fieldName.TrimStart('_');
            string property = char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
            propertyAssignment = new Regex(@"\b" + Regex.Escape(property) + @"\s*=(?!=)");
        }

        return ConstructorBodies(code).Any(body =>
            assignment.IsMatch(body) || propertyAssignment?.IsMatch(body) == true);
    }

    /// <summary>
    /// The bodies of every constructor of every type declared in <paramref name="code"/>: a block
    /// body brace-matched, or an expression body up to its semicolon.
    /// </summary>
    /// <remarks>
    /// ⚠ Assignment anywhere in the file is not enough: the <c>_lastScope</c> fields are reassigned
    /// in ordinary methods, so a removed initialiser went unseen until this looked at constructors
    /// only (canaried).
    /// </remarks>
    private static IEnumerable<string> ConstructorBodies(string code)
    {
        HashSet<string> typeNames = [.. Regex.Matches(code, @"\b(?:class|struct|record)\s+(\w+)")
            .Select(m => m.Groups[1].Value)];

        foreach (Match ctor in Regex.Matches(code, @"\b(?:public|internal|private|protected)\s+(?<name>\w+)\s*\("))
        {
            if (!typeNames.Contains(ctor.Groups["name"].Value))
            {
                continue;
            }

            int brace = code.IndexOf('{', ctor.Index);
            int arrow = code.IndexOf("=>", ctor.Index, StringComparison.Ordinal);
            int semicolon = code.IndexOf(';', ctor.Index);
            if (arrow >= 0 && (brace < 0 || arrow < brace) && semicolon > arrow)
            {
                yield return code[arrow..semicolon];
                continue;
            }

            if (brace < 0)
            {
                continue;
            }

            int depth = 0;
            for (int i = brace; i < code.Length; i++)
            {
                depth += code[i] == '{' ? 1 : code[i] == '}' ? -1 : 0;
                if (depth == 0)
                {
                    yield return code[brace..(i + 1)];
                    break;
                }
            }
        }
    }

    private static IEnumerable<string> Sources(string root)
    {
        string src = Path.Combine(root, "src");
        return Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(path =>
            {
                string[] parts = Path.GetRelativePath(src, path)
                    .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return !parts.Contains("bin", StringComparer.OrdinalIgnoreCase)
                       && !parts.Contains("obj", StringComparer.OrdinalIgnoreCase);
            })
            .Order(StringComparer.Ordinal);
    }

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 12 && !string.IsNullOrEmpty(dir); i++)
        {
            if (Directory.Exists(Path.Combine(dir, "src")) && Directory.Exists(Path.Combine(dir, "tests")))
            {
                return dir;
            }

            dir = Path.GetDirectoryName(dir);
        }

        throw new InvalidOperationException(
            $"Could not locate the repo root by walking up from '{AppContext.BaseDirectory}'.");
    }
}
