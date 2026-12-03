using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.AgentForge.Testing;

// ⓘ xUnit1031 ("do not block on a task") is the POINT of this file: each test blocks the calling
// thread on purpose, with a bounded Wait, to prove the reentrant lock does not deadlock a
// synchronous caller. Awaiting instead would delete what is tested. Suppressed here only
// (plans/00006, converted from MSTest, which has no such analyzer).
#pragma warning disable xUnit1031

namespace Bennewitz.Ninja.AgentForge.Sdk.Tests;

/// <summary>
/// architectural-hardening regression tests for the SDK's
/// thread-reentrant <c>_stateLock</c> pattern in
/// <see cref="AgentConfigClientCore"/>.
/// </summary>
/// <remarks>
/// <para>
/// The original deadlock: SDK.SetValue acquires <c>_stateLock</c>, calls
/// <c>_workspace.SetValue</c> which fires <c>workspace.Changed</c>
/// synchronously while the lock is still held, and any Changed handler
/// that calls back into SDK accessors (e.g. <c>GetEffective&lt;T&gt;</c>)
/// hangs because the SemaphoreSlim is non-reentrant.
/// </para>
/// <para>
/// Fix: <c>EnterStateLock</c> / <c>ExitStateLock</c> helpers track the
/// holder thread + a re-entry depth counter, letting the same thread
/// skip re-acquisition. These tests lock the contract:
/// </para>
/// <list type="number">
///   <item>Same-thread re-entry from a Changed handler does NOT deadlock.</item>
///   <item>Re-entry depth is correctly unwound — the lock is fully
///         released once all matched Exit calls run, allowing a different
///         thread to acquire.</item>
///   <item>Different threads still serialise (no shared-state corruption).</item>
/// </list>
/// </remarks>
public sealed class AgentConfigClientCoreReentrancyTests : IDisposable
{
    private string _tempDir = null!;
    private string? _previousOverride;

    public AgentConfigClientCoreReentrancyTests() => Setup();

    private void Setup()
    {
        // Isolate each test's filesystem so OpenAsync doesn't read the
        // real user's ~/.claude/ tree and so parallel tests don't trip
        // over each other's temp dirs.
        _tempDir = Path.Combine(Path.GetTempPath(), "sdk-reentrancy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _previousOverride = PlatformPaths.TestUserProfileOverride;
        PlatformPaths.TestUserProfileOverride = _tempDir;
    }

    private void Cleanup()
    {
        PlatformPaths.TestUserProfileOverride = _previousOverride;
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch (IOException)
        {
            /* best effort */
        }
    }

    public void Dispose()
    {
        Cleanup();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Reentrancy_SetValueFromInsideChangedHandler_DoesNotDeadlock()
    {
        // Repro the user-hit pattern: a Changed handler that calls back
        // into the SDK on the same thread that just called SetValue.
        using TestConfigClient client = new();
        Task openTask = client.OpenAsync(projectRoot: null, ct: CancellationToken.None);
        openTask.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        bool handlerRan = false;
        client.Changed += (_, _) =>
        {
            // This call is synchronous from inside SetValue's lock — it
            // would have hung on the original SemaphoreSlim. With the
            // reentrant helpers it succeeds.
            _ = client.GetEffective<string>("model");
            handlerRan = true;
        };

        // Bound by a generous timeout — a regression would manifest as
        // the test hanging.
        bool done = Task.Run(() => { client.SetValue("model", "opus", NeutralTestProduct.Personal); }, TestContext.Current.CancellationToken)
                        .Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(done, "SetValue must complete; reentrant lock is broken if this hangs.");
        Assert.True(handlerRan, "Changed handler must have fired.");
    }

    [Fact]
    public void Reentrancy_NestedReadInsideRead_DoesNotDeadlock()
    {
        // GetEffective from inside a Changed-fire-context that triggers
        // another GetEffective. This is the read-then-read variant.
        using TestConfigClient client = new();
        Task openTask = client.OpenAsync(projectRoot: null, ct: CancellationToken.None);
        openTask.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        client.SetValue("model", "sonnet", NeutralTestProduct.Personal);

        bool nestedRead = false;
        client.Changed += (_, _) =>
        {
            // First read on the handler-fire path
            string? first = client.GetEffective<string>("model");
            // Second read — verifies depth counter unwinds correctly so
            // we don't release the lock between reads.
            string? second = client.GetEffective<string>("model");
            Assert.Equal(first, second);
            nestedRead = true;
        };

        bool done = Task.Run(() => { client.SetValue("model", "opus", NeutralTestProduct.Personal); }, TestContext.Current.CancellationToken)
                        .Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(done);
        Assert.True(nestedRead);
    }

    [Fact]
    public async Task Reentrancy_DifferentThreads_StillSerialiseProperly()
    {
        // Thread isolation contract: even with re-entrancy on the same
        // thread, two DIFFERENT threads must still serialise. This guards
        // against an over-eager "skip the wait" that would let two
        // threads mutate concurrently.
        using TestConfigClient client = new();
        await client.OpenAsync(projectRoot: null, ct: CancellationToken.None);

        int iterations = 50;
        Task t1 = Task.Run(() =>
        {
            for (int i = 0; i < iterations; i++)
            {
                client.SetValue("a", $"t1-{i}", NeutralTestProduct.Personal);
            }
        }, TestContext.Current.CancellationToken);
        Task t2 = Task.Run(() =>
        {
            for (int i = 0; i < iterations; i++)
            {
                client.SetValue("b", $"t2-{i}", NeutralTestProduct.Personal);
            }
        }, TestContext.Current.CancellationToken);

        await Task.WhenAll(t1, t2).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

        // Final values reflect last iteration on each thread.
        Assert.Equal($"t1-{iterations - 1}", client.GetEffective<string>("a"));
        Assert.Equal($"t2-{iterations - 1}", client.GetEffective<string>("b"));
    }

    [Fact]
    public void Reentrancy_DepthThreeNesting_UnwindsCorrectly()
    {
        // Trigger a 3-deep nesting: SetValue -> Changed -> GetEffective
        //   -> (in our handler) SetValue -> Changed -> GetEffective.
        // This exercises the +1 / +1 / +1 / -1 / -1 / -1 unwinding of the
        // depth counter. A bug in the depth math would either deadlock
        // or release the lock prematurely.
        using TestConfigClient client = new();
        client.OpenAsync(projectRoot: null, ct: CancellationToken.None).Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        int handlerInvocations = 0;
        client.Changed += (_, e) =>
        {
            // First-level: just read.
            client.GetEffective<string>("model");
            handlerInvocations++;

            // On the FIRST Changed only, recurse: another SetValue from
            // inside the handler. This re-enters the lock 2 more times
            // (the inner SetValue + its own Changed handler invocation).
            if (handlerInvocations == 1)
            {
                client.SetValue("nested", "value", NeutralTestProduct.Personal);
            }
        };

        bool done = Task.Run(() => { client.SetValue("model", "outer", NeutralTestProduct.Personal); }, TestContext.Current.CancellationToken)
                        .Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(done, "Nested re-entry must not deadlock.");
        Assert.True(handlerInvocations >= 2, "Outer + nested SetValue both fire Changed.");

        // After full unwinding the lock must be free — verified by a
        // fresh write succeeding without hanging.
        Task.Run(() => client.SetValue("post", "x", NeutralTestProduct.Personal), TestContext.Current.CancellationToken).Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal("x", client.GetEffective<string>("post"));
    }
}