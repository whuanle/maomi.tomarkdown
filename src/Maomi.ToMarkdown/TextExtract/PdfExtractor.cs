using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// PDF 抽取器：使用 <see cref="PdfToMarkdownConverter"/> 把 PDF 还原为 Markdown。
/// </summary>
public sealed class PdfExtractor : ITextExtractor
{
    private readonly ILogger<PdfExtractor> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfExtractor"/> class.
    /// </summary>
    /// <param name="loggerFactory">日志工厂。</param>
    public PdfExtractor(ILoggerFactory? loggerFactory = null)
    {
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<PdfExtractor>();
    }

    /// <inheritdoc />
    public bool SupportsMimeType(string mimeType)
    {
        return mimeType != null && mimeType.StartsWith(MimeTypes.Pdf, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Converting PDF to Markdown");

        return Task.FromResult(PdfToMarkdownConverter.ConvertToMarkdown(stream));
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, string imagePath, IList<string> images, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Converting PDF to Markdown with images");

        return Task.FromResult(PdfToMarkdownConverter.ConvertToMarkdown(stream, imagePath, images));
    }
}
