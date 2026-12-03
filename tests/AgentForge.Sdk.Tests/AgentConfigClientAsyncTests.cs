using System.Text.Json.Nodes;
using Bennewitz.Ninja.AgentForge.Core.Schema;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AgentForge.Testing;

// ⓘ xUnit1031 ("do not block on a task") is suppressed for the one test that blocks on
// purpose: it Wait()s under a NON-PUMPING SynchronizationContext to prove every await carries
// ConfigureAwait(false) — awaiting instead would delete what is tested. Suppressed in this file
// only (plans/00006, converted from MSTest, which has no such analyzer).
#pragma warning disable xUnit1031

namespace Bennewitz.Ninja.AgentForge.Sdk.Tests;

/// <summary>
/// The async read/write variants (<c>GetEffectiveAsync</c> / <c>SetValueAsync</c> /
/// <c>RemoveValueAsync</c> + the atomic <c>SetValueIfChangedAsync</c>): functional
/// parity with their sync twins, PLUS the async-pitfall contract every future async
/// SDK method must honor —
/// <list type="bullet">
///   <item>cancellation is honored and leaves no partial mutation;</item>
///   <item>the state lock is released when the in-lock body throws (no leak/deadlock);</item>
///   <item>no deadlock when a SynchronizationContext is captured (ConfigureAwait(false));</item>
///   <item>the conditional write is an atomic compare-and-set under contention (no TOCTOU);</item>
///   <item>Changed fires once on a real write and never on a no-op.</item>
/// </list>
/// </summary>
public sealed class AgentConfigClientAsyncTests
{
    private static AgentConfigClientCore MakeClient(string userJson = "{}")
    {
        JsonObject root = (JsonObject)JsonNode.Parse(userJson)!;
        SettingsDocument doc = new(NeutralTestProduct.Personal, "user.json", root, isReadOnly: false);
        SettingsWorkspace ws = new([doc], TestMergePolicy.Instance);
        return TestConfigClient.FromExistingWorkspace(ws, NeutralTestProduct.Personal, schemaRegistry: new SchemaRegistry());
    }

    /// <summary>
    /// A client with a read-only Managed scope shadowing a writable User scope — the
    /// minimum needed to exercise cross-scope shadowing (Managed &gt; User for
    /// non-array paths). Writes target User; Managed wins the effective merge.
    /// </summary>
    private static AgentConfigClientCore MakeClientWithManaged(string managedJson, string userJson = "{}")
    {
        JsonObject managedRoot = (JsonObject)JsonNode.Parse(managedJson)!;
        JsonObject userRoot = (JsonObject)JsonNode.Parse(userJson)!;
        SettingsDocument managed = new(NeutralTestProduct.Policy, "managed.json", managedRoot, isReadOnly: true);
        SettingsDocument user = new(NeutralTestProduct.Personal, "user.json", userRoot, isReadOnly: false);
        SettingsWorkspace ws = new([managed, user], TestMergePolicy.Instance);
        return TestConfigClient.FromExistingWorkspace(ws, NeutralTestProduct.Personal, schemaRegistry: new SchemaRegistry());
    }

    // ── Functional parity ────────────────────────────────────────────────────

    [Fact]
    public async Task SetGetRemoveAsync_RoundTrips_AndIsVisibleToSync()
    {
        using AgentConfigClientCore c = MakeClient();
        await c.SetValueAsync("model", "claude-opus-4-8", CancellationToken.None);
        Assert.Equal("claude-opus-4-8", await c.GetEffectiveAsync<string>("model", CancellationToken.None));
        MessageAssert.Equal("claude-opus-4-8", c.GetEffective<string>("model"), "Async write is visible to a sync read.");

        await c.RemoveValueAsync("model", c.DefaultScope, CancellationToken.None);
        Assert.True(string.IsNullOrEmpty(await c.GetEffectiveAsync<string>("model", CancellationToken.None)));
    }

    [Fact]
    public async Task SetValueIfChangedAsync_WritesOnlyWhenScopeValueChanges()
    {
        // Single-scope client, so the target-scope value and the effective value
        // coincide here; the multi-scope distinction is pinned by the _ShadowedScope_
        // tests below.
        using AgentConfigClientCore c = MakeClient("""{"model":"a"}""");

        Assert.False(await c.SetValueIfChangedAsync("model", "a", c.DefaultScope, CancellationToken.None),
            "Equal to the value already at this scope → no write.");
        Assert.False(c.HasUnsavedChanges, "A no-op conditional write must not dirty the document.");

        Assert.True(await c.SetValueIfChangedAsync("model", "b", c.DefaultScope, CancellationToken.None),
            "Different from the value at this scope → writes.");
        Assert.Equal("b", c.GetEffective<string>("model"));
    }

