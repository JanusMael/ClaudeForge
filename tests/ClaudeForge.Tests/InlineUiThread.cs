using System.Runtime.CompilerServices;
using Bennewitz.Ninja.ClaudeForge.ViewModels;

namespace Bennewitz.Ninja.ClaudeForge.Tests;

/// <summary>
/// Runs the window's UI-thread hops inline in this assembly.
/// </summary>
/// <remarks>
/// This assembly starts no Avalonia application, so nothing pumps the dispatcher: work posted to it
/// never runs, and which thread counts as the UI thread depends on which test touched the
/// dispatcher first. The headless tests, which have a pumped dispatcher, live in
/// <c>ClaudeForge.Headless.Tests</c> and keep the real hop.
/// </remarks>
internal static class InlineUiThread
{
    [ModuleInitializer]
    internal static void Install() => MainWindowViewModel.RunOnUiThread = static work => work();
}
