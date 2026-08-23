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

        char[] buffer = new char[text.Length];
        int bufferPos = 0;

        int i = 0;
        if (trim)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }
        }

        int lastNonWhitespacePos = -1;

        for (; i < text.Length; i++)
        {
            char c = text[i];

            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                buffer[bufferPos] = '\n';
            }
            else
            {
                buffer[bufferPos] = c;
            }

            if (!trim || !char.IsWhiteSpace(buffer[bufferPos]))
            {
                lastNonWhitespacePos = bufferPos;
            }

            bufferPos++;
        }

        int finalLength = (trim && lastNonWhitespacePos >= 0)
            ? lastNonWhitespacePos + 1
            : bufferPos;

        if (finalLength < 0)
        {
            finalLength = 0;
        }

        return new string(buffer, 0, finalLength);
    }
}
