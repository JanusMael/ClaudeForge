namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.Navigation;

/// <summary>
/// The neutral half of the page-layout seam: turning a flat schema into an ordered set of editor
/// pages, declared by a product that does not exist. Ported from ClaudeForge.Tests'
/// <c>SchemaPageLayoutTests</c> (plans/00008 step 15); the two tests there that check Claude's own
/// layout stay behind.
/// </summary>
public sealed class SchemaPageLayoutTests
{
    private static SchemaNode Node(string name)
    {
        return new SchemaNode(name, name);
    }

    private static SchemaPageLayout Layout(
        Dictionary<string, string> map,
        string[] order,
        Dictionary<string, string>? descriptions = null,
        string fallback = "Everything Else")
    {
        return new SchemaPageLayout
        {
            PropertyToPage = map,
            PageOrder = order,
            FallbackPage = fallback,
            PageDescriptions = descriptions
                               ?? new Dictionary<string, string>(StringComparer.Ordinal),
        };
    }

    [Fact]
    public void Arrange_EmitsPagesInTheDeclaredOrder_NotSchemaOrderAndNotAlphabetically()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["bolt"] = "Parts",
                ["paint"] = "Finish",
            },
            ["Parts", "Finish"]);

        // Schema order (paint first) and alphabetical order both put "Finish" first; only
        // reading PageOrder produces Parts-then-Finish.
        IReadOnlyList<SchemaPage> pages = layout.Arrange([Node("paint"), Node("bolt")]);

        Assert.Equal(
            new[] { "Parts", "Finish" },
            pages.Select(p => p.Title).ToArray());
    }

    [Fact]
    public void Arrange_SkipsDeclaredPagesThatGotNoProperties()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["bolt"] = "Parts" },
            ["Parts", "Finish", "Safety"]);

        IReadOnlyList<SchemaPage> pages = layout.Arrange([Node("bolt")]);

        MessageAssert.SequenceEqual(
            new[] { "Parts" },
            pages.Select(p => p.Title).ToArray(),
            "A page with nothing on it must not become an empty nav node.");
    }

    [Fact]
    public void Arrange_SendsUnmappedPropertiesToTheFallbackPage()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["bolt"] = "Parts" },
            ["Parts", "Everything Else"]);

        IReadOnlyList<SchemaPage> pages = layout.Arrange([Node("bolt"), Node("mystery")]);

        SchemaPage fallback = pages.Single(p => p.Title == "Everything Else");
        MessageAssert.SequenceEqual(
            new[] { "mystery" },
            fallback.Nodes.Select(n => n.Name).ToArray(),
            "A schema property nobody filed must still be reachable.");
    }

    [Fact]
    public void Arrange_KeepsTheFallbackPageInItsDeclaredPosition()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["paint"] = "Finish" },
            ["Everything Else", "Finish"]);

        IReadOnlyList<SchemaPage> pages = layout.Arrange([Node("paint"), Node("mystery")]);

        Assert.Equal(
            new[] { "Everything Else", "Finish" },
            pages.Select(p => p.Title).ToArray());
    }

    [Fact]
    public void Arrange_AppendsUndeclaredPagesAlphabetically_AfterTheOrderedOnes()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["bolt"] = "Parts",
                ["stripe"] = "Zebra",
                ["ant"] = "Alpha",
            },
            ["Parts"]);

        IReadOnlyList<SchemaPage> pages = layout.Arrange([Node("stripe"), Node("ant"), Node("bolt")]);

        MessageAssert.SequenceEqual(
            new[] { "Parts", "Alpha", "Zebra" },
            pages.Select(p => p.Title).ToArray(),
            "Declared pages first in declared order, then the rest sorted — never dropped.");
    }

    [Fact]
    public void Arrange_PreservesSchemaOrderWithinAPage()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["c"] = "Parts",
                ["a"] = "Parts",
                ["b"] = "Parts",
            },
            ["Parts"]);

        IReadOnlyList<SchemaPage> pages = layout.Arrange([Node("c"), Node("a"), Node("b")]);

        MessageAssert.SequenceEqual(
            new[] { "c", "a", "b" },
            pages.Single().Nodes.Select(n => n.Name).ToArray(),
            "Property order on a page is the schema's, not alphabetical.");
    }

    [Fact]
    public void Arrange_AttachesTheDeclaredDescription_AndEmptyWhenThereIsNone()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["bolt"] = "Parts",
                ["paint"] = "Finish",
            },
            ["Parts", "Finish"],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Parts"] = "Nuts and bolts." });

        IReadOnlyList<SchemaPage> pages = layout.Arrange([Node("bolt"), Node("paint")]);

        Assert.Equal("Nuts and bolts.", pages.Single(p => p.Title == "Parts").Description);
        MessageAssert.Equal(string.Empty, pages.Single(p => p.Title == "Finish").Description,
            "A page with no declared description gets an empty one, not a missing key throw.");
    }

    [Fact]
    public void Arrange_WithoutAnyDescriptionsDeclared_GivesEveryPageAnEmptyOne()
    {
        SchemaPageLayout layout = new()
        {
            PropertyToPage = new Dictionary<string, string>(StringComparer.Ordinal) { ["bolt"] = "Parts" },
            PageOrder = ["Parts"],
            FallbackPage = "Other",
        };

        SchemaPage page = Assert.Single(layout.Arrange([Node("bolt")]));

        MessageAssert.Equal(new SchemaPage("Parts", string.Empty, page.Nodes), page,
            "The default description table is empty, so the page's description is empty.");
    }

    [Fact]
    public void Arrange_EmptySchema_ProducesNoPages_AndNullIsRefused()
    {
        SchemaPageLayout layout = Layout(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["bolt"] = "Parts" },
            ["Parts"]);

        Assert.Empty(layout.Arrange([]));
        Assert.Throws<ArgumentNullException>(() => layout.Arrange(null!));
    }
}
