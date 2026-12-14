namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// 字符串工具扩展。
/// </summary>
public static class StringExtensions
{
    /// <summary>
    /// 将换行符统一为 "\n"。
    /// </summary>
    /// <param name="text">文本。</param>
    /// <param name="trim">是否去除首尾空白。</param>
    /// <returns>规范化后的文本。</returns>
    public static string NormalizeNewlines(this string text, bool trim = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        if (trim)
        {
            text = text.Trim();
        }

        if (!text.Contains('\r'))
        {
            return text;
        }

        // 只处理 CRLF 和 CR，保留其他 Unicode 分隔符。
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    internal static string EscapeAltText(string text)
        => text.Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal);
}
