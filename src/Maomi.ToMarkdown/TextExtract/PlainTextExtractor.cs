using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// 纯文本 / JSON 抽取器。
/// </summary>
public sealed class PlainTextExtractor : ITextExtractor
{
    private readonly ILogger<PlainTextExtractor> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlainTextExtractor"/> class.
    /// </summary>
    /// <param name="loggerFactory">日志工厂。</param>
    public PlainTextExtractor(ILoggerFactory? loggerFactory = null)
    {
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<PlainTextExtractor>();
    }

    /// <inheritdoc />
    public bool SupportsMimeType(string mimeType)
    {
        return mimeType != null && (
            mimeType.StartsWith(MimeTypes.PlainText, StringComparison.OrdinalIgnoreCase) ||
            mimeType.StartsWith(MimeTypes.Json, StringComparison.OrdinalIgnoreCase)
        );
    }

    /// <inheritdoc />
    public async Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Extracting text from file");

        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        return content.Trim();
    }
}
