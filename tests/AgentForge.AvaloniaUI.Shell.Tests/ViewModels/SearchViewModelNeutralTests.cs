using System.Collections.ObjectModel;

using Bennewitz.Ninja.ScopedEditors.ViewModels;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels;

/// <summary>
/// The parts of <see cref="SearchViewModel"/> that ClaudeForge.Tests' <c>SearchViewModelTests</c>
/// covers through Claude's tree and pinned rows, ported against a fabricated product
/// (plans/00008 step 15): the loading guard, phrase quoting, snippet building, trigger misses and
/// disposal. Tree flattening joined them in plans/00011 step 2. <see cref="SearchViewModelSeamTests"/> holds the rest of the neutral seam.
/// </summary>
public sealed class SearchViewModelNeutralTests
{
    private static ObservableCollection<NavigationNodeViewModel> Tree()
    {
        NavigationNodeViewModel header = new("Widget Forge");
        header.Children.Add(new NavigationNodeViewModel("Widgets"));
        return [header];
    }

    private static SyntheticSearchEntry Entry(string id, SearchTrigger trigger) => new()
    {
        Id = id,
        Trigger = trigger,
        FindTarget = tree => tree.SelectMany(n => n.Children).FirstOrDefault(n => n.Title == "Widgets"),
        SectionTitle = "Widget Forge",
        GroupTitle = "Widgets",
        DisplayName = id,
        PropertyKey = id,
        Suppresses = [],
    };

    // ── Loading guard ────────────────────────────────────────────────────────

    [Fact]
    public void ExecuteSearch_WhileLoading_ReturnsEarly_AndClearsEarlierResults()
    {
        bool loading = false;
        ObservableCollection<NavigationNodeViewModel> tree = Tree();
        SearchViewModel vm = new(() => tree, () => loading, () => [Entry("pinned", new SearchTrigger { Phrases = ["widget"] })]);

        vm.ExecuteSearch("widget");
        Assert.NotEmpty(vm.SearchResults);

        loading = true;
        vm.ExecuteSearch("widget");

        MessageAssert.Equal(0, vm.SearchResults.Count,
            "A half-built tree must not be searched; the previous pass's rows are cleared too.");
    }

    // ── Triggers ─────────────────────────────────────────────────────────────

    [Fact]
    public void ANonMatchingTrigger_AddsNoRow_WhileAMatchingOneDoes()
    {
        ObservableCollection<NavigationNodeViewModel> tree = Tree();
        SearchViewModel vm = new(() => tree, () => false, () =>
        [
            Entry("miss", new SearchTrigger { Phrases = ["sprocket"] }),
            Entry("hit", new SearchTrigger { Phrases = ["widget"] }),
        ]);

        vm.ExecuteSearch("widget");

        MessageAssert.SequenceEqual(new[] { "hit" }, vm.SearchResults.Select(r => r.PropertyKey).ToArray(),
            "Only an entry whose trigger fires contributes a row.");
        Assert.True(vm.IsSearchOpen);
    }

    // ── Phrase quotes ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("\"widget.size\"", "widget.size")]
    [InlineData("'widget.size'", "widget.size")]
    [InlineData("“widget.size”", "widget.size")]
    [InlineData("‘widget.size’", "widget.size")]
    [InlineData("\"widget.size", "\"widget.size")]
    [InlineData("widget.size'", "widget.size'")]
    [InlineData("\"widget.size'", "\"widget.size'")]
    [InlineData("widget.size", "widget.size")]
    [InlineData("\"", "\"")]
    [InlineData("", "")]
    public void StripPhraseQuotes_StripsOnlyAMatchedPair(string input, string expected)
    {
        Assert.Equal(expected, SearchViewModel.StripPhraseQuotes(input));
    }

    [Fact]
    public void ExecuteSearch_AQuotedEmptyPhrase_FindsNothing()
    {
        ObservableCollection<NavigationNodeViewModel> tree = Tree();
        SearchViewModel vm = new(() => tree, () => false);

        vm.ExecuteSearch("\"\"");

        Assert.Empty(vm.SearchResults);
        Assert.False(vm.IsSearchOpen);
    }

    // ── Snippets ─────────────────────────────────────────────────────────────

