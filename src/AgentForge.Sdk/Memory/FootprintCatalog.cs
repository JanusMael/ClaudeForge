namespace Bennewitz.Ninja.AgentForge.Sdk.Memory;

/// <summary>
/// A product's ordered set of footprint categories. The table
/// <see cref="FootprintCategory"/> reads its identity from, and the direct analogue of
/// <c>ScopeLadder</c> for <c>ConfigScope</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>This replaces <c>Enum.GetValues&lt;FootprintCategory&gt;()</c>.</b> That call returned
/// Claude's seven categories to every caller, including a product whose categories share none of
/// those names — a closed enum in a product-neutral assembly. The shape of the work (walk
/// categories, compute size and count, delete per category) transfers; the members do not.
/// </para>
/// <para>
/// <b>The SDK holds no catalog of its own.</b> Claude's lived here as
/// <c>FootprintCatalog.Default</c> until plans/00008 step 13c moved it to
/// <c>ClaudeFootprint.Catalog</c> in the product's SDK; a product supplies its catalog through its
/// artifact layout.
/// </para>
/// <para>
/// <b>Every category carries its catalog instance.</b> Until plans/00008 step 13b, a category on
/// the default catalog stored <see langword="null"/>, which made <c>default(FootprintCategory)</c>
/// equal Claude's <c>SessionTranscripts</c>.
/// A default category now names no catalog and throws, as a default <c>ConfigScope</c> does.
/// </para>
/// </remarks>
public sealed class FootprintCatalog
{
    private readonly IReadOnlyList<FootprintCategoryDefinition> _definitions;

    /// <param name="definitions">
    /// The categories, in the order the UI renders them. Declaration order was load-bearing for
    /// the former enum — the footprint table renders in it — so it stays load-bearing here.
    /// </param>
    public FootprintCatalog(IReadOnlyList<FootprintCategoryDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        if (definitions.Count == 0)
        {
            throw new ArgumentException("A footprint catalog needs at least one category.", nameof(definitions));
        }

        _definitions = definitions;
    }

    /// <summary>How many categories this catalog holds.</summary>
    public int Count => _definitions.Count;

    /// <summary>Every category in this catalog, in render order.</summary>
    /// <remarks>
    /// ⚠ <b>This is one catalog's set, not "every category in the process".</b> Code belonging to
    /// a product must enumerate that product's catalog, or it silently renders Claude's seven rows
    /// for a product whose footprint looks nothing like them.
    /// </remarks>
    public IReadOnlyList<FootprintCategory> All =>
        [.. Enumerable.Range(0, _definitions.Count).Select(CategoryAt)];

    /// <summary>The category at <paramref name="ordinal"/>.</summary>
    public FootprintCategory CategoryAt(int ordinal)
    {
        if ((uint)ordinal >= (uint)_definitions.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ordinal),
                ordinal,
                $"This catalog has {_definitions.Count} categories.");
        }

        return new FootprintCategory(ordinal, this);
    }

    /// <summary>The definition at <paramref name="ordinal"/>.</summary>
    public FootprintCategoryDefinition DefinitionAt(int ordinal)
    {
        if ((uint)ordinal >= (uint)_definitions.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ordinal),
                ordinal,
                $"This catalog has {_definitions.Count} categories.");
        }

        return _definitions[ordinal];
    }

    /// <summary>
    /// The category whose <see cref="FootprintCategoryDefinition.Id"/> matches, or
    /// <see langword="null"/>. Ids are compared ordinally — they are machine keys.
    /// </summary>
    public FootprintCategory? TryGetById(string id)
    {
        for (int i = 0; i < _definitions.Count; i++)
        {
            if (string.Equals(_definitions[i].Id, id, StringComparison.Ordinal))
            {
                return CategoryAt(i);
            }
        }

        return null;
    }
}
