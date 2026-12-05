namespace Bennewitz.Ninja.ClaudeForge.Converters;

/// <summary>
/// Every brush key this app's code looks up by name, as constants.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A key is named here or it is not looked up from code.</b> CodeQuality's <c>BNCQ3003</c>
/// sends every Avalonia resource lookup through a helper whose key parameter carries
/// <see cref="ResourceKeyAttribute"/> naming this class, and <c>BNCQ1011</c> holds each argument
/// to one of these constants, so a misspelt or renamed key fails the build where it used to fall
/// back to a hard-coded colour without a word.
/// </para>
/// <para>
/// ⚠ <b>No table of keys, and no key built from a value.</b> The rules follow a key through a
/// switch expression but not out of an array or an interpolated string, so each converter maps
/// its value to one of these in a switch. That is also what lets <c>NoDeadBrushTokensTests</c>
/// find these keys by their text: they were a computed family it had to exempt.
/// </para>
/// <para>
/// Keys used only from AXAML (<c>{DynamicResource}</c>) are not here: nothing in code asks for them.
/// </para>
/// </remarks>
internal static class AppBrushKeys
{
    // ChangeKindToBrushConverter: the save dialog's change pill (themed, App.axaml).
    internal const string ChangeKindAdded = "AppChangeKindAddedBrush";
    internal const string ChangeKindRemoved = "AppChangeKindRemovedBrush";
    internal const string ChangeKindModified = "AppChangeKindModifiedBrush";

    // CommonActionKindToBrushConverter: the Common Actions chiclet (CommonActionKindTheme.axaml).
    internal const string CommonActionRead = "common-action-brush-read";
    internal const string CommonActionWrite = "common-action-brush-write";
    internal const string CommonActionNetwork = "common-action-brush-network";
    internal const string CommonActionDestructive = "common-action-brush-destructive";

    // ScopeToBrushConverter: the scope badge, by Claude's scope ids (ScopeTheme.axaml).
    internal const string ScopeManaged = "scope-brush-managed";
    internal const string ScopeUser = "scope-brush-user";
    internal const string ScopeProject = "scope-brush-project";
    internal const string ScopeLocal = "scope-brush-local";

    // MarkdownBodyView: the rendered markdown's text and code blocks (themed, App.axaml).
    internal const string PrimaryText = "AppPrimaryTextBrush";
    internal const string CodeBlockBackground = "AppCodeBlockBackgroundBrush";
    internal const string CodeBlockBorder = "AppCodeBlockBorderBrush";
}
