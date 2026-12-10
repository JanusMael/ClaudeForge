using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Architecture;

/// <summary>
/// Enforces the one architectural invariant the OpenCodeForge plan rests on:
/// <b><c>AgentForge.*</c> may never reference <c>ClaudeForge.*</c> or <c>OpenCode.*</c>.</b>
/// </summary>
/// <remarks>
/// <para>
/// The shared foundation only stays shared if it cannot see either product. Nothing in the
/// build enforces that — a <c>ProjectReference</c> in the wrong direction compiles perfectly
/// — so it regresses quietly. It already did: <c>LayeredEditors.Avalonia.Services</c>, a
/// product-neutral services library, referenced <c>ClaudeForge.Sdk</c> (as it was then named)
/// for years purely to name four dialog primitives. Nobody noticed because nothing looked.
/// </para>
/// <para>
/// <b>Two checks, because either alone has a blind spot:</b>
/// </para>
/// <list type="number">
///   <item><description>
///   <see cref="SharedProjectsNeverDeclareAProductReference"/> reads the <c>.csproj</c>
///   files. This is the leading indicator and the one that matters: a bad
///   <c>ProjectReference</c> is an architectural decision the moment it is written, even
///   before anything uses it.
///   </description></item>
///   <item><description>
///   <see cref="SharedAssembliesNeverReferenceAProduct"/> reads the compiled reference
///   tables, which catches violations that arrive without a direct <c>ProjectReference</c>
///   — a transitive leak, or a reference injected by a props/targets file.
///   </description></item>
/// </list>
/// <para>
/// The csproj check is not redundant: the compiler <b>omits unused references from the
/// assembly reference table entirely</b>, so a declared-but-not-yet-used bad reference is
/// invisible to reflection. Verified the hard way — an earlier version of this class had
/// only the reflection check, and adding a live reference from <c>AgentForge.Abstractions</c>
/// to a product project did not fail it. That is exactly the state a violation is in
/// immediately before someone starts depending on it, which is when it is cheapest to fix.
/// </para>
/// <para>
/// <b>The csproj check scans <c>tests/</c> as well as <c>src/</c>,</b> because a shared
/// <i>test</i> project pointed at a product is the same violation wearing a disguise: it
/// proves the shared assembly can no longer be exercised without the product, which is the
/// property the layering rule exists to protect. This gap was real — while
/// <c>ClaudeForge.Sdk.Claude</c> was being split out, <c>AgentForge.Sdk.Tests</c> briefly
/// referenced it, and neither check fired. The reflection check missed it because it only
/// inspects assemblies sitting in <i>this</i> test project's output directory, and one test
/// assembly does not land in another's.
/// </para>
/// </remarks>
public sealed class AssemblyLayeringTests
{
    /// <summary>Name prefixes that identify a product-specific assembly or project.</summary>
    private static readonly string[] ProductPrefixes = ["ClaudeForge", "OpenCode"];

    /// <summary>
    /// Filename globs selecting the product-neutral projects, across <c>src/</c> and <c>tests/</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ⚠ A shared project OUTSIDE the <c>AgentForge.*</c> prefix needs its own glob here, or it drops
    /// out of this scan entirely — and the vacuity guard below does NOT catch that, because the
    /// other <c>AgentForge.*</c> projects still satisfy "at least one". <c>JsonC</c> was that case
    /// until plans/00007 moved it to its own repository.
    /// </para>
    /// <para>
    /// ⓘ A family that leaves this tree takes its glob with it: <c>LayeredEditors.*</c>
    /// (plans/00005) and <c>JsonC</c> (plans/00007). A stale DLL left in a test output folder would
    /// otherwise be loaded and scanned as if it were still shared code built here, and JsonC now
    /// arrives in the output as a package, which this repository does not build.
    /// </para>
    /// </remarks>
    private static readonly string[] SharedProjectGlobs =
    [
        "AgentForge.*.csproj",
    ];

    // ── csproj-level check (the leading indicator) ───────────────────────────

    /// <summary>
    /// The directories a shared project can live in. <c>tests/</c> is included on
    /// purpose — see the class remarks.
    /// </summary>
    private static readonly string[] ScannedDirectories = ["src", "tests"];

