using Darkspyre.Common.Markdown;
using Darkspyre.Common.Markdown.Mermaid;
using Markdig;
using Markdig.Syntax;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Darkspyre.Mobile.Components;

/// <summary>
/// Renders Markdown as HTML under the shared Markdown safety policy, colours code blocks in a language highlight.js knows, and
/// draws each closed <c>mermaid</c> fence as a diagram image.
/// </summary>
/// <remarks>
/// Only http, https and mailto targets stay links; every other link or autolink target, relative ones included, shows as
/// its own text. When a <see cref="FileLinkTapped"/> callback is set, Markdown links whose targets
/// <see cref="MarkdownFileTargets"/> accepts, relative and absolute, stay links, code spans and plain text stay text,
/// and a tap calls the callback instead of navigating. Every image shows as its alt text, so no remote image loads. Raw HTML shows as text, and no attribute,
/// style or embed reaches the page. After each render the page's <c>highlightNew</c> function from <c>markdown.js</c>
/// colours the code blocks not yet coloured; a block in an unknown language stays plain text. The host page loads
/// <c>_content/Darkspyre.Mobile.Components/highlight/highlight.min.js</c> and
/// <c>_content/Darkspyre.Mobile.Components/markdown.js</c>.
/// A closed <c>mermaid</c> fence shows as code until it is drawn, and stays code when it cannot be. After a render, the page's
/// <c>readMermaidTheme</c> function reads the <c>--panel</c>, <c>--text</c>, <c>--line</c>, <c>--accent</c> and <c>--font-body</c>
/// values of <c>mobile.css</c> as the diagram theme, each closed fence is drawn on the thread pool, and the view renders again with
/// an <c>img</c> element whose <c>src</c> is the SVG as a base64 data address. The SVG never enters the page as markup. Drawn
/// diagrams are kept by fence source and theme for the life of the app, so a streamed reply draws only its new fences.
/// </remarks>
/// <gotcha>A tapped link navigates the web view unless the host keeps it on the app's own pages; a MAUI host calls
/// <c>UseDarkspyreLinkPolicy</c> from Darkspyre.Mobile.Maui.</gotcha>
public sealed partial class MarkdownView : IAsyncDisposable
{
    private static readonly MarkdownPipeline Pipeline = CreatePipeline(NoLinkSource.Instance);
    private static readonly MarkdownPipeline FilePipeline = CreatePipeline(MarkdownFileTargets.Instance);
    private static readonly MermaidImages Diagrams = new(new MermaiderRenderer());

    private ElementReference element;
    private DotNetObjectReference<MarkdownView>? fileLinks;
    private DotNetObjectReference<MarkdownView>? copyReceiver;
    private string? copyError;
    private long copyAttempt;
    private bool disposed;
    private string html = string.Empty;
    private string? parsed;
    private IReadOnlyList<string> fences = [];
    private MermaidTheme? theme;

    /// <summary>The Markdown shown, or null for none.</summary>
    [Parameter]
    public string? Text { get; set; }

    /// <summary>Called with a tapped Markdown file link's target. When set, file-path targets render as links and a tap
    /// calls this instead of navigating.</summary>
    [Parameter]
    public EventCallback<string> FileLinkTapped { get; set; }

    [Inject]
    private IJSRuntime Script { get; set; } = null!;