    [Fact]
    public void BuildSnippet_EmptyText_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, SearchViewModel.BuildSnippet(string.Empty, "x", 50));
    }

    [Fact]
    public void BuildSnippet_NoMatch_TruncatesLongTextAndKeepsShortText()
    {
        string snip = SearchViewModel.BuildSnippet(new string('a', 200), "needle", 50);

        Assert.Equal(new string('a', 50) + "…", snip);
        MessageAssert.Equal("short", SearchViewModel.BuildSnippet("short", "needle", 50),
            "Text that fits is returned whole, with no ellipsis.");
    }

    [Fact]
    public void BuildSnippet_MatchInTheMiddle_IsWindowedWithEllipsesOnBothSides()
    {
        string text = new string('a', 40) + "needle" + new string('b', 40);

        string snip = SearchViewModel.BuildSnippet(text, "NEEDLE", 70);

        MessageAssert.Equal("…" + new string('a', 20) + "needle" + new string('b', 30) + "…", snip,
            "20 characters before the case-insensitive match, 30 after, elided on both sides.");
    }

    [Fact]
    public void BuildSnippet_MatchAtTheStart_HasNoLeadingEllipsis()
    {
        string snip = SearchViewModel.BuildSnippet("needle is the first word", "needle", 70);

        Assert.Equal("needle is the first word", snip);
    }

    [Fact]
    public void ExecuteSearch_SchemaHit_CarriesTheWindowedSnippet_AndTheFullDescription()
    {
        string description = new string('a', 40) + "gizmo" + new string('b', 40);
        NavigationNodeViewModel page = new("Widgets")
        {
            Editor = new GroupEditor([new SchemaNode("widget.size", "size") { Description = description }]),
        };
        NavigationNodeViewModel header = new("Widget Forge");
        header.Children.Add(page);
        ObservableCollection<NavigationNodeViewModel> tree = [header];
        SearchViewModel vm = new(() => tree, () => false);

        vm.ExecuteSearch("gizmo");

        SearchResultViewModel row = Assert.Single(vm.SearchResults);
        Assert.StartsWith("…", row.Snippet, StringComparison.Ordinal);
        Assert.EndsWith("…", row.Snippet, StringComparison.Ordinal);
        Assert.Equal(description, row.FullDescription);
    }

    // ── Tree flattening ──────────────────────────────────────────────────────

    [Fact]
    public void FlattenSchemaNodes_EmptyInput_YieldsEmpty()
    {
        Assert.Empty(SearchViewModel.FlattenSchemaNodes([]).ToList());
    }

    [Fact]
    public void FlattenSchemaNodes_FlatList_YieldsEachNodeOnce()
    {
        SchemaNode[] nodes =
        [
            new SchemaNode("a", "a"),
            new SchemaNode("b", "b"),
            new SchemaNode("c", "c"),
        ];

        List<SchemaNode> result = SearchViewModel.FlattenSchemaNodes(nodes).ToList();

        Assert.Equal(new[] { "a", "b", "c" }, result.Select(n => n.Name).ToArray());
    }

    [Fact]
    public void FlattenSchemaNodes_NestedTree_YieldsDepthFirst()
    {
        // widget
        //   └─ size
        //   └─ finish
        //         └─ colour
        SchemaNode widget = new("widget", "widget")
        {
            Properties =
            [
                new SchemaNode("widget.size", "size"),
                new SchemaNode("widget.finish", "finish")
                {
                    Properties = [new SchemaNode("widget.finish.colour", "colour")],
                },
            ],
        };
        SchemaNode top = new("sprocket", "sprocket");

        List<SchemaNode> result = SearchViewModel.FlattenSchemaNodes([top, widget]).ToList();

        MessageAssert.SequenceEqual(
            new[] { "sprocket", "widget", "size", "finish", "colour" },
            result.Select(n => n.Name).ToArray(),
            "Depth-first: each parent appears before its children.");
    }

    // ── Lifecycle ────────────────────────────────────────────────────────────

    [Fact]
    public void Dispose_IsIdempotent()
    {
        SearchViewModel vm = new(() => [], () => false);

        Assert.Null(Record.Exception(vm.Dispose));
        MessageAssert.Null(Record.Exception(vm.Dispose), "A second Dispose must be a no-op, not a throw.");
    }

    [Fact]
    public void Constructor_RefusesMissingDelegates()
    {
        Assert.Throws<ArgumentNullException>(() => new SearchViewModel(null!, () => false));
        Assert.Throws<ArgumentNullException>(() => new SearchViewModel(() => [], null!));
    }

    private sealed class GroupEditor(IReadOnlyList<SchemaNode> nodes) : ISchemaGroupEditor
    {
        public string GroupName => "Widgets";

        public IReadOnlyList<SchemaNode> SchemaNodes { get; } = nodes;
    }
}
