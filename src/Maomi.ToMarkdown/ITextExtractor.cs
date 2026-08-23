using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// 文件文本抽取器：按 MIME 类型识别，并把原始文件内容抽取为纯文本。
/// </summary>
public interface ITextExtractor
{
    /// <summary>
    /// 判断该抽取器是否能处理指定的 MIME 类型。
    /// </summary>
    /// <param name="mimeType">MIME 类型。</param>
    /// <returns>true 表示支持。</returns>
    bool SupportsMimeType(string mimeType);

    /// <summary>
    /// 从文件流中抽取纯文本。
    /// </summary>
    /// <param name="stream">文件内容流。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>抽取出的纯文本。</returns>
    Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default);

    /// <summary>
    /// 从文件流中抽取纯文本。
    /// </summary>
    /// <param name="stream">文件内容流。</param>
    /// <param name="imagePath"></param>
    /// <param name="images">用于存储抽取出的图片路径的列表</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>抽取出的纯文本。</returns>
    virtual Task<string> ExtractAsync(Stream stream, string imagePath, IList<string> images, CancellationToken cancellationToken = default)
    {
        return ExtractAsync(stream, cancellationToken);
    }
}