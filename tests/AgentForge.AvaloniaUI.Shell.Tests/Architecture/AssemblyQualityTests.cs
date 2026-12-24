using System.Reflection;
using System.Xml.Linq;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AssemblyQuality;
using Bennewitz.Ninja.AssemblyQuality.Rules;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.Architecture;

/// <summary>
/// The six <c>Bennewitz.Ninja.AssemblyQuality</c> rules over the compiled <c>AgentForge.*</c>
/// assemblies: what a consumer of the published packages actually binds against. ClaudeForge's own
/// assemblies are held to the same rules by <c>ClaudeForge.Tests</c>' class of the same name
/// (plans/00011 step 4).
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A clean result has to mean something</b>, so every rule is held to three things at once
/// (plans/00010 decision 8): zero findings, nothing <c>Skipped</c>, and a non-zero
/// <c>Inspected</c>. The first alone passes a scan that loaded nothing; the second alone passes a
/// scan that examined only what it could load.
/// </para>
/// <para>
/// ⛔ <b>No literal list of subjects.</b> They are every <c>AgentForge.*</c> project directly under
/// <c>src/</c>, so a new one joins the scan by existing, and each must be packable. In package mode
/// they arrive from the packages, so the canary runs these rules over the published shape.
/// </para>
/// <para>What each rule replaces or adds to:</para>
/// <list type="table">
///   <item><term>BNAQ1001</term><description>Every assembly. Replaced the Sdk-only
///   <c>PublicSurfaceContractTests.EveryAsyncMethod_HasRequiredCancellationToken</c>.</description></item>
///   <item><term>BNAQ1002</term><description><c>AgentForge.Sdk</c> only, by plans/00010 decision 6:
///   <c>JsonNode</c> is the settings model's currency in Core, Abstractions and the Shell, and what
///   <c>AgentForge.Sdk.Raw</c> exists to expose. Replaced
///   <c>NoPublicApi_LeaksSystemTextJsonNodes</c>.</description></item>
///   <item><term>BNAQ1003</term><description>No reference to a product. The compiler drops an unused
///   reference, which this rule therefore cannot see; <c>AssemblyLayeringTests</c> reads the csproj
///   XML for those.</description></item>
///   <item><term>BNAQ1004</term><description>Internal types included. The <c>.Avalonia</c> segments
///   it found are why plans/00010 step R renamed them.</description></item>
///   <item><term>BNAQ1005</term><description>A grant may name an AgentForge project or one of
///   <see cref="AgentForgeExternalFriends"/>, and nothing else.</description></item>
///   <item><term>BNAQ1006</term><description>Near-vacuous in project mode, and meaningful in the
///   package canary, where published binaries meet newer dependencies.</description></item>
/// </list>
/// </remarks>
public sealed class AssemblyQualityTests
{
    /// <summary>Name prefixes that identify a product, which no AgentForge assembly may reference.</summary>
    private static readonly string[] ProductPrefixes = ["ClaudeForge", "OpenCode"];

    private const string Family = "AgentForge.*";
    private const string SdkAssemblyName = "AgentForge.Sdk";

    private static readonly Lazy<IReadOnlyList<Assembly>> Subjects = new(Discover);

    [Fact]
    public void BNAQ1001_NoPackedAssemblyDefaultsACancellationToken()
    {
        AssertClean(new CancellationTokenRule(), Subjects.Value);
    }

    [Fact]
    public void BNAQ1002_TheSdkLeaksNoJsonNodeOrNewtonsoftType()
    {
        Assembly sdk = Assert.Single(Subjects.Value, a => a.GetName().Name == SdkAssemblyName);
        AssertClean(new SurfaceLeakRule(), [sdk]);
    }

    [Fact]
    public void BNAQ1003_SharedAssembliesReferenceNoProduct()
    {
        AssertClean(new ForbiddenReferenceRule(ProductPrefixes), Subjects.Value);
    }

