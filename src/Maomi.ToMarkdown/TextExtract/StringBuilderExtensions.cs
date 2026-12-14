using System.Buffers;
using System.Text;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// StringBuilder 工具扩展。
/// </summary>
public static class StringBuilderExtensions
{
    /// <summary>
    /// 追加一行，使用 Unix 换行符 "\n"。
    /// </summary>
    /// <param name="sb">目标 StringBuilder。</param>
    public static void AppendLineNix(this StringBuilder sb)
    {
        sb.Append('\n');
    }

    /// <summary>
    /// 追加一行，使用 Unix 换行符 "\n"。
    /// </summary>
    /// <param name="sb">目标 StringBuilder。</param>
    /// <param name="value">要追加的内容。</param>
    public static void AppendLineNix(this StringBuilder sb, string value)
    {
        sb.Append(value);
        sb.Append('\n');
    }

    private static readonly SearchValues<char> MarkdownSpecials = SearchValues.Create("\\`*_[]<>|");

    internal static void AppendMarkdownRun(this StringBuilder sb, ReadOnlySpan<char> text, bool bold, bool italic)
    {
        var wrap = (bold, italic) switch
        {
            (true, true) => "***",
            (true, false) => "**",
            (false, true) => "*",
            _ => string.Empty,
        };

        if (wrap.Length == 0)
        {
            AppendEscaped(sb, text);
            return;
        }

        // 只包裹有实际内容的文字，前后空白保留在标记之外。
        var trimmed = text.TrimStart();
        if (trimmed.IsEmpty)
        {
            sb.Append(text);
            return;
        }

        var core = trimmed.TrimEnd();
        sb.Append(text[..(text.Length - trimmed.Length)]).Append(wrap);
        AppendEscaped(sb, core);
        sb.Append(wrap).Append(trimmed[core.Length..]);
    }

    private static void AppendEscaped(StringBuilder sb, ReadOnlySpan<char> text)
    {
        int index;
        while ((index = text.IndexOfAny(MarkdownSpecials)) >= 0)
        {
            sb.Append(text[..index]).Append('\\').Append(text[index]);
            text = text[(index + 1)..];
        }

        sb.Append(text);
    }
}