    private static string FindRepositoryRoot()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 12 && !string.IsNullOrEmpty(dir); i++)
        {
            if (Directory.Exists(Path.Combine(dir, "src")))
            {
                return dir;
            }

            dir = Path.GetDirectoryName(dir);
        }

        throw new InvalidOperationException(
            $"Could not locate the repository root (a directory containing src/) by walking "
            + $"up from '{AppContext.BaseDirectory}'.");
    }

    private static IReadOnlyList<string> ScannedRoots =>
        [.. ScannedDirectories
             .Select(d => Path.Combine(FindRepositoryRoot(), d))
             .Where(Directory.Exists)];

    private static IReadOnlyList<string> SharedProjectFiles =>
        [.. ScannedRoots
             .SelectMany(root => SharedProjectGlobs.SelectMany(glob =>
                 Directory.GetFiles(root, glob, SearchOption.AllDirectories)))
             .Distinct(StringComparer.OrdinalIgnoreCase)];

    [Fact]
    public void AtLeastOneSharedProjectExists_SoTheseTestsAreNotVacuous()
    {
        // Without this, renaming the shared projects turns every assertion below into a
        // no-op pass — the classic way an architecture test quietly stops testing anything.
        Assert.True(
            SharedProjectFiles.Count > 0,
            $"No shared project matched {string.Join(", ", SharedProjectGlobs)} under {string.Join(" or ", ScannedRoots)}. "
            + "Either the shared projects were renamed (update this test) or they no longer "
            + "exist, in which case the layering rule is unguarded.");

        // Both roots must actually contribute, or a rename under one of them silently
        // narrows the guard while this test keeps passing on the other's projects.
        foreach (string root in ScannedRoots)
        {
            Assert.True(
                SharedProjectFiles.Any(p => p.StartsWith(root, StringComparison.OrdinalIgnoreCase)),
                $"No shared project matched {string.Join(", ", SharedProjectGlobs)} under '{root}', so that directory is "
                + "unguarded. If the shared projects there were renamed, update this test.");
        }
    }

    [Fact]
    public void SharedProjectsNeverDeclareAProductReference()
    {
        List<string> violations = [];

        foreach (string projectFile in SharedProjectFiles)
        {
            string shared = Path.GetFileNameWithoutExtension(projectFile);
            XDocument doc = XDocument.Load(projectFile);

            IEnumerable<string> referencePaths = doc
                                                 .Descendants()
                                                 .Where(e => e.Name.LocalName == "ProjectReference")
                                                 .Select(e => e.Attribute("Include")?.Value)
                                                 .Where(v => !string.IsNullOrEmpty(v))
                                                 .Select(v => v!);

            foreach (string reference in referencePaths)
            {
                // Check every path segment, not just the file name. A project file does not
                // have to be named after its directory — 'ClaudeForge.AvaloniaUI\Renamed.csproj'
                // is a real violation that a file-name-only check would wave through.
                string[] segments = reference.Replace('\\', '/').Split('/',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                bool isViolation = segments.Any(segment =>
                    ProductPrefixes.Any(p => segment.StartsWith(p, StringComparison.Ordinal)));

                if (isViolation)
                {
                    violations.Add($"{shared}.csproj -> {reference}");
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "A shared AgentForge project declares a ProjectReference to a product-specific "
            + "project, which breaks the foundation both apps are supposed to sit on:\n  "
            + string.Join("\n  ", violations)
            + "\n\nMove the shared type into AgentForge.Abstractions rather than pointing the "
            + "foundation at a product. If it genuinely needs product knowledge, it does not "
            + "belong in AgentForge.*.");
    }

    // ── compiled-reference check (catches transitive / injected leaks) ───────

    /// <summary>
    /// The test host's own directory holds every project's output, so the shared assemblies
    /// can be found without hardcoding a path out of the repo tree.
    /// </summary>
    private static string OutputDirectory =>
        Path.GetDirectoryName(typeof(AssemblyLayeringTests).Assembly.Location)!;

    [Fact]
    public void SharedAssembliesNeverReferenceAProduct()
    {
        // Mirrors SharedProjectGlobs.
        string[] assemblyGlobs = ["AgentForge.*.dll"];

        string[] sharedAssemblies =
        [
            .. assemblyGlobs
                .SelectMany(glob => Directory.GetFiles(OutputDirectory, glob))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

        Assert.True(
            sharedAssemblies.Length > 0,
            $"Nothing matching {string.Join(", ", assemblyGlobs)} in {OutputDirectory} — this "
            + "test cannot see the shared assemblies, so it is not guarding anything.");

        List<string> violations = [];

        foreach (string path in sharedAssemblies)
        {
            AssemblyName[] referenced;
            string shared;
            try
            {
                Assembly assembly = Assembly.LoadFrom(path);
                shared = assembly.GetName().Name ?? Path.GetFileNameWithoutExtension(path);
                referenced = assembly.GetReferencedAssemblies();
            }
            catch (Exception ex) when (ex is BadImageFormatException or FileLoadException)
            {
                continue; // not a managed assembly we can inspect
            }

            foreach (AssemblyName reference in referenced)
            {
                string name = reference.Name ?? string.Empty;
                if (ProductPrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)))
                {
                    violations.Add($"{shared} -> {name}");
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "A shared AgentForge assembly has a compiled reference to a product-specific "
            + "assembly:\n  " + string.Join("\n  ", violations)
            + "\n\nThis one fires even without a direct ProjectReference, so check props/"
            + "targets files and transitive references too.");
    }

    // ── the Raw package sits on top of the family, never under it ─────────────

    /// <summary>The project, assembly and package id that carry the raw-JSON reads.</summary>
    private const string RawProject = "AgentForge.Sdk.Raw";

    /// <summary>The package id <see cref="RawProject"/> publishes as.</summary>
    private const string RawPackageId = "Bennewitz.Ninja.AgentForge.Sdk.Raw";

    /// <summary>
    /// No shared library under <c>src/</c> may reference <c>AgentForge.Sdk.Raw</c>, by project or by
    /// package (plans/00011 decision 16).
    /// </summary>
    /// <remarks>
    /// Raw exists so a host can reach raw JSON while the typed surface of every other package stays
    /// free of it. The moment a shared library references Raw, that library's consumers inherit the
    /// raw surface whether they wanted it or not, and the typed replacements planned for Raw stop
    /// being able to retire it. Products and tests may reference it; the family below it may not.
    /// </remarks>
    [Fact]
    public void SharedSourceProjectsNeverReferenceRaw()
    {
        string srcRoot = Path.Combine(FindRepositoryRoot(), "src");
        string[] sharedSourceProjects =
        [
            .. SharedProjectFiles
                .Where(p => p.StartsWith(srcRoot, StringComparison.OrdinalIgnoreCase))
                .Where(p => !string.Equals(Path.GetFileNameWithoutExtension(p), RawProject,
                    StringComparison.OrdinalIgnoreCase)),
        ];

        Assert.True(
            sharedSourceProjects.Length > 0,
            $"No shared project other than {RawProject} was found under '{srcRoot}', so this guard "
            + "has nothing to check and would pass no matter what references Raw.");

        List<string> violations = [];

        foreach (string projectFile in sharedSourceProjects)
        {
            string shared = Path.GetFileNameWithoutExtension(projectFile);
            XDocument doc = XDocument.Load(projectFile);

            foreach (XElement reference in doc.Descendants())
            {
                string? include = reference.Attribute("Include")?.Value;
                if (string.IsNullOrEmpty(include))
                {
                    continue;
                }

                bool isViolation = reference.Name.LocalName switch
                {
                    "ProjectReference" => include.Replace('\\', '/')
                                                 .Split('/', StringSplitOptions.RemoveEmptyEntries
                                                             | StringSplitOptions.TrimEntries)
                                                 .Any(segment => segment.StartsWith(RawProject,
                                                     StringComparison.OrdinalIgnoreCase)),
                    "PackageReference" => string.Equals(include, RawPackageId,
                        StringComparison.OrdinalIgnoreCase),
                    _ => false,
                };

                if (isViolation)
                {
                    violations.Add($"{shared}.csproj -> {reference.Name.LocalName} {include}");
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            $"A shared library references {RawProject}, which hands the raw-JSON surface to every "
            + "consumer of that library:\n  " + string.Join("\n  ", violations)
            + "\n\nOnly products and tests may reference Raw. If a shared library needs a value Raw "
            + "exposes, give it a typed member in AgentForge.Sdk instead.");
    }
}
