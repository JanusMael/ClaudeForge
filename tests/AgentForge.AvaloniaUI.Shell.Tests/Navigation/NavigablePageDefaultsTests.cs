namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.Navigation;

/// <summary>
/// <see cref="INavigablePage"/>'s default bodies (plans/00008 step 15): a page implements only the
/// half it cares about, and the host's call through the interface reaches the other half's no-op
/// rather than failing.
/// </summary>
public sealed class NavigablePageDefaultsTests
{
    /// <summary>Implements arrival only; departure falls to the default.</summary>
    private sealed class ArrivalOnlyPage : INavigablePage
    {
        public int Arrivals { get; private set; }

        public void OnNavigatedTo() => Arrivals++;
    }

    /// <summary>Implements departure only; arrival falls to the default.</summary>
    private sealed class DepartureOnlyPage : INavigablePage
    {
        public List<bool> Departures { get; } = [];

        public void OnNavigatedFrom(bool replaced) => Departures.Add(replaced);
    }

    [Fact]
    public void AnArrivalOnlyPage_IsUnaffectedByTheDefaultDeparture()
    {
        ArrivalOnlyPage page = new();
        INavigablePage host = page;

        host.OnNavigatedTo();
        host.OnNavigatedFrom(replaced: true);
        host.OnNavigatedFrom(replaced: false);

        MessageAssert.Equal(1, page.Arrivals,
            "Only the implemented half runs; the default departure does not re-enter arrival.");
    }

    [Fact]
    public void ADepartureOnlyPage_IsUnaffectedByTheDefaultArrival()
    {
        DepartureOnlyPage page = new();
        INavigablePage host = page;

        host.OnNavigatedTo();
        host.OnNavigatedFrom(replaced: false);

        MessageAssert.SequenceEqual(new[] { false }, page.Departures,
            "The default arrival records nothing; the departure sees the flag it was given.");
    }
}