    [Fact]
    public async Task SetValueIfChangedAsync_SkipsValueAlreadyAtScope_NoGhost()
    {
        // effortLevel is already 'high' at the User (default) scope; re-writing 'high'
        // changes nothing at that scope → must skip (the ghost-change class the atomic
        // conditional write exists to prevent). Single-scope here, so scope == effective.
        using AgentConfigClientCore c = MakeClient("""{"effortLevel":"high"}""");
        Assert.False(await c.SetValueIfChangedAsync("effortLevel", "high", c.DefaultScope, CancellationToken.None));
        Assert.False(c.HasUnsavedChanges);
    }

    // ── Scope-specific (not cross-scope effective) compare basis ───────────────
    // A higher-priority Managed scope shadows the written User scope. The compare
    // basis MUST be the target scope, not the merged effective value.

    [Fact]
    public async Task SetValueIfChangedAsync_ShadowedScope_ReassertingSameScopeValue_IsNoOp()
    {
        // User explicitly has model="b"; Managed shadows it with "a" (effective="a").
        // Re-writing "b" at User is a true no-op AT THE USER SCOPE — must skip, even
        // though it differs from the effective value. (The pre-fix effective compare
        // saw "a" != "b" and wrongly wrote + raised Changed with no scope change.)
        using AgentConfigClientCore c = MakeClientWithManaged("""{"model":"a"}""", """{"model":"b"}""");
        int changed = 0;
        c.Changed += (_, _) => Interlocked.Increment(ref changed);

        Assert.False(await c.SetValueIfChangedAsync("model", "b", NeutralTestProduct.Personal, CancellationToken.None),
            "Value already present at the target scope → no write.");
        MessageAssert.Equal(0, Volatile.Read(ref changed), "A scope no-op must not raise Changed.");
        Assert.False(c.HasUnsavedChanges, "A scope no-op must not dirty the document.");
        MessageAssert.Equal("a", c.GetEffective<string>("model"), "Managed still shadows User.");
    }

    [Fact]
    public async Task SetValueIfChangedAsync_ShadowedScope_WritesGenuineExplicitPin()
    {
        // User has no model; Managed shadows with "a". Pinning "b" at User genuinely
        // changes the User scope, so it MUST write (not be dropped as "no effective
        // change") — the symmetric guarantee that mirrors the editor's shadowed-scope
        // pin fix (A3). Effective stays "a" because Managed wins the merge.
        using AgentConfigClientCore c = MakeClientWithManaged("""{"model":"a"}""");
        int changed = 0;
        c.Changed += (_, _) => Interlocked.Increment(ref changed);

        Assert.True(await c.SetValueIfChangedAsync("model", "b", NeutralTestProduct.Personal, CancellationToken.None),
            "A new explicit value at the target scope → writes.");
        MessageAssert.Equal(1, Volatile.Read(ref changed), "The genuine scope change raises Changed once.");
        MessageAssert.Equal("b", c.GetScopeValue("model", NeutralTestProduct.Personal)?.GetValue<string>(), "The pin landed at User.");
        MessageAssert.Equal("a", c.GetEffective<string>("model"), "Managed still shadows the User pin in the effective view.");
    }

    // ── RemoveValueAsync: nested-absent is a clean no-op; emptying a parent drops it ──

    [Fact]
    public async Task RemoveValueAsync_NestedAbsentKey_RaisesNoChanged_AndStaysClean()
    {
        using AgentConfigClientCore c = MakeClient();
        int changed = 0;
        c.Changed += (_, _) => Interlocked.Increment(ref changed);

        await c.RemoveValueAsync("sandbox.network.allowedDomains", NeutralTestProduct.Personal, CancellationToken.None);

        MessageAssert.Equal(0, Volatile.Read(ref changed), "Removing an absent nested key raises no Changed.");
        Assert.False(c.HasUnsavedChanges, "Removing an absent nested key does not dirty the document.");
    }

    [Fact]
    public async Task RemoveValueAsync_NestedRemoveEmptyingParent_RemovesTopKey()
    {
        using AgentConfigClientCore c = MakeClient();
        await c.SetValueAsync("sandbox.allowUnix", true, NeutralTestProduct.Personal, CancellationToken.None);
        MessageAssert.NotNull(c.GetScopeValue("sandbox", NeutralTestProduct.Personal), "Precondition: the sandbox object exists at User.");

        await c.RemoveValueAsync("sandbox.allowUnix", NeutralTestProduct.Personal, CancellationToken.None);

        MessageAssert.Null(c.GetScopeValue("sandbox", NeutralTestProduct.Personal),
            "Removing the only nested key drops the now-empty top-level object.");
    }

    // ── Cancellation ───────────────────────────────────────────────────────────

    [Fact]
    public async Task SetValueAsync_PreCancelledToken_Throws_AndDoesNotMutate()
    {
        using AgentConfigClientCore c = MakeClient("""{"model":"a"}""");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // SemaphoreSlim.WaitAsync surfaces TaskCanceledException (a subclass of
        // OperationCanceledException); assert by assignability, not exact type.
        Exception ex = await CaptureAsync(() => c.SetValueAsync("model", "b", cts.Token));
        MessageAssert.IsAssignableFrom<OperationCanceledException>(ex, "Cancellation should surface an OperationCanceledException.");

        MessageAssert.Equal("a", c.GetEffective<string>("model"), "A cancelled write must commit no mutation.");
        Assert.False(c.HasUnsavedChanges);
    }

