namespace Maomi.ToMarkdown.TextSplit;

/// <summary>
/// 文本大小计数器：统计一段文本耗费的计费单位（字符数、token 数等）。
/// </summary>
/// <remarks>
/// 实现必须保证 <see cref="Count"/> 对文本长度单调不减（文本越长，返回值越大），
/// 因为分片算法在回退（按预算切分）时依赖这一性质来定位边界。
/// </remarks>
public interface ITextSizeCounter
{
    /// <summary>
    /// 统计文本的大小。数值越大代表文本越长。
    /// </summary>
    /// <param name="text">要统计的文本，不会为 null。</param>
    /// <returns>表示大小的整数，必须单调不减。</returns>
    int Count(string text);
}
