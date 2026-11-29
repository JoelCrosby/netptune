using AngleSharp.Dom;

namespace Netptune.Services.Integration;

public interface IHtmlDocumentService
{
    Task<IDocument> OpenAsync(string url);
}
