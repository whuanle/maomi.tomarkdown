namespace Maomi.ToMarkdown.TextSplit;

/// <summary>
/// 重叠（overlap）的单位：分片之间重叠多少内容。
/// </summary>
public enum OverlapUnit
{
    /// <summary>
    /// 重叠固定数量的字符（默认，词汇安全）。
    /// </summary>
    Character = 0,

    /// <summary>
    /// 重叠固定数量的句子。
    /// </summary>
    Sentence = 1,

    /// <summary>
    /// 重叠固定数量的段落。
    /// </summary>
    Paragraph = 2,
}
