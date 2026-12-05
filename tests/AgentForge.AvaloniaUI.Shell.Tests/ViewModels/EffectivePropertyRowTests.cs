using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Adapters;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Danger;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Settings;
using Bennewitz.Ninja.AgentForge.Testing;
using Bennewitz.Ninja.ScopedEditors.Abstractions;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels;

/// <summary>
/// The effective-view row's presentation members (plans/00008 step 15): its tooltip and the
/// severity it renders, against a purpose-built table rather than a product's.
/// </summary>
public sealed class EffectivePropertyRowTests
{
    [Fact]
    public void Tooltip_IsTheDescription_OrThePathWhenThereIsNone()
    {
        Assert.Equal("Widget size.", new EffectivePropertyRow("widget.size", "3", null, false, "Widget size.").PropertyTooltip);
        MessageAssert.Equal("widget.size", new EffectivePropertyRow("widget.size", "3", null, false, "  ").PropertyTooltip,
            "A blank description falls back to the path, so the cell always has a hover.");
    }

    [Fact]
    public void WithoutAnAssessment_TheRowHasNoDotAndNoAccessibleText()
    {
        EffectivePropertyRow row = new("widget.size", "3", NeutralTestProduct.Personal, IsOverridden: false);

        Assert.Same(DangerAssessment.Unremarkable, row.Danger);
        Assert.False(row.HasDangerSeverity);
        Assert.Equal(string.Empty, row.DangerAccessibleText);
    }

    [Fact]
    public void WithAnAssessment_TheRowNamesTheTierAndTheConsequence()
    {
        TableDangerClassifier table = new(new Dictionary<string, DangerRule>(StringComparer.Ordinal)
        {
            ["guard"] = new() { Tier = AppSeverity.Critical, Why = "Turns the guard off.", Unsafe = v => v is false },
        });
        DangerAssessment assessment = table.Classify("guard", ConfigScopeAdapter.For(NeutralTestProduct.Personal), false);

        EffectivePropertyRow row = new("guard", "false", NeutralTestProduct.Personal, IsOverridden: true)
        {
            Danger = assessment,
        };

        Assert.True(row.HasDangerSeverity);
        Assert.Equal("Critical: Turns the guard off.", row.DangerAccessibleText);
    }
}
