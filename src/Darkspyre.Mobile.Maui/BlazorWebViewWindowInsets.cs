using Microsoft.AspNetCore.Components.WebView.Maui;

namespace Darkspyre.Mobile.Maui;

/// <summary>Tells the page how far the system's window controls reach into the window's left edge.</summary>
public static partial class BlazorWebViewWindowInsets
{
    /// <summary>
    /// Keeps the CSS custom property <c>--window-controls-left</c> on the page's root element equal to the distance, in
    /// CSS pixels from the web view's left edge, that the system's window controls cover; 0 when there are none.
    /// </summary>
    /// <gotcha>The web view must fill the window from its left edge, as a page with <c>SafeAreaEdges.None</c> does:
    /// the value is measured from the web view's left edge.</gotcha>
    public static BlazorWebView UseDarkspyreWindowInsets(this BlazorWebView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        AttachPlatformWindowInsets(view);
        return view;
    }

    /// <summary>Attaches this platform's measurement. Each platform folder implements it.</summary>
    private static partial void AttachPlatformWindowInsets(BlazorWebView view);
}
