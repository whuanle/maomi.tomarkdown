namespace Maomi.ToMarkdown.TextSplit;

/// <summary>
/// 按字符数统计文本大小的计数器（默认实现，无任何外部依赖）。
/// </summary>
public sealed class CharacterSizeCounter : ITextSizeCounter
{
    /// <summary>
    /// 全局共享实例。
    /// </summary>
    public static CharacterSizeCounter Instance { get; } = new();

    private CharacterSizeCounter()
    {
    }

    /// <inheritdoc />
    public int Count(string text) => text.Length;
}
