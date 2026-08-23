using System;
using System.Collections.Generic;
using System.IO;
using Maomi.ToMarkdown.TextExtract;

namespace Maomi.ToMarkdown;

/// <summary>
/// 根据文件扩展名识别 MIME 类型。
/// </summary>
public sealed class MimeTypesDetection
{
    private static readonly Dictionary<string, string> ExtensionTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        { ".txt", MimeTypes.PlainText },
        { ".json", MimeTypes.Json },
        { ".md", MimeTypes.MarkDown },
        { ".markdown", MimeTypes.MarkDown },
        { ".html", MimeTypes.Html },
        { ".htm", MimeTypes.Html },
        { ".pdf", MimeTypes.Pdf },
        { ".docx", MimeTypes.MsWordX },
        { ".xlsx", MimeTypes.MsExcelX },
        { ".pptx", MimeTypes.MsPowerPointX },
    };

    /// <summary>
    /// 根据文件扩展名返回 MIME 类型，不支持时抛出异常。
    /// </summary>
    /// <param name="filename">文件名。</param>
    /// <returns>MIME 类型。</returns>
    /// <exception cref="NotSupportedException">不支持的文件类型。</exception>
    public string GetFileType(string filename)
    {
        if (TryGetFileType(filename, out var mimeType))
        {
            return mimeType!;
        }

        throw new NotSupportedException($"File type not supported: {filename}");
    }

    /// <summary>
    /// 尝试根据文件扩展名返回 MIME 类型。
    /// </summary>
    /// <param name="filename">文件名。</param>
    /// <param name="mimeType">输出 MIME 类型。</param>
    /// <returns>是否识别成功。</returns>
    public bool TryGetFileType(string filename, out string? mimeType)
    {
        return ExtensionTypes.TryGetValue(Path.GetExtension(filename), out mimeType);
    }
}
