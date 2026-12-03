using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Permissions;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Permissions.Matching;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Permissions;

/// <summary>
/// End-to-end resolution: deny&gt;ask&gt;allow precedence, defaultMode
/// fallthrough, compound-command protection, wrapper stripping, and merged
/// cross-scope attribution.
/// </summary>
public sealed class PermissionResolverTests
{
    private static readonly PermissionMatchContext Ctx =
        new(CurrentDirectory: "/proj", ProjectRoot: "/proj", HomeDirectory: "/home/alice");

    private static IReadOnlyList<PermissionRule> Rules(params string[] rules) =>
        rules.Select(PermissionRule.Parse).ToList();

    private static PermissionDecision Resolve(
        PermissionCandidate candidate,
        string[]? allow = null,
        string[]? deny = null,
        string[]? ask = null,
        PermissionDefaultMode? defaultMode = PermissionDefaultMode.Default) =>
        PermissionResolver.Resolve(
            candidate,
            Rules(allow ?? []),
            Rules(deny ?? []),
            Rules(ask ?? []),
            defaultMode,
            Ctx);

    [Fact]
    public void Allow_WhenOnlyAllowMatches()
    {
        PermissionDecision d = Resolve(PermissionCandidate.Bash("npm test"), allow: ["Bash(npm *)"]);
        Assert.Equal(PermissionOutcome.Allow, d.Outcome);
        Assert.Equal(PermissionBucket.Allow, d.MatchedBucket);
        Assert.Equal("Bash(npm *)", d.MatchedRule!.Value);
    }

