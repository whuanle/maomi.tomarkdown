using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// Microsoft Word (.docx) 抽取器。
/// </summary>
public sealed class MsWordExtractor : ITextExtractor
{
    private readonly ILogger<MsWordExtractor> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="MsWordExtractor"/> class.
    /// </summary>
    /// <param name="loggerFactory">日志工厂。</param>
    public MsWordExtractor(ILoggerFactory? loggerFactory = null)
    {
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MsWordExtractor>();
    }

    /// <inheritdoc />
    public bool SupportsMimeType(string mimeType)
    {
        return mimeType != null && mimeType.StartsWith(MimeTypes.MsWordX, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Converting MS Word file to Markdown");

        return Task.FromResult(DocxToMarkdownConverter.ConvertToMarkdown(stream));
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, string imagePath, IList<string> images, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Converting MS Word file to Markdown with images");

        return Task.FromResult(DocxToMarkdownConverter.ConvertToMarkdown(stream, imagePath, images));
    }
}