    [Fact]
    public async Task GetEffectiveAsync_PreCancelledToken_Throws()
    {
        using AgentConfigClientCore c = MakeClient("""{"model":"a"}""");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Exception ex = await CaptureAsync(() => c.GetEffectiveAsync<string>("model", cts.Token));
        MessageAssert.IsAssignableFrom<OperationCanceledException>(ex, "Cancellation should surface an OperationCanceledException.");
    }

    // ── Lock is released when the in-lock body throws (no leak → no deadlock) ──

    [Fact]
    public async Task AsyncWrite_ReleasesLock_WhenInLockBodyThrows()
    {
        // A not-opened client throws EnsureOpen INSIDE the lock (after acquiring it).
        // If the finally didn't release, the next acquisition would hang forever.
        using var notOpen = new TestConfigClient();

        await AssertThrowsAsync(() => notOpen.SetValueAsync("model", "x", CancellationToken.None));

        Task second = notOpen.SetValueAsync("model", "y", CancellationToken.None);
        Task finished = await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken));
        MessageAssert.Same(second, finished, "Second async write hung → the state lock was leaked on the first exception.");
        await AssertThrowsAsync(() => second);
    }

    // ── No deadlock when a SynchronizationContext is captured ──────────────────

    [Fact]
    public void ConcurrentAsyncWrites_NoDeadlock_UnderCapturedContext()
    {
        using AgentConfigClientCore c = MakeClient("""{"model":"a"}""");
        SynchronizationContext? prev = SynchronizationContext.Current;
        var ctx = new CountingSyncContext();
        SynchronizationContext.SetSynchronizationContext(ctx);
        try
        {
            // 50 concurrent writes genuinely contend the state lock, so WaitAsync
            // truly suspends and resumes via a continuation. ConfigureAwait(false)
            // means those continuations run OFF this (non-pumping) context; without
            // it they'd queue here and, since the thread is blocked in Wait(),
            // deadlock.
            Task[] tasks = Enumerable.Range(0, 50)
                .Select(i => c.SetValueAsync("model", "v" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), CancellationToken.None))
                .ToArray();

            bool all = Task.WhenAll(tasks).Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.True(all, "Concurrent async writes deadlocked under a non-pumping SynchronizationContext.");
            MessageAssert.Equal(0, ctx.Posts, "A continuation marshaled back to the captured context — an await is missing ConfigureAwait(false).");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prev);
        }
    }

    // ── Atomic compare-and-set under contention (the TOCTOU killer) ────────────

    [Fact]
    public async Task SetValueIfChangedAsync_IsAtomic_UnderConcurrency()
    {
        using AgentConfigClientCore c = MakeClient("""{"model":"old"}""");

        // N tasks race to set the SAME new value. Because the compare AND the write
        // happen under one lock acquisition, exactly ONE task observes effective !=
        // "new" and writes; every other task then sees "new" and skips. A non-atomic
        // get-then-set would let several write (all read "old" before any commits).
        Task<bool>[] tasks = Enumerable.Range(0, 64)
            .Select(_ => c.SetValueIfChangedAsync("model", "new", c.DefaultScope, CancellationToken.None))
            .ToArray();
        bool[] results = await Task.WhenAll(tasks);

        MessageAssert.Equal(1, results.Count(wrote => wrote), "Exactly one concurrent conditional write must have committed.");
        Assert.Equal("new", c.GetEffective<string>("model"));
    }

    // ── Changed: once per real write, never on a no-op ─────────────────────────

    [Fact]
    public async Task SetValueIfChangedAsync_RaisesChangedOnce_NotOnNoOp()
    {
        using AgentConfigClientCore c = MakeClient("""{"model":"a"}""");
        int changed = 0;
        c.Changed += (_, _) => Interlocked.Increment(ref changed);

        await c.SetValueIfChangedAsync("model", "b", c.DefaultScope, CancellationToken.None); // real write
        await c.SetValueIfChangedAsync("model", "b", c.DefaultScope, CancellationToken.None); // no-op

        MessageAssert.Equal(1, Volatile.Read(ref changed), "Changed fires once for the write, never for the no-op skip.");
    }

    // ── helpers ────────────────────────────────────────────────────────────────

    private static async Task AssertThrowsAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch
        {
            return;
        }

        Assert.Fail("Expected an exception but none was thrown.");
    }

    private static async Task<Exception> CaptureAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            return ex;
        }

        Assert.Fail("Expected an exception but none was thrown.");
        return null!; // unreachable
    }

    private sealed class CountingSyncContext : SynchronizationContext
    {
        private int _posts;
        public int Posts => Volatile.Read(ref _posts);
        public override void Post(SendOrPostCallback d, object? state) => Interlocked.Increment(ref _posts);
        public override void Send(SendOrPostCallback d, object? state) => Interlocked.Increment(ref _posts);
    }
}