    [Fact]
    public void Deny_BeatsAllow_EvenWhenBothMatch()
    {
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("git push origin main"),
            allow: ["Bash(git *)"],
            deny: ["Bash(git push *)"]);
        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
        Assert.Equal("Bash(git push *)", d.MatchedRule!.Value);
    }

    [Fact]
    public void Read_DenySubHierarchyUnderAllowRoot_DenyWins()
    {
        // Reported scenario: allow Read recursively under a Windows root, deny a
        // private sub-hierarchy. Deny must take precedence for files under private;
        // files elsewhere under the root stay allowed.
        PermissionDecision underRoot = Resolve(
            PermissionCandidate.Read(@"C:\c\cl\notes.txt"),
            allow: ["Read(//C:/c/cl/**)"],
            deny: ["Read(//C:/c/cl/private/**)"]);
        Assert.Equal(PermissionOutcome.Allow, underRoot.Outcome);

        PermissionDecision underPrivate = Resolve(
            PermissionCandidate.Read(@"C:\c\cl\private\secret.txt"),
            allow: ["Read(//C:/c/cl/**)"],
            deny: ["Read(//C:/c/cl/private/**)"]);
        Assert.Equal(PermissionOutcome.Deny, underPrivate.Outcome);
        Assert.Equal("Read(//C:/c/cl/private/**)", underPrivate.MatchedRule!.Value);
    }

    [Fact]
    public void Ask_WhenOnlyAskMatches()
    {
        PermissionDecision d = Resolve(PermissionCandidate.Bash("rm file"), ask: ["Bash(rm *)"]);
        Assert.Equal(PermissionOutcome.Ask, d.Outcome);
    }

    [Fact]
    public void Default_WhenNoRuleMatches()
    {
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("obscure-cmd"),
            allow: ["Bash(npm *)"],
            defaultMode: PermissionDefaultMode.AcceptEdits);
        Assert.Equal(PermissionOutcome.Default, d.Outcome);
        Assert.Null(d.MatchedRule);
        Assert.Equal(PermissionDefaultMode.AcceptEdits, d.DefaultMode);
    }

    [Fact]
    public void Compound_NotAllowed_WhenOneSubcommandUnmatched()
    {
        // The "chaining guard": an allow for npm test does NOT permit the whole
        // compound because the rm subcommand matches nothing.
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("npm test && rm -rf /"),
            allow: ["Bash(npm *)"]);
        Assert.NotEqual(PermissionOutcome.Allow, d.Outcome);
        Assert.Equal(PermissionOutcome.Default, d.Outcome);
        OrdinalAssert.Contains("rm", d.DecidingSubcommand!);
    }

    [Fact]
    public void Compound_Denied_WhenOneSubcommandDenied()
    {
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("npm test && git push origin main"),
            allow: ["Bash(npm test *)", "Bash(git *)"],
            deny: ["Bash(git push *)"]);
        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
    }

    [Fact]
    public void Compound_Allowed_WhenEverySubcommandAllowed()
    {
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("git status && npm test"),
            allow: ["Bash(git status)", "Bash(npm test)"]);
        Assert.Equal(PermissionOutcome.Allow, d.Outcome);
    }

    [Fact]
    public void Wrapper_Stripped_BeforeMatching()
    {
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("timeout 30 npm test foo"),
            allow: ["Bash(npm test *)"]);
        Assert.Equal(PermissionOutcome.Allow, d.Outcome);
    }

    [Fact]
    public void Merged_DenyInHigherScope_BeatsAllowInLowerScope()
    {
        var scopes = new List<ScopedPermissionRules>
        {
            new(ClaudeConfigScopes.Managed, Rules(), Rules("Bash(git push *)"), Rules()),
            new(ClaudeConfigScopes.User, Rules("Bash(git push *)"), Rules(), Rules()),
        };

        PermissionDecision d = PermissionResolver.ResolveMerged(
            PermissionCandidate.Bash("git push origin main"),
            scopes,
            PermissionDefaultMode.Default,
            Ctx);

        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
        Assert.Equal(ClaudeConfigScopes.Managed, d.MatchedScope);
    }

    [Fact]
    public void Merged_AllowAttributedToHighestPrecedenceScope()
    {
        // Same allow rule in Project (2) and User (3); Project wins attribution.
        var scopes = new List<ScopedPermissionRules>
        {
            new(ClaudeConfigScopes.User, Rules("Bash(npm *)"), Rules(), Rules()),
            new(ClaudeConfigScopes.Project, Rules("Bash(npm *)"), Rules(), Rules()),
        };

        PermissionDecision d = PermissionResolver.ResolveMerged(
            PermissionCandidate.Bash("npm test"),
            scopes,
            PermissionDefaultMode.Default,
            Ctx);

        Assert.Equal(PermissionOutcome.Allow, d.Outcome);
        Assert.Equal(ClaudeConfigScopes.Project, d.MatchedScope);
    }

    [Fact]
    public void Merged_DenyCheckedAcrossAllScopes_BeforeAnyAllow()
    {
        // Deny lives in the LOWEST-precedence scope (User); allow in the highest
        // (Managed). Deny must still win — bucket order dominates scope order.
        var scopes = new List<ScopedPermissionRules>
        {
            new(ClaudeConfigScopes.Managed, Rules("Bash(git *)"), Rules(), Rules()),
            new(ClaudeConfigScopes.User, Rules(), Rules("Bash(git push *)"), Rules()),
        };

        PermissionDecision d = PermissionResolver.ResolveMerged(
            PermissionCandidate.Bash("git push origin main"),
            scopes,
            PermissionDefaultMode.Default,
            Ctx);

        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
        Assert.Equal(ClaudeConfigScopes.User, d.MatchedScope);
    }

    [Fact]
    public void PathCandidate_EditRuleAppliesToWrite()
    {
        // Spec: Edit rules apply to all file-editing tools, including Write.
        PermissionDecision d = Resolve(
            PermissionCandidate.Write("/proj/src/a.ts"),
            deny: ["Edit(/src/**)"]);
        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
    }

    // ── B3: PowerShell compound resolution (case-insensitive subcommands) ────

    [Fact]
    public void Compound_PowerShell_AllSubsAllowed_CaseInsensitive()
    {
        // Each subcommand is rebuilt as a PowerShell candidate (WithCommand), so
        // matching is case-insensitive — 'Remove-Item' matches a lowercase rule.
        PermissionDecision d = Resolve(
            PermissionCandidate.PowerShell("Get-ChildItem; Remove-Item x"),
            allow: ["PowerShell(get-childitem*)", "PowerShell(remove-item*)"]);
        Assert.Equal(PermissionOutcome.Allow, d.Outcome);
    }

    [Fact]
    public void Compound_PowerShell_OneSubDenied_Denies()
    {
        PermissionDecision d = Resolve(
            PermissionCandidate.PowerShell("Get-ChildItem; Remove-Item x"),
            allow: ["PowerShell(get-childitem*)", "PowerShell(remove-item*)"],
            deny: ["PowerShell(remove-item*)"]);
        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
        OrdinalAssert.Contains("Remove-Item", d.DecidingSubcommand!);
    }

    [Fact]
    public void Compound_BashCandidate_DoesNotMatch_PowerShellCasedRules()
    {
        // A Bash candidate must NOT match PowerShell rules: wrong tool, and Bash
        // matching is case-sensitive ('Remove-Item' ≠ 'remove-item').
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("Remove-Item x"),
            allow: ["PowerShell(remove-item*)"]);
        Assert.Equal(PermissionOutcome.Default, d.Outcome);
    }

    // ── B7: duplicate deny across scopes → highest-precedence attribution ────

    [Fact]
    public void Merged_DuplicateDenyInMultipleScopes_AttributedToHighestPrecedence()
    {
        // Identical deny in BOTH Managed and User. The resolver orders scopes by
        // precedence, so the Managed group is checked first and wins attribution —
        // even though User is listed first in the input.
        var scopes = new List<ScopedPermissionRules>
        {
            new(ClaudeConfigScopes.User, Rules(), Rules("Bash(git push *)"), Rules()),
            new(ClaudeConfigScopes.Managed, Rules(), Rules("Bash(git push *)"), Rules()),
        };

        PermissionDecision d = PermissionResolver.ResolveMerged(
            PermissionCandidate.Bash("git push origin main"),
            scopes,
            PermissionDefaultMode.Default,
            Ctx);

        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
        Assert.Equal(ClaudeConfigScopes.Managed, d.MatchedScope);
    }

    // ── B8: compound restrictiveness ranking (Ask > Default > Allow) ─────────

    [Fact]
    public void Compound_Ask_WhenOneSubAskedAndAnotherAllowed()
    {
        // Ask(2) outranks Allow(0): a compound with one ask'd sub and one allowed
        // sub resolves to Ask.
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("npm test && rm file"),
            allow: ["Bash(npm test)"],
            ask: ["Bash(rm *)"]);
        Assert.Equal(PermissionOutcome.Ask, d.Outcome);
        OrdinalAssert.Contains("rm", d.DecidingSubcommand!);
    }

    [Fact]
    public void Compound_Ask_BeatsDefault_WhenOtherSubUnmatched()
    {
        // Ask(2) outranks Default(1): one ask'd sub + one unmatched (Default) sub
        // resolves to Ask, attributed to the ask'd subcommand.
        PermissionDecision d = Resolve(
            PermissionCandidate.Bash("rm file && obscure-cmd"),
            ask: ["Bash(rm *)"]);
        Assert.Equal(PermissionOutcome.Ask, d.Outcome);
        OrdinalAssert.Contains("rm", d.DecidingSubcommand!);
    }

    [Fact(Timeout = 30000)]
    // ⓘ The 30 s budget only separates "finished" from "hung". The assertion is the OUTCOME.
    public async Task Deny_PathologicalGlob_LongCommand_IsStillDenied()
    {
        // The fail-open this guards: BashRuleMatcher had a 100 ms regex timeout and read a
        // timeout as "no match". This deny rule takes far longer than that to backtrack on
        // this command, so it was skipped and the allow rule decided. That happened on an
        // idle machine; load only made a smaller input enough.
        string command = "aaaaaZ" + new string('a', 2000) + "Q";

        PermissionDecision d = await Task.Run(
            () => Resolve(PermissionCandidate.Bash(command), allow: ["Bash"], deny: ["Bash(*a*a*a*a*a*Z*Q)"]),
            TestContext.Current.CancellationToken);

        Assert.Equal(PermissionOutcome.Deny, d.Outcome);
        Assert.Equal("Bash(*a*a*a*a*a*Z*Q)", d.MatchedRule!.Value);
    }
}
