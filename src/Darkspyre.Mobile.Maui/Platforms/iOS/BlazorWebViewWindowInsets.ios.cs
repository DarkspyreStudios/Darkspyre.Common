using System.Diagnostics;
using System.Globalization;
using Foundation;
using Microsoft.AspNetCore.Components.WebView.Maui;
using UIKit;
using WebKit;

namespace Darkspyre.Mobile.Maui;

public static partial class BlazorWebViewWindowInsets
{
    private static partial void AttachPlatformWindowInsets(BlazorWebView view) => _ = new WindowInsetsBinding(view);

    private sealed class WindowInsetsBinding
    {
        private readonly BlazorWebView view;
        private WKWebView? webView;
        private IDisposable? loadingObserver;
        private int? lastValue;
        private long document;
        private long request;

        internal WindowInsetsBinding(BlazorWebView view)
        {
            this.view = view;
            view.HandlerChanged += this.HandlerChanged;
            view.SizeChanged += this.SizeChanged;
            this.HandlerChanged(view, EventArgs.Empty);
        }

        private void HandlerChanged(object? sender, EventArgs args)
        {
            this.loadingObserver?.Dispose();
            this.loadingObserver = null;
            this.webView = this.view.Handler?.PlatformView as WKWebView;
            this.lastValue = null;
            this.document++;
            if (this.webView is not { } current) return;
            this.loadingObserver = current.AddObserver("loading", NSKeyValueObservingOptions.New, _ => this.LoadingChanged(current));
            if (!current.IsLoading) this.Measure(force: true);
        }

        private void LoadingChanged(WKWebView current)
        {
            if (current.IsLoading)
            {
                this.lastValue = null;
                this.document++;
            }
            else
            {
                this.Measure(force: true);
            }
        }

        private void SizeChanged(object? sender, EventArgs args) => this.view.Dispatcher.Dispatch(() => this.Measure(force: false));

        private void Measure(bool force)
        {
            if (this.webView is not { Window: not null, IsLoading: false } current) return;
            int value = 0;
            if (OperatingSystem.IsIOSVersionAtLeast(26))
            {
                using UIViewLayoutRegion region = UIViewLayoutRegion.CreateSafeAreaLayoutRegion(UIViewLayoutRegionAdaptivityAxis.Horizontal);
                double controls = current.GetEdgeInsets(region).Left;
                double safe = current.SafeAreaInsets.Left;
                Debug.WriteLine($"Window controls inset: C={controls}, L={safe}");
                if (controls > safe) value = (int)Math.Ceiling(controls);
            }
            if (!force && this.lastValue == value) return;
            if (this.lastValue != value) this.lastValue = null;
            long document = this.document;
            long request = ++this.request;
            string number = value.ToString(CultureInfo.InvariantCulture);
            current.EvaluateJavaScript($"document.documentElement.style.setProperty('--window-controls-left', '{number}px')", (_, error) =>
            {
                if (error is null && ReferenceEquals(current, this.webView) && document == this.document && request == this.request)
                    this.lastValue = value;
            });
        }
    }
}
