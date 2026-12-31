using AklatKamay.Shared.Images;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AklatKamay.Client.Services;

/// <summary>Images holds thumbnails for the first pages only.</summary>
public sealed record PdfPreview(int PageCount, string[] Images);

/// <summary>Size after camera rotation is applied, plus a small preview.</summary>
public sealed record ImageInfo(int Width, int Height, string Preview);

public sealed record ImageOutput(byte[] Content, string Type);

/// <summary>A PDF page drawn as a picture. Width and height are in pixels.</summary>
public sealed record RenderedPage(byte[] Content, int Width, int Height);

public interface IBrowser
{
    /// <summary>Null when the file is not a picture this browser can open.</summary>
    Task<ImageInfo?> ReadImageAsync(byte[] content, string type);
    Task<ImageOutput?> EditImageAsync(byte[] content, string type, ImageEdit edit);
    Task<double> WidthOfAsync(ElementReference element);

    Task DownloadAsync(string url, string fileName);

    /// <summary>Saves bytes made in the browser. Nothing is uploaded.</summary>
    Task SaveFileAsync(string fileName, string contentType, byte[] content);
    Task<PdfPreview?> PreviewPdfAsync(byte[] pdf);
    Task<bool> CopyAsync(string text);

    /// <summary>Null when the PDF cannot be drawn or has more than maxPages pages.</summary>
    Task<RenderedPage[]?> RenderPdfAsync(byte[] pdf, string type, int maxPages);
    /// <summary>Opens the print window, where the visitor can choose "Save as PDF".</summary>
    Task PrintAsync();
    Task SaveDraftAsync(string key, string value);
    Task<string?> LoadDraftAsync(string key);
}

public sealed class Browser(IJSRuntime js) : IBrowser, IAsyncDisposable
{
    private IJSObjectReference? _module;

    public async Task DownloadAsync(string url, string fileName) =>
        await (await ModuleAsync()).InvokeVoidAsync("download", url, fileName);

    public async Task SaveFileAsync(string fileName, string contentType, byte[] content) =>
        await (await ModuleAsync()).InvokeVoidAsync("saveFile", content, fileName, contentType);

    public async Task<PdfPreview?> PreviewPdfAsync(byte[] pdf)
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<PdfPreview>("previewPdf", pdf, 60);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<ImageInfo?> ReadImageAsync(byte[] content, string type)
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<ImageInfo>("readImage", content, type);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<ImageOutput?> EditImageAsync(byte[] content, string type, ImageEdit edit)
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<ImageOutput>("editImage", content, type, edit);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task<double> WidthOfAsync(ElementReference element) =>
        await (await ModuleAsync()).InvokeAsync<double>("widthOf", element);

    public async Task<bool> CopyAsync(string text)
    {
        try
        {
            await js.InvokeVoidAsync("navigator.clipboard.writeText", text);
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task<RenderedPage[]?> RenderPdfAsync(byte[] pdf, string type, int maxPages)
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<RenderedPage[]?>("renderPdf", pdf, type, maxPages);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task PrintAsync() => await js.InvokeVoidAsync("print");

    // Storage can be full or switched off. The draft is a convenience, so that is not an error.
    public async Task SaveDraftAsync(string key, string value)
    {
        try { await js.InvokeVoidAsync("localStorage.setItem", key, value); }
        catch (JSException) { }
    }

    public async Task<string?> LoadDraftAsync(string key)
    {
        try { return await js.InvokeAsync<string?>("localStorage.getItem", key); }
        catch (JSException) { return null; }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null) await _module.DisposeAsync();
    }

    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/aklat.js");
}
