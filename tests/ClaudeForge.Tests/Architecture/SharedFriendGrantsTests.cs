using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Architecture;

/// <summary>
/// Each family's friend grants live in one shared, linked file: the AgentForge projects link
/// <c>AssemblyInfo.InternalsVisibleTo.AgentForge.cs</c>, the ClaudeForge projects link
/// <c>AssemblyInfo.InternalsVisibleTo.ClaudeForge.cs</c>, and no project declares a grant of its own.
/// AgentForge grants to AgentForge, and outside it only to the ClaudeForge test assemblies that
/// plans/00011 decision 6 names.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The failure this closes is drift back, one project at a time.</b> Adding
/// <c>&lt;InternalsVisibleTo Include="X"/&gt;</c> to a single csproj works, builds clean, and
/// quietly re-creates the state the shared files replaced: a grant set that can only be known by
/// reading every project. Nothing else would notice.
/// </para>
/// <para>
/// ⭐ <b>The second failure is a product reaching AgentForge internals again</b> (plans/00011
/// decision 7). The family is moving to its own repository; a grant to a ClaudeForge product
/// assembly builds clean here and breaks the moment the two are apart. Only the named test
/// assemblies may cross, each for a Claude-data seam.
/// </para>
/// <para>
/// ⚠ <b>Two spellings both count.</b> Before the consolidation this repo used the SDK item in
/// most projects and the raw <c>&lt;AssemblyAttribute Include="…InternalsVisibleTo"&gt;</c> in
/// three. A guard that knew only the first would have called those three clean.
/// </para>
/// <para>
/// ⓘ <b>A wrong link PATH cannot reach this guard</b>, and does not need to: a
/// <c>&lt;Compile&gt;</c> item naming a file that does not exist fails the build outright with
/// CS2001. What the build cannot catch is a project that links nothing, or the other family's
/// file, which is why the link test asserts the exact file.
/// </para>
/// </remarks>
public sealed class SharedFriendGrantsTests
{
    private const string AgentForgeFile = "AssemblyInfo.InternalsVisibleTo.AgentForge.cs";
    private const string ClaudeForgeFile = "AssemblyInfo.InternalsVisibleTo.ClaudeForge.cs";
    private const string AgentForgePrefix = "AgentForge.";

    /// <summary>
    /// The only names outside its family that AgentForge may grant to: ClaudeForge test assemblies
    /// that drive an AgentForge seam with Claude's own data (plans/00011 decision 6, step 2).
    /// </summary>
    private static readonly string[] AgentForgeExternalGrants =
    [
        "ClaudeForge.Sdk.Claude.Tests", // AgentForge.Core's SchemaRegistry over Claude's schemas
        "ClaudeForge.Tests",            // the Shell's SearchViewModel.ExecuteSearch over Claude's rows
    ];

