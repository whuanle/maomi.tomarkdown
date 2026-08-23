using Maomi.ToMarkdown.TextSplit;
using SharpToken;

namespace Maomi.ToMarkdown.Token;

/// <summary>
/// 基于 SharpToken（tiktoken 兼容）的 token 大小计数器，用于按 token 数进行文本分片。
/// </summary>
public sealed class TiktokenSizeCounter : ITextSizeCounter
{
    private static readonly HashSet<string> EncodingNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "r50k_base", "p50k_base", "p50k_edit", "cl100k_base", "o200k_base", "o200k_harmony", "claude",
    };

    private readonly GptEncoding _encoding;

    /// <summary>
    /// Initializes a new instance of the <see cref="TiktokenSizeCounter"/> class using指定的编码。
    /// </summary>
    /// <param name="encoding">编码。</param>
    public TiktokenSizeCounter(TiktokenEncoding encoding = TiktokenEncoding.Cl100kBase)
    {
        _encoding = GptEncoding.GetEncoding(ToName(encoding));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TiktokenSizeCounter"/> class using编码名或模型名。
    /// </summary>
    /// <param name="encodingOrModel">
    /// 编码名（如 "o200k_base"、"cl100k_base"）或模型名（如 "gpt-4"、"gpt-4o"、"claude-3.5-sonnet"）。
    /// </param>
    /// <exception cref="ArgumentException">编码名为空。</exception>
    public TiktokenSizeCounter(string encodingOrModel)
    {
        ArgumentException.ThrowIfNullOrEmpty(encodingOrModel);
        _encoding = EncodingNames.Contains(encodingOrModel)
            ? GptEncoding.GetEncoding(encodingOrModel)
            : GptEncoding.GetEncodingForModel(encodingOrModel);
    }

    /// <inheritdoc />
    public int Count(string text) => _encoding.CountTokens(text);

    private static string ToName(TiktokenEncoding encoding) => encoding switch
    {
        TiktokenEncoding.R50kBase => "r50k_base",
        TiktokenEncoding.P50kBase => "p50k_base",
        TiktokenEncoding.P50kEdit => "p50k_edit",
        TiktokenEncoding.Cl100kBase => "cl100k_base",
        TiktokenEncoding.O200kBase => "o200k_base",
        TiktokenEncoding.O200kHarmony => "o200k_harmony",
        TiktokenEncoding.Claude => "claude",
        _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null),
    };
}