    [Inject]
    private ITextClipboard Clipboard { get; set; } = null!;

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        string text = this.Text ?? string.Empty;
        if (text == this.parsed) return;
        this.parsed = text;
        this.Build();
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            await this.Script.InvokeVoidAsync("highlightNew", this.element);
        }
        catch (JSException)
        {
            // The page has no highlightNew, or it failed: the code blocks stay plain text.
        }
        catch (JSDisconnectedException)
        {
            // The page is gone, so nothing is left to colour.
        }
        if (!this.disposed)
        {
            this.copyReceiver ??= DotNetObjectReference.Create(this);
            try { await this.Script.InvokeVoidAsync("attachCodeCopy", this.element, this.copyReceiver); }
            catch (JSException) { }
            catch (JSDisconnectedException) { }
        }
        if (FileLinkTapped.HasDelegate && this.fileLinks is null)
        {
            this.fileLinks = DotNetObjectReference.Create(this);
            try
            {
                await this.Script.InvokeVoidAsync("interceptFileLinks", this.element, this.fileLinks);
            }
            catch (JSException)
            {
                // The page has no interceptFileLinks, so a tapped file link navigates as before.
            }
            catch (JSDisconnectedException)
            {
            }
        }
        if (this.fences.Count == 0) return;
        MermaidTheme? current = await this.ReadThemeAsync();
        if (current is null || (current == this.theme && Diagrams.IsSettled(this.fences, current))) return;
        this.theme = current;
        await Diagrams.DrawAsync(this.fences, current);
        this.Build();
        this.StateHasChanged();
    }

    private void Build()
    {
        MarkdownPipeline pipeline = FileLinkTapped.HasDelegate ? FilePipeline : Pipeline;
        MarkdownDocument document = Markdig.Markdown.Parse(this.parsed ?? string.Empty, pipeline);
        this.fences = MermaidImages.FencesIn(document);
        if (this.theme is { } known) Diagrams.Apply(document, known);
        this.html = document.ToHtml(pipeline);
    }

    /// <summary>Called by markdown.js for a tapped file link; not for app code.</summary>
    [JSInvokable]
    public Task FileLinkActivated(string target) => FileLinkTapped.InvokeAsync(target);

    /// <summary>Copies the selected displayed code on the device. Called only by the code-copy button.</summary>
    [JSInvokable]
    public async Task<bool> CopyCode(string text)
    {
        if (this.disposed) return false;
        long attempt = ++this.copyAttempt;
        this.copyError = null;
        await this.InvokeAsync(this.StateHasChanged);
        try
        {
            await this.Clipboard.WriteAsync(text);
            return !this.disposed;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!this.disposed && attempt == this.copyAttempt)
            {
                this.copyError = "Could not copy code.";
                await this.InvokeAsync(this.StateHasChanged);
            }
            return false;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        this.disposed = true;
        try { await this.Script.InvokeVoidAsync("detachCodeCopy", this.element); }
        catch (JSException) { }
        catch (JSDisconnectedException) { }
        this.copyReceiver?.Dispose();
        this.fileLinks?.Dispose();
    }

    // The theme is whatever the page's stylesheet gives now, so a change of the system appearance redraws the diagrams on the next
    // render. A page without readMermaidTheme, or a value that is not a colour, leaves every fence as code.
    private async Task<MermaidTheme?> ReadThemeAsync()
    {
        try
        {
            MermaidTheme? read = await this.Script.InvokeAsync<MermaidTheme?>("readMermaidTheme", this.element);
            if (read is null || !IsColour(read.Background) || !IsColour(read.Foreground) || !IsColour(read.Line) || !IsColour(read.Accent)) return null;
            string font = new([.. (read.FontFamily ?? string.Empty).Where(character => char.IsLetterOrDigit(character) || character is ' ' or ',' or '-' or '_')]);
            return read with { FontFamily = font.Trim().Length == 0 ? "sans-serif" : font };
        }
        catch (JSException)
        {
            return null;
        }
        catch (JSDisconnectedException)
        {
            return null;
        }
    }

    private static bool IsColour(string? value) => value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);

    private static MarkdownPipeline CreatePipeline(IMarkdownLinkSource source)
    {
        MarkdownPipelineBuilder builder = MarkdownSafety.CreateBuilder(source);
        builder.Extensions.Add(new ImagesAsAltText());
        builder.Extensions.Add(new MermaidImageExtension());
        return MarkdownSafety.Build(builder);
    }
}