    private static readonly Regex GrantPattern = new(
        @"^\s*\[assembly:\s*InternalsVisibleTo\(""(?<name>[^""]+)""\)\]",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    [Fact]
    public void TheSharedGrantFiles_SitBesideTheSolution()
    {
        string repoRoot = FindRepoRoot();

        foreach (string file in new[] { AgentForgeFile, ClaudeForgeFile })
        {
            Assert.True(
                File.Exists(Path.Combine(repoRoot, file)),
                $"Expected {file} at the repo root, beside ClaudeForge.slnx. Every project of its "
                + "family links it by a relative path from there; moving it means updating all of them.");

            // The premise. A file that exists but grants nothing would leave every test below
            // passing over a set of internals no longer visible to anyone.
            Assert.NotEmpty(GrantsIn(repoRoot, file));
        }

        Assert.False(
            File.Exists(Path.Combine(repoRoot, "AssemblyInfo.InternalsVisibleTo.cs")),
            "The solution-wide AssemblyInfo.InternalsVisibleTo.cs is back. plans/00011 decision 7 "
            + "split it by family; a project linking it would grant AgentForge's internals to "
            + "every ClaudeForge assembly again.");
    }

    [Fact]
    public void EveryProject_LinksItsFamilysGrantFile_ByARelativeForwardSlashedPath()
    {
        string repoRoot = FindRepoRoot();
        List<string> failures = [];

        foreach (string path in EnumerateProjects(repoRoot))
        {
            string expected = "../../" + FamilyFileFor(path);
            List<string> links = XDocument.Load(path)
                .Descendants()
                .Where(e => e.Name.LocalName == "Compile")
                .Select(e => e.Attribute("Include")?.Value)
                .OfType<string>()
                .Where(v => Path.GetFileName(v.Replace('\\', '/')).StartsWith("AssemblyInfo.InternalsVisibleTo", StringComparison.Ordinal))
                .ToList();

            if (links.Count != 1 || !string.Equals(links[0], expected, StringComparison.Ordinal))
            {
                failures.Add(
                    $"  • {Rel(repoRoot, path)} links [{string.Join(", ", links)}]. Expected exactly "
                    + $"'{expected}': its own family's file, once, relative and forward-slashed. A "
                    + "backslash breaks the Linux and macOS builds this repo publishes for, and the "
                    + "other family's file grants the wrong set.");
            }
        }

        MessageAssert.Equal(0, failures.Count, "Grant links are wrong:\n" + string.Join("\n", failures));
    }

    [Fact]
    public void AgentForge_GrantsOnlyToItsFamily_AndTheNamedClaudeForgeTestAssemblies()
    {
        string repoRoot = FindRepoRoot();
        IReadOnlyList<string> grants = GrantsIn(repoRoot, AgentForgeFile);

        List<string> outside = grants
            .Where(n => !n.StartsWith(AgentForgePrefix, StringComparison.Ordinal))
            .ToList();
        List<string> unexpected = outside
            .Where(n => !AgentForgeExternalGrants.Contains(n, StringComparer.Ordinal))
            .ToList();

        MessageAssert.Equal(
            0,
            unexpected.Count,
            $"{AgentForgeFile} grants outside the AgentForge family to: {string.Join(", ", unexpected)}. "
            + "Only the ClaudeForge test assemblies plans/00011 decision 6 names may cross; a product "
            + "assembly reaching AgentForge internals is the coupling the move removes.");

        // Every allowed outsider is a test assembly, and is still needed. An entry left in the
        // allow-list after its seam goes would let the next grant to that name through unreviewed.
        Assert.All(AgentForgeExternalGrants, n => Assert.EndsWith(".Tests", n, StringComparison.Ordinal));
        Assert.Equal(
            AgentForgeExternalGrants.Order(StringComparer.Ordinal),
            outside.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ClaudeForge_GrantsOnlyToClaudeForge()
    {
        string repoRoot = FindRepoRoot();
        List<string> foreign = GrantsIn(repoRoot, ClaudeForgeFile)
            .Where(n => n != "ClaudeForge" && !n.StartsWith("ClaudeForge.", StringComparison.Ordinal))
            .ToList();

        MessageAssert.Equal(
            0,
            foreign.Count,
            $"{ClaudeForgeFile} grants to {string.Join(", ", foreign)}. AgentForge never references "
            + "ClaudeForge, so such a grant reaches nothing, and it does not belong in this family's file.");
    }

    [Fact]
    public void NoProject_DeclaresItsOwnFriendGrant()
    {
        string repoRoot = FindRepoRoot();
        List<string> failures = [];

        foreach (string path in EnumerateProjects(repoRoot))
        {
            XDocument doc = XDocument.Load(path);

            foreach (XElement el in doc.Descendants())
            {
                string tag = el.Name.LocalName;

                // Spelling 1: the SDK item.
                if (tag == "InternalsVisibleTo")
                {
                    failures.Add(
                        $"  • {Rel(repoRoot, path)} declares <InternalsVisibleTo "
                        + $"Include=\"{el.Attribute("Include")?.Value}\"/>.");
                }

                // Spelling 2: the raw assembly attribute. Three projects used this form, and a
                // guard that only knew spelling 1 would have reported them clean.
                if (tag == "AssemblyAttribute"
                    && (el.Attribute("Include")?.Value ?? string.Empty)
                        .EndsWith("InternalsVisibleTo", StringComparison.Ordinal))
                {
                    string target = el.Elements()
                        .FirstOrDefault(c => c.Name.LocalName == "_Parameter1")?.Value ?? "?";
                    failures.Add(
                        $"  • {Rel(repoRoot, path)} declares a raw InternalsVisibleTo "
                        + $"AssemblyAttribute for '{target}'.");
                }
            }
        }

        MessageAssert.Equal(
            0,
            failures.Count,
            "Friend grants belong in the family's shared file, not in individual projects — a "
            + "per-project grant re-creates the scattered set the shared files replaced, and builds "
            + "clean while doing it:\n" + string.Join("\n", failures));
    }

    private static string FamilyFileFor(string csprojPath)
        => Path.GetFileNameWithoutExtension(csprojPath).StartsWith(AgentForgePrefix, StringComparison.Ordinal)
            ? AgentForgeFile
            : ClaudeForgeFile;

    private static IReadOnlyList<string> GrantsIn(string repoRoot, string file)
        => GrantPattern.Matches(File.ReadAllText(Path.Combine(repoRoot, file)))
            .Select(m => m.Groups["name"].Value)
            .ToList();

    private static IEnumerable<string> EnumerateProjects(string repoRoot)
        => new[] { "src", "tests" }
            .SelectMany(d => Directory.EnumerateFiles(
                Path.Combine(repoRoot, d), "*.csproj", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal);

    private static string Rel(string repoRoot, string path)
        => Path.GetRelativePath(repoRoot, path).Replace('\\', '/');

    /// <summary>Matches <c>BuildFilePathIntegrityTests.FindRepoRoot()</c>.</summary>
    private static string FindRepoRoot()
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
