namespace ExtraDry.Blazor.Components.Standard;

public partial class Markdown(
    IMarkdownImageService ImageService,
    MarkdownEditorInterop EditorInterop)
    : ComponentBase
{
    [Parameter]
    public string Value { get; set; } = "";

    [Parameter]
    public EventCallback<string> ValueChanged { get; set; }

    [Parameter]
    public MarkdownSupportType MarkdownSupport { get; set; } = MarkdownSupportType.Block;

    [Parameter]
    public bool ReadOnly { get; set; }

    [Parameter]
    public string CssClass { get; set; } = "";

    [Parameter]
    public string Placeholder { get; set; } = "";

    /// <summary>
    /// A dictionary of bookmark entries shown in the link dialog. Keys are display names and
    /// values are URLs/paths. When provided, these appear as suggestions in the link URL field.
    /// </summary>
    [Parameter]
    public Dictionary<string, string>? LinkBookmarks { get; set; }

    /// <summary>
    /// The nearest enclosing images scope, which is used to determine where images are uploaded and how they are displayed.
    /// </summary>
    [CascadingParameter]
    public MarkdownImageScope? ImageScope { get; set; }

    private bool CanUploadImages => ImageScope != null && ImageService != null;

    /// <summary>
    /// Called from the editor when an image is pasted or chosen, uploads it as an attachment.
    /// </summary>
    [JSInvokable]
    public async Task<MarkdownImageFile?> UploadImage(string filename, string contentType, byte[] content)
    {
        if(!CanUploadImages) {
            return null;
        }
        return await ImageService!.UploadAsync(ImageScope!.Scope, filename, contentType, content);
    }

    private async Task<List<MarkdownImageFile>?> LoadImagesAsync()
    {
        if(!CanUploadImages) {
            return null;
        }
        return await ImageService!.ListAsync(ImageScope!.Chain);
    }

    private string renderedHtml = "";
    private string editorId = "";
    private DotNetObjectReference<Markdown>? dotNetRef;
    private bool initialized;
    private string? lastPushedMarkdown;

    protected override void OnInitialized()
    {
        editorId = $"markdown-editor-{++instanceCount}";
    }

    protected override void OnParametersSet()
    {
        if(ReadOnly) {
            renderedHtml = MarkdownConverter.ToHtml(Value);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if(firstRender && !ReadOnly) {
            dotNetRef = DotNetObjectReference.Create(this);
            var options = new MarkdownEditorOptions {
                Mode = MarkdownSupport,
                Placeholder = Placeholder,
                LinkBookmarks = LinkBookmarks,
                ImageFiles = await LoadImagesAsync(),
                EnableImage = CanUploadImages,
                EnableImageUpload = CanUploadImages,
            };
            await EditorInterop.InitializeAsync(editorId, dotNetRef, options);
            initialized = true;
            await SetContent();
        }
        else if(initialized && !ReadOnly && Value != lastPushedMarkdown) {
            await SetContent();
        }

        async Task SetContent()
        {
            var html = MarkdownConverter.ToHtml(Value, responsiveImages: false);
            if(ImageScope is not null) {
                html = ImageScope.CacheBustImages(html);
            }
            await EditorInterop.SetContentAsync(editorId, html);
            lastPushedMarkdown = Value;
        }
    }

    [JSInvokable]
    public async Task OnContentChanged(string html)
    {
        var markdown = MarkdownConverter.ToMarkdown(html);
        if(markdown != Value) {
            Value = markdown;
            lastPushedMarkdown = markdown;
            await ValueChanged.InvokeAsync(Value);
        }
    }

    private string ReadOnlyCss => ReadOnly ? "readonly" : string.Empty;

    private string ModeCss => MarkdownSupport == MarkdownSupportType.Character ? "character" : "block";

    private string CssClasses => DataConverter.JoinNonEmpty(" ", ReadOnlyCss, ModeCss, CssClass);

    /// <summary>
    /// Toggles the inline toolbar visibility. When shown, the toolbar
    /// automatically hides when the editor loses focus.
    /// </summary>
    public async Task ToggleToolbar()
    {
        Console.WriteLine("ToggleToolbar called");
        if(initialized && !ReadOnly) {
            await EditorInterop.ToggleToolbarAsync(editorId);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if(initialized) {
            try {
                await EditorInterop.DestroyAsync(editorId);
            }
            catch(JSDisconnectedException) {
                // Circuit already disconnected, no cleanup needed
            }
        }
        dotNetRef?.Dispose();
        GC.SuppressFinalize(this);
    }

    private static int instanceCount;
}