    [Fact]
    public void BNAQ1004_NoNamespaceSegmentShadowsAReferencedRoot()
    {
        AssertClean(NamespaceShadowRule.IncludingInternalTypes(), Subjects.Value);
    }

    [Fact]
    public void BNAQ1005_EveryFriendGrantNamesAProjectInThisRepository()
    {
        string root = FindRepositoryRoot();
        string[] allowed =
        [
            .. new[] { "src", "tests" }
                .SelectMany(d => Directory.GetDirectories(Path.Combine(root, d), Family))
                .SelectMany(d => Directory.GetFiles(d, "*.csproj"))
                .Select(Path.GetFileNameWithoutExtension)
                .OfType<string>(),
            .. AgentForgeExternalFriends.TestAssemblies,
        ];

        AssertClean(new FriendGrantRule(allowed), Subjects.Value);
    }

    [Fact]
    public void BNAQ1006_EveryReferenceResolvesAndEveryInternalIsStillGranted()
    {
        AssertClean(new FriendReferenceRule(), Subjects.Value);
    }

    [Fact]
    public void TheScanCoversBothLayers_SoNoRuleAboveIsVacuous()
    {
        // The two layers of the family: the SDK, and the shell that is built on it.
        Assert.Contains(Subjects.Value, a => a.GetName().Name == SdkAssemblyName);
        Assert.Contains(Subjects.Value, a => a.GetName().Name == "AgentForge.AvaloniaUI.Shell");

        // ⚠ The subject is the assembly the compiler bound, not whatever a name resolved to.
        Assembly sdk = typeof(IAgentConfigClient).Assembly;
        Assert.Same(sdk, Assert.Single(Subjects.Value, a => a.GetName().Name == sdk.GetName().Name));
    }

    // ── the scan ──────────────────────────────────────────────────────────────

    private static IReadOnlyList<Assembly> Discover() =>
    [
        .. Directory.GetDirectories(Path.Combine(FindRepositoryRoot(), "src"), Family)
            .Order(StringComparer.Ordinal)
            .Select(dir => Directory.GetFiles(dir, "*.csproj"))
            .Where(projects => projects.Length > 0)
            .Select(projects => LoadPackable(Assert.Single(projects))),
    ];

    private static Assembly LoadPackable(string csproj)
    {
        string? packable = XDocument.Load(csproj).Descendants()
            .Where(e => e.Name.LocalName == "IsPackable")
            .Select(e => e.Value.Trim())
            .LastOrDefault();
        Assert.True(packable == "true", csproj + " is an AgentForge library but is not packable.");

        string name = Path.GetFileNameWithoutExtension(csproj);
        Assembly assembly = Assembly.Load(new AssemblyName(name));
        Assert.Equal(name, assembly.GetName().Name);
        return assembly;
    }

    private static string FindRepositoryRoot()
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

        throw new InvalidOperationException("No directory holding src/ and tests/ above " + AppContext.BaseDirectory);
    }

    // ── the assertion ─────────────────────────────────────────────────────────

    private static void AssertClean(IAssemblyRule rule, IReadOnlyList<Assembly> subjects)
    {
        Assert.NotEmpty(subjects);

        AssemblyRuleResult result = rule.Analyze(AssemblyScanContext.Of([.. subjects]));
        string scope = rule.Id + " over " + string.Join(", ", subjects.Select(a => a.GetName().Name));

        Assert.True(result.Inspected > 0,
            scope + " inspected nothing, so a clean result would mean nothing.");

        // ⚠ Assert.Empty shortens each entry and cuts off what would not load and why.
        Assert.True(result.Skipped.Count == 0,
            scope + " skipped " + result.Skipped.Count + ":\n  " + string.Join("\n  ", result.Skipped));

        Assert.True(result.Findings.Count == 0,
            scope + " (" + rule.Summary + ") found " + result.Findings.Count + ":\n  "
            + string.Join("\n  ", result.Findings.Select(f => f.ToString())));
    }
}
