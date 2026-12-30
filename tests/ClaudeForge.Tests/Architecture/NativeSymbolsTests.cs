namespace Bennewitz.Ninja.ClaudeForge.Tests.Architecture;

/// <summary>
/// The native libraries reach this project's output and their debug symbols do not, which is what
/// <c>LeaveNativeSymbolsInTheCache</c> in the root <c>Directory.Build.targets</c> is for. Without
/// that target every build copies hundreds of megabytes of <c>.pdb</c> files here, and nothing fails.
/// </summary>
public sealed class NativeSymbolsTests
{
    [Fact]
    public void TheOutput_HoldsTheNativeLibraries_AndNoneOfTheirSymbols()
    {
        string[] files = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "lib*", SearchOption.AllDirectories)
            .Select(path => Path.GetFileName(path))
            .ToArray();

        // The libraries first: an output that held none would pass the second check without testing
        // anything, and a rule that removed them with their symbols would be the worse defect.
        Assert.Contains(files, name => name.StartsWith("libSkiaSharp.", StringComparison.OrdinalIgnoreCase)
                                       && !name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(files, name => name.StartsWith("libHarfBuzzSharp.", StringComparison.OrdinalIgnoreCase)
                                       && !name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(files, name => name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase));
    }
}
