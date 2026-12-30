using Bennewitz.Ninja.ScopedEditors.ViewModels.Localization;

namespace Bennewitz.Ninja.ClaudeForge.Localization;

/// <summary>
/// Every word the ScopedEditors package shows in this app, in the app's language: what
/// <see cref="WrapperStrings.Resolver"/> is set to at start-up.
/// </summary>
/// <remarks>
/// <para>
/// ⚠ <b>Much of this renders here although the package's own row does not.</b> This app draws its
/// settings rows with its own <c>Controls/PropertyEditorWrapper.axaml</c>, but the danger banner, the
/// Enabled / Disabled / Unset word, the links in a description, the JSON views, the grids' "Copy value"
/// and the parts a theme writes inside a row's controls all take their words from the package.
/// </para>
/// <para>
/// A key handed back unchanged shows the package's English, in every language and without a word in the
/// log. <c>EditorWordsTests</c> therefore fails on a package key that is neither mapped here nor listed
/// there with the reason it cannot show.
/// </para>
/// <para>
/// Each arm reads a resx string, which answers at once on any thread, as the package requires.
/// </para>
/// </remarks>
internal static class EditorWords
{
    /// <summary>This app's text for <paramref name="key"/>, or the key itself for one it does not translate.</summary>
    /// <param name="key">The name of one of <see cref="WrapperStrings"/>' properties.</param>
    internal static string Resolve(string key)
    {
        return key switch
        {
            // The row's chrome. This app's own row draws these from the same resx strings.
            nameof(WrapperStrings.TipResetToInherited) => Strings.TipResetToInherited,
            nameof(WrapperStrings.TipReadOnly) => Strings.TipManagedLocked,
            nameof(WrapperStrings.TipUndocumented) => Strings.TipUndocumented,
            nameof(WrapperStrings.TipShowSuggestions) => Strings.TipShowSuggestions,
            nameof(WrapperStrings.TipNewSetting) => Strings.TipNewSetting,
            nameof(WrapperStrings.LabelOverridden) => Strings.TextOverridden,
            nameof(WrapperStrings.LabelReset) => Strings.ButtonReset,
            nameof(WrapperStrings.LabelBrowse) => Strings.ButtonBrowse,
            nameof(WrapperStrings.LabelAdd) => Strings.ButtonAdd,
            nameof(WrapperStrings.LabelRemove) => Strings.AutoNameRemoveEntry,

            // A severity, a danger's banner and a check box's word: the package's data templates.
            nameof(WrapperStrings.NameSeverityCritical) => Strings.EditorNameSeverityCritical,
            nameof(WrapperStrings.NameSeverityCaution) => Strings.EditorNameSeverityCaution,
            nameof(WrapperStrings.NameSeverityInfo) => Strings.EditorNameSeverityInfo,
            nameof(WrapperStrings.NameSeverityNeutral) => Strings.EditorNameSeverityNeutral,
            nameof(WrapperStrings.NameDanger) => Strings.EditorNameDanger,
            nameof(WrapperStrings.LabelStatusEnabled) => Strings.EditorLabelStatusEnabled,
            nameof(WrapperStrings.LabelStatusDisabled) => Strings.EditorLabelStatusDisabled,
            nameof(WrapperStrings.LabelStatusUnset) => Strings.EditorLabelStatusUnset,

            // The placeholders the package's view models compute.
            nameof(WrapperStrings.LabelNotSet) => Strings.WatermarkValueNotSet,
            nameof(WrapperStrings.LabelInherits) => Strings.EditorLabelInherits,
            nameof(WrapperStrings.LabelItemCount) => Strings.EditorLabelItemCount,
            nameof(WrapperStrings.LabelAddItemPrompt) => Strings.EditorLabelAddItemPrompt,
            nameof(WrapperStrings.LabelExample) => Strings.EditorLabelExample,

            // LinkifiedTextBlock, JsonHighlightBlock and CopyValue.
            nameof(WrapperStrings.TipOpenLink) => Strings.AppDialogTipOpenLink,
            nameof(WrapperStrings.NameGoToEnvVar) => Strings.EditorNameGoToEnvVar,
            nameof(WrapperStrings.TipEnvVar) => Strings.EditorTipEnvVar,
            nameof(WrapperStrings.TipEnvVarDescribed) => Strings.EditorTipEnvVarDescribed,
            nameof(WrapperStrings.NameJson) => Strings.TabJson,
            nameof(WrapperStrings.TipJson) => Strings.EditorTipJson,
            nameof(WrapperStrings.LabelCopyValue) => Strings.EditorLabelCopyValue,
            nameof(WrapperStrings.TipCopyValue) => Strings.EditorTipCopyValue,

            // The parts a theme's template writes, inside a row's controls and those three.
            nameof(WrapperStrings.LabelSpinnerIncrease) => Strings.AutoNameSpinnerIncrease,
            nameof(WrapperStrings.LabelSpinnerDecrease) => Strings.AutoNameSpinnerDecrease,
            nameof(WrapperStrings.TipIncrease) => Strings.EditorTipIncrease,
            nameof(WrapperStrings.TipDecrease) => Strings.EditorTipDecrease,
            nameof(WrapperStrings.TipClearText) => Strings.EditorTipClearText,
            nameof(WrapperStrings.TipRevealText) => Strings.EditorTipRevealText,
            nameof(WrapperStrings.TipClearSelection) => Strings.EditorTipClearSelection,
            nameof(WrapperStrings.TipSuggestionList) => Strings.EditorTipSuggestionList,
            nameof(WrapperStrings.LabelExpandCollapse) => Strings.AutoNameExpandCollapse,
            nameof(WrapperStrings.TipExpandCollapse) => Strings.AutoNameExpandCollapse,
            nameof(WrapperStrings.NameScrollHorizontal) => Strings.EditorNameScrollHorizontal,
            nameof(WrapperStrings.NameScrollVertical) => Strings.EditorNameScrollVertical,
            nameof(WrapperStrings.NameScrollLineUp) => Strings.EditorNameScrollLineUp,
            nameof(WrapperStrings.NameScrollLineDown) => Strings.EditorNameScrollLineDown,
            nameof(WrapperStrings.NameScrollPageUp) => Strings.EditorNameScrollPageUp,
            nameof(WrapperStrings.NameScrollPageDown) => Strings.EditorNameScrollPageDown,
            nameof(WrapperStrings.NameScrollColumnLeft) => Strings.EditorNameScrollColumnLeft,
            nameof(WrapperStrings.NameScrollColumnRight) => Strings.EditorNameScrollColumnRight,
            nameof(WrapperStrings.NameScrollPageLeft) => Strings.EditorNameScrollPageLeft,
            nameof(WrapperStrings.NameScrollPageRight) => Strings.EditorNameScrollPageRight,
            nameof(WrapperStrings.NameScrollPosition) => Strings.EditorNameScrollPosition,
            nameof(WrapperStrings.TipScrollMenuUp) => Strings.EditorTipScrollMenuUp,
            nameof(WrapperStrings.TipScrollMenuDown) => Strings.EditorTipScrollMenuDown,

            var _ => key,
        };
    }
}
