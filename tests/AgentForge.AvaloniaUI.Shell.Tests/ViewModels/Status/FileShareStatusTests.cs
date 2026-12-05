using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Status;
using Bennewitz.Ninja.AppServices.Abstractions;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels.Status;

/// <summary>
/// <see cref="FileShareStatus.Describe"/> over every <see cref="ShareOutcome"/>, with sentences that
/// name their own slot (plans/00008 step 15). Ported from the mapper half of ClaudeForge.Tests'
/// <c>FileShareStatusTests</c>; its About-page half is the app's and stays there.
/// </summary>
public sealed class FileShareStatusTests
{
    private static (string? Text, bool IsFailure) Describe(ShareOutcome outcome) =>
        FileShareStatus.Describe(outcome, "revealed", "unavailable", "failed");

    [Fact]
    public void Revealed_SaysSo_AndIsNotAFailure()
    {
        Assert.Equal(("revealed", false), Describe(ShareOutcome.RevealedInFileManager));
    }

    [Fact]
    public void Unavailable_SaysSo_AndIsNotAFailure()
    {
        MessageAssert.Equal(("unavailable", false), Describe(ShareOutcome.Unavailable),
            "Nothing went wrong when nothing could be attempted, so the pill clears itself.");
    }

    [Fact]
    public void Cancelled_SaysNothing()
    {
        MessageAssert.Equal((null, false), Describe(ShareOutcome.Cancelled),
            "The user cancelled and knows it; a sticky failure would be a false report.");
    }

    [Theory]
    [InlineData(ShareOutcome.Failed)]
    [InlineData(ShareOutcome.CopiedToClipboard)]
    [InlineData(ShareOutcome.OpenedInBrowser)]
    [InlineData(ShareOutcome.OpenedMailClient)]
    public void EverythingElse_IsReportedAsAFailure(ShareOutcome outcome)
    {
        MessageAssert.Equal(("failed", true), Describe(outcome),
            "A file share cannot copy, browse or mail; reporting success for one would be a lie.");
    }
}
