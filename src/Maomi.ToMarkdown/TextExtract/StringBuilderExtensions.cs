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
}
