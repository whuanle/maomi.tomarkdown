using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// 文本抽取器静态工厂：根据 MIME 类型或文件名创建单个 <see cref="ITextExtractor"/> 实例。
/// </summary>
public static class TextExtractorFactory
{
    /// <summary>
    /// 默认抽取器的注册顺序（依赖注入与工厂共享的唯一来源）。
    /// </summary>
    private static readonly (Type Type, Func<ILoggerFactory, ITextExtractor> Creator)[] Defaults =
    {
        (typeof(PlainTextExtractor), f => new PlainTextExtractor(f)),
        (typeof(MarkdownExtractor), f => new MarkdownExtractor(f)),
        (typeof(HtmlExtractor), f => new HtmlExtractor(f)),
        (typeof(PdfExtractor), f => new PdfExtractor(f)),
        (typeof(MsWordExtractor), f => new MsWordExtractor(f)),
        (typeof(MsExcelExtractor), f => new MsExcelExtractor(new MsExcelExtractorConfig(), f)),
        (typeof(MsPowerPointExtractor), f => new MsPowerPointExtractor(new MsPowerPointExtractorConfig(), f)),
    };

    private static readonly IReadOnlyList<Type> DefaultTypeList = Defaults.Select(d => d.Type).ToList();

    /// <summary>
    /// 默认抽取器类型集合（供依赖注入注册使用，索引顺序与 <see cref="TextExtractionService"/> 的选择顺序保持一致）。
    /// </summary>
    public static IReadOnlyList<Type> DefaultExtractorTypes => DefaultTypeList;

    /// <summary>
    /// 根据 MIME 类型创建对应的抽取器实例。
    /// </summary>
    /// <param name="mimeType">MIME 类型。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>匹配的抽取器实例。</returns>
    /// <exception cref="ArgumentException">MIME 类型为空。</exception>
    /// <exception cref="NotSupportedException">没有匹配的抽取器。</exception>
    public static ITextExtractor Create(string mimeType, ILoggerFactory? loggerFactory = null)
    {
        if (string.IsNullOrWhiteSpace(mimeType))
        {
            throw new ArgumentException("MIME type is required.", nameof(mimeType));
        }

        var factory = loggerFactory ?? NullLoggerFactory.Instance;
        foreach (var (_, creator) in Defaults)
        {
            var extractor = creator(factory);
            if (extractor.SupportsMimeType(mimeType))
            {
                return extractor;
            }
        }

        throw new NotSupportedException($"No text extractor found for MIME type: {mimeType}");
    }

    /// <summary>
    /// 根据文件名（通过扩展名识别 MIME 类型）创建对应的抽取器实例。
    /// </summary>
    /// <param name="fileName">文件名（或文件路径，仅根据扩展名识别）。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    /// <returns>匹配的抽取器实例。</returns>
    /// <exception cref="ArgumentException">文件名为空。</exception>
    /// <exception cref="NotSupportedException">文件类型不受支持。</exception>
    public static ITextExtractor CreateByFileName(string fileName, ILoggerFactory? loggerFactory = null)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("File name is required.", nameof(fileName));
        }

        if (new MimeTypesDetection().TryGetFileType(fileName, out var mimeType) && mimeType is not null)
        {
            return Create(mimeType, loggerFactory);
        }

        throw new NotSupportedException($"File type not supported: {fileName}");
    }
}
