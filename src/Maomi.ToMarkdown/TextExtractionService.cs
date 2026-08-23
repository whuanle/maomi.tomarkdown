using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Maomi.ToMarkdown.TextExtract;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown;

/// <summary>
/// 文本抽取服务：按 MIME 类型挑选合适的抽取器并抽取纯文本。
/// </summary>
public sealed class TextExtractionService
{
    private readonly IEnumerable<ITextExtractor> _extractors;
    private readonly ILogger<TextExtractionService> _log;
    private readonly MimeTypesDetection _mimeTypeDetection = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TextExtractionService"/> class.
    /// </summary>
    /// <param name="extractors">注册的抽取器集合。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    public TextExtractionService(IEnumerable<ITextExtractor> extractors, ILoggerFactory? loggerFactory = null)
    {
        _extractors = extractors;
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<TextExtractionService>();
    }

    /// <summary>
    /// 抽取文件的纯文本。
    /// </summary>
    /// <param name="filePath">文件路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>抽取出的纯文本。</returns>
    /// <exception cref="FileNotFoundException">文件不存在。</exception>
    public async Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"File not found: {filePath}");
        }

        _log.LogTrace("File exists, reading {FilePath}", filePath);
        FileInfo fileInfo = new(filePath);
        var fileType = _mimeTypeDetection.GetFileType(fileInfo.Name);
        using var stream = File.OpenRead(filePath);
        return await ExtractAsync(fileInfo.Name, fileType, stream, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 抽取文件流的纯文本。
    /// </summary>
    /// <param name="stream">文件内容流。</param>
    /// <param name="fileName">用于识别 MIME 类型的文件名。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>抽取出的纯文本。</returns>
    public async Task<string> ExtractAsync(Stream stream, string fileName, CancellationToken cancellationToken = default)
    {
        var fileType = _mimeTypeDetection.GetFileType(fileName);
        return await ExtractAsync(fileName, fileType, stream, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> ExtractAsync(string fileName, string mimeType, Stream stream, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(mimeType))
        {
            throw new NotSupportedException($"Empty MIME type, file '{fileName}' will be ignored");
        }

        // If multiple extractors support this type, it means the extractor has been redefined, so take the last one.
        var extractor = _extractors.LastOrDefault(e => e.SupportsMimeType(mimeType));
        if (extractor is null)
        {
            throw new NotSupportedException($"File MIME type not supported: {mimeType} - ignoring the file {fileName}");
        }

        _log.LogDebug("Extracting text from file '{FileName}' with mime type '{MimeType}' using extractor '{Extractor}'",
            fileName, mimeType, extractor.GetType().FullName);

        return await extractor.ExtractAsync(stream, cancellationToken).ConfigureAwait(false);
    }
}
