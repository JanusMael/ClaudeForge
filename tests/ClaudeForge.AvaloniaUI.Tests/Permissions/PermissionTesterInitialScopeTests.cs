using System.Globalization;
using Avalonia.Media;
using Bennewitz.Ninja.ClaudeForge.AvaloniaUI.Converters;
using Bennewitz.Ninja.ClaudeForge.AvaloniaUI.Permissions;

namespace Bennewitz.Ninja.ClaudeForge.AvaloniaUI.Tests.Permissions;

/// <summary>
/// The permission tester's initial state, and its scope converters, survive the end of the
/// <c>default(ConfigScope) == Managed</c> encoding (plans/00008 step 13b).
/// </summary>
/// <remarks>
/// The tester's chiclet is hidden until a rule matches, but its converters still run on the
/// initial <see cref="PermissionTesterViewModel.MatchedScope"/>. That field relied on the old
/// default until it was initialised; a default scope now throws from everything but
/// <c>ToString</c>, so this builds the initial view model and runs both converters.
/// </remarks>
public sealed class PermissionTesterInitialScopeTests
{
    [Fact]
    public void InitialViewModel_AndItsScopeConverters_DoNotThrow()
    {
        PermissionTesterViewModel vm = new(new FakeSource());

        object brush = ConfigScopeToBrushConverter.Instance.Convert(
            vm.MatchedScope, typeof(IBrush), null, CultureInfo.InvariantCulture);
        object? tooltip = ConfigScopeToTooltipConverter.Instance.Convert(
            vm.MatchedScope, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.IsAssignableFrom<IBrush>(brush);
        Assert.NotNull(tooltip);
    }

    [Fact]
    public void ScopeConverters_GivenADefaultScope_DoNotThrow()
    {
        // A default can still reach a converter through a binding no source guard sees; the
        // converters compare by equality and ToString, which a default answers.
        ConfigScope none = default;

        object brush = ConfigScopeToBrushConverter.Instance.Convert(
            none, typeof(IBrush), null, CultureInfo.InvariantCulture);
        Exception? thrown = Record.Exception(() => ConfigScopeToTooltipConverter.Instance.Convert(
            none, typeof(string), null, CultureInfo.InvariantCulture));

        Assert.IsAssignableFrom<IBrush>(brush);
        Assert.Null(thrown);
    }
}
