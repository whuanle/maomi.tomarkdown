namespace Maomi.ToMarkdown.TextSplit;

/// <summary>
/// 分片结果：一段切割出的文本块及其元数据。
/// </summary>
public sealed class TextChunk
{
    /// <summary>
    /// 完整的块文本，包含上一块重叠进来的内容（首块为空）。
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// 重叠进来的一段文本（首块为空）。
    /// </summary>
    public string OverlapText { get; set; } = string.Empty;

    /// <summary>
    /// 去除了重叠内容的原始块文本。
    /// </summary>
    public string ChunkText { get; set; } = string.Empty;

    /// <summary>
    /// 该块在原始文本中的 1-based 起始字符位置。
    /// </summary>
    public int StartPosition { get; set; }

    /// <summary>
    /// 该块在原始文本中的 1-based 结束字符位置（含）。
    /// </summary>
    public int EndPosition { get; set; }

    /// <summary>
    /// 用于切出该块的分隔符。
    /// </summary>
    public string SeparatorUsed { get; set; } = string.Empty;

    /// <summary>
    /// 该块在所有分块中的 1-based 序号。
    /// </summary>
    public int ChunkIndex { get; set; }

    /// <summary>
    /// 该块起始字符所在的 1-based 行号。
    /// </summary>
    public int StartLine { get; set; }

    /// <summary>
    /// 该块起始字符所在的 1-based 列号。
    /// </summary>
    public int StartColumn { get; set; }

    /// <summary>
    /// 该块结束字符所在的 1-based 行号。
    /// </summary>
    public int EndLine { get; set; }

    /// <summary>
    /// 该块结束字符所在的 1-based 列号。
    /// </summary>
    public int EndColumn { get; set; }
}
