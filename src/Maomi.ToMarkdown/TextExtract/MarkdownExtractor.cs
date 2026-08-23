using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// Markdown 抽取器。
/// </summary>
public sealed class MarkdownExtractor : ITextExtractor
{
    private readonly ILogger<MarkdownExtractor> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkdownExtractor"/> class.
    /// </summary>
    /// <param name="loggerFactory">日志工厂。</param>
    public MarkdownExtractor(ILoggerFactory? loggerFactory = null)
    {
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MarkdownExtractor>();
    }

    /// <inheritdoc />
    public bool SupportsMimeType(string mimeType)
    {
        return mimeType != null && mimeType.StartsWith(MimeTypes.MarkDown, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public async Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Extracting text from markdown file");

        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        return content.Trim();
    }
}
