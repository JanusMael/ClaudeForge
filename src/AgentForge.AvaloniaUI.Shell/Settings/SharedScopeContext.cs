using Bennewitz.Ninja.AgentForge.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Settings;

/// <summary>
/// Shared observable scope state that keeps the active editing scope in sync
/// across all group editors within the
/// same product section.
///
/// One instance is owned by the host view-model per product
/// section and injected into every group editor as the section's pages are built.
/// When the user
/// changes the scope dropdown on any page the change propagates to all other
/// pages in the same section automatically.
///
/// <see cref="AvailableScopes"/> is set by the host view-model
/// after each workspace reload and reflects only the scopes that have loaded
/// documents.  This prevents the scope selector from offering "Local" or
/// "Project" when no project folder is open.
/// </summary>
public sealed partial class SharedScopeContext : ObservableObject
{
    /// <summary>Start editing at <paramref name="initialScope"/>, offering only it until the host widens the set.</summary>
    /// <remarks>
    /// ⛔ <b>No parameterless constructor.</b> It started at <c>ConfigScope.User</c>, which is Claude's
    /// lowest rung named from product-neutral code; plans/00008 step 13a deleted it. A host takes
    /// the scope from its client's ladder (<c>ScopeLadder.DefaultEditableScope</c>), or names its
    /// own product's scope.
    /// </remarks>
    public SharedScopeContext(ConfigScope initialScope)
    {
        _editingScope = initialScope;
        _availableScopes = [initialScope]; // safe minimum; updated by the host
    }

    [ObservableProperty] private ConfigScope _editingScope;

    /// <summary>
    /// The set of scopes that the user may choose from in the editing-scope dropdown.
    /// Starts as the initial scope alone and is widened by the host as documents load
    /// (for Claude, <c>Project</c> and <c>Local</c> when a project folder is open).
    /// </summary>
    [ObservableProperty] private IReadOnlyList<ConfigScope> _availableScopes;
}
