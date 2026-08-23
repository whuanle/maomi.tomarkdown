namespace Maomi.ToMarkdown.Token;

/// <summary>
/// SharpToken（tiktoken 兼容）支持的编码集合。
/// </summary>
public enum TiktokenEncoding
{
    /// <summary>r50k_base</summary>
    R50kBase,

    /// <summary>p50k_base</summary>
    P50kBase,

    /// <summary>p50k_edit</summary>
    P50kEdit,

    /// <summary>cl100k_base（GPT-4 系常用）</summary>
    Cl100kBase,

    /// <summary>o200k_base（GPT-4o / GPT-5 系）</summary>
    O200kBase,

    /// <summary>o200k_harmony</summary>
    O200kHarmony,

    /// <summary>claude（Anthropic 词表）</summary>
    Claude,
}
