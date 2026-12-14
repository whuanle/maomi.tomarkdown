using System;
using System.Collections.Generic;
using System.Linq;
using System.Buffers;
using System.Text.RegularExpressions;

namespace Maomi.ToMarkdown.TextSplit;

/// <summary>
/// 文本分片扩展方法：把长文本切割成若干 <see cref="TextChunk"/>，用于 RAG / 语料库建设。
/// 提供按不同语义粒度分片的方法，全部为无状态的静态扩展。
/// </summary>
public static class TextSplittingExtensions
{
    /// <summary>
    /// 通用递归分片：按段落→句子→词→字符的层级回退切分（LangChain 风格），适合绝大多数文本。
    /// </summary>
    /// <param name="text">要分片的文本。</param>
    /// <param name="chunkSize">每个分块的最大大小（单位由 <paramref name="sizeCounter"/> 决定，默认按字符数）。</param>
    /// <param name="chunkOverlap">重叠的量，单位由 <paramref name="overlapUnit"/> 决定。</param>
    /// <param name="overlapUnit">重叠单位（字符 / 句子 / 段落）。</param>
    /// <param name="separators">自定义分隔符，为 null 时使用默认分隔符。</param>
    /// <param name="sizeCounter">大小计数器，为 null 时使用 <see cref="CharacterSizeCounter"/>。</param>
    public static IReadOnlyList<TextChunk> SplitRecursive(this string text, int chunkSize, int chunkOverlap = 0, OverlapUnit overlapUnit = OverlapUnit.Character, string[]? separators = null, ITextSizeCounter? sizeCounter = null)
        => SplitCore(text, chunkSize, chunkOverlap, overlapUnit, separators ?? DefaultSeparators, sizeCounter ?? CharacterSizeCounter.Instance);

    /// <summary>
    /// 固定大小分片：忽略语义，按固定大小直接切分（默认按字符数）。
    /// </summary>
    /// <param name="text">要分片的文本。</param>
    /// <param name="chunkSize">每个分块的最大大小。</param>
    /// <param name="chunkOverlap">重叠的量。</param>
    /// <param name="overlapUnit">重叠单位。</param>
    /// <param name="sizeCounter">大小计数器，默认按字符数。</param>
    public static IReadOnlyList<TextChunk> SplitFixedSize(this string text, int chunkSize, int chunkOverlap = 0, OverlapUnit overlapUnit = OverlapUnit.Character, ITextSizeCounter? sizeCounter = null)
        => SplitCore(text, chunkSize, chunkOverlap, overlapUnit, EmptySeparator, sizeCounter ?? CharacterSizeCounter.Instance);

    /// <summary>
    /// 句子分片：在句子边界进行尽量长的切分，适合语义较完整的文本块。
    /// </summary>
    /// <param name="text">要分片的文本。</param>
    /// <param name="chunkSize">每个分块的最大大小。</param>
    /// <param name="chunkOverlap">重叠的量。</param>
    /// <param name="overlapUnit">重叠单位。</param>
    /// <param name="sizeCounter">大小计数器，默认按字符数。</param>
    public static IReadOnlyList<TextChunk> SplitBySentence(this string text, int chunkSize, int chunkOverlap = 0, OverlapUnit overlapUnit = OverlapUnit.Sentence, ITextSizeCounter? sizeCounter = null)
        => SplitCore(text, chunkSize, chunkOverlap, overlapUnit, SentenceSeparators, sizeCounter ?? CharacterSizeCounter.Instance);

    /// <summary>
    /// 段落分片：在段落（空行）边界进行尽量长的切分，块大但语义完整。
    /// </summary>
    /// <param name="text">要分片的文本。</param>
    /// <param name="chunkSize">每个分块的最大大小。</param>
    /// <param name="chunkOverlap">重叠的量。</param>
    /// <param name="overlapUnit">重叠单位。</param>
    /// <param name="sizeCounter">大小计数器，默认按字符数。</param>
    public static IReadOnlyList<TextChunk> SplitByParagraph(this string text, int chunkSize, int chunkOverlap = 0, OverlapUnit overlapUnit = OverlapUnit.Paragraph, ITextSizeCounter? sizeCounter = null)
        => SplitCore(text, chunkSize, chunkOverlap, overlapUnit, ParagraphSeparators, sizeCounter ?? CharacterSizeCounter.Instance);

    /// <summary>
    /// Markdown 感知分片：保护代码块，尽可能在标题 / 列表 / 表格等结构边界切分，避免切碎 Markdown 结构。
    /// </summary>
    /// <param name="text">要分片的文本。</param>
    /// <param name="chunkSize">每个分块的最大大小。</param>
    /// <param name="chunkOverlap">重叠的量。</param>
    /// <param name="overlapUnit">重叠单位。</param>
    /// <param name="sizeCounter">大小计数器，默认按字符数。</param>
    public static IReadOnlyList<TextChunk> SplitByMarkdown(this string text, int chunkSize, int chunkOverlap = 0, OverlapUnit overlapUnit = OverlapUnit.Character, ITextSizeCounter? sizeCounter = null)
        => MarkdownSplitter.Split(text, chunkSize, chunkOverlap, overlapUnit, sizeCounter ?? CharacterSizeCounter.Instance);

    // ------------------------------------------------
    //  默认分隔符（中文友好）
    // ------------------------------------------------

    /// <summary>
    /// 通用默认分隔符：从大语义单元（段落）到小语义单元（字符）。
    /// </summary>
    private static readonly string[] DefaultSeparators =
    {
        "\r\n\r\n", "\n\n",               // 段落
        "\r\n", "\n",                      // 换行
        "。", "！", "？", "；", "．", ". ", "! ", "? ", "; ", ".", "!", "?", ";", "：", ":",
        ", ", "，", " ",                    // 词
        ""                                 // 字符级兜底
    };

    /// <summary>
    /// 句子级分隔符（句子优先，再退而用词、字符，避免超长句子被从单词中间切断）。
    /// </summary>
    private static readonly string[] SentenceSeparators =
    {
        "。", "！", "？", "；", "．",
        ". ", "! ", "? ", "; ",
        ".", "!", "?", ";", "：", ":",
        ", ", "，", "、", " ",            // 词
        ""                             // 字符级兜底
    };

    /// <summary>
    /// 段落级分隔符（段落优先，再退而用句子、词、字符）。
    /// </summary>
    private static readonly string[] ParagraphSeparators =
    {
        "\r\n\r\n", "\n\n", "\r\n", "\n",
        "。", "！", "？", "；", "．",
        ". ", "! ", "? ", "; ",
        ".", "!", "?", ";", "：", ":",
        ", ", "，", "、", " ",            // 词
        ""                              // 字符级兜底
    };

    /// <summary>
    /// 仅字符级分隔符（用于固定长度切分）。
    /// </summary>
    private static readonly string[] EmptySeparator = { "" };

    // ------------------------------------------------
    //  核心引擎
    // ------------------------------------------------

    private static IReadOnlyList<TextChunk> SplitCore(string text, int chunkSize, int chunkOverlap, OverlapUnit overlapUnit, string[] separators, ITextSizeCounter sizeCounter)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<TextChunk>();
        }

        Validate(chunkSize, chunkOverlap);

        var chunks = new List<TextChunk>();
        if (sizeCounter.Count(text) <= chunkSize)
        {
            chunks.Add(MakeChunk(text, 0, text.Length, separators.Length == 0 ? string.Empty : separators[0]));
        }
        else
        {
            SplitOversized(text, 0, text.Length, chunkSize, separators, 0, sizeCounter, chunks);
        }

        FinalizeChunks(text, chunks, chunkOverlap, overlapUnit);
        return chunks;
    }

    internal static void Validate(int chunkSize, int chunkOverlap)
    {
        if (chunkSize <= 0)
        {
            throw new ArgumentException("Chunk size must be positive.", nameof(chunkSize));
        }

        if (chunkOverlap < 0)
        {
            throw new ArgumentException("Chunk overlap cannot be negative.", nameof(chunkOverlap));
        }
    }

    // 所有区间均为原文中的 [start, end)，只在生成结果或调用自定义计数器时创建子串。
    internal static int CountRange(string text, int start, int end, ITextSizeCounter sizeCounter)
        => sizeCounter is CharacterSizeCounter ? end - start : sizeCounter.Count(text[start..end]);

    internal static void SplitOversized(string text, int start, int end, int chunkSize, string[] separators,
        int separatorIndex, ITextSizeCounter sizeCounter, List<TextChunk> chunks)
    {
        for (; separatorIndex < separators.Length; separatorIndex++)
        {
            var separator = separators[separatorIndex];
            if (separator.Length == 0)
            {
                break;
            }

            int match = text.IndexOf(separator, start, end - start, StringComparison.Ordinal);
            if (match < 0)
            {
                continue;
            }

            // 分隔符留在前一段的末尾。能合并的相邻段只记录起点和累计大小。
            int chunkStart = start;
            int currentSize = 0;
            while (start < end)
            {
                int pieceEnd = match < 0 ? end : match + separator.Length;
                int pieceSize = CountRange(text, start, pieceEnd, sizeCounter);
                if (chunkStart < start && pieceSize > chunkSize - currentSize)
                {
                    chunks.Add(MakeChunk(text, chunkStart, start, separator));
                    chunkStart = start;
                    currentSize = 0;
                }

                if (pieceSize > chunkSize)
                {
                    SplitOversized(text, start, pieceEnd, chunkSize, separators, separatorIndex + 1, sizeCounter, chunks);
                    chunkStart = pieceEnd;
                }
                else
                {
                    currentSize += pieceSize;
                }

                start = pieceEnd;
                match = text.IndexOf(separator, start, end - start, StringComparison.Ordinal);
            }

            if (chunkStart < end)
            {
                chunks.Add(MakeChunk(text, chunkStart, end, separator));
            }

            return;
        }

        while (start < end)
        {
            int next = sizeCounter is CharacterSizeCounter
                ? start + Math.Min(chunkSize, end - start)
                : FindBudgetEnd(text, start, end, chunkSize, sizeCounter);
            chunks.Add(MakeChunk(text, start, next, string.Empty));
            start = next;
        }
    }

    private static int FindBudgetEnd(string text, int start, int end, int chunkSize, ITextSizeCounter sizeCounter)
    {
        // 自定义计数器按预算二分查找，单个字符超出预算时也要向前推进。
        int lo = start + 1;
        int hi = end;
        int best = lo;
        while (lo <= hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (sizeCounter.Count(text[start..mid]) <= chunkSize)
            {
                best = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return best;
    }

    internal static TextChunk MakeChunk(string text, int start, int end, string separator)
    {
        var content = text[start..end];
        return new TextChunk
        {
            Text = content,
            ChunkText = content,
            StartPosition = start + 1,
            EndPosition = end,
            SeparatorUsed = separator,
        };
    }

    internal static void FinalizeChunks(string text, List<TextChunk> chunks, int chunkOverlap, OverlapUnit overlapUnit)
    {
        var positions = new LinePositionTracker(text);
        for (int i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            chunk.ChunkIndex = i + 1;
            (chunk.StartLine, chunk.StartColumn) = positions.At(chunk.StartPosition - 1);
            (chunk.EndLine, chunk.EndColumn) = positions.At(chunk.EndPosition - 1);

            if (i > 0 && chunkOverlap > 0)
            {
                chunk.OverlapText = GetOverlap(chunks[i - 1].ChunkText, chunkOverlap, overlapUnit);
                chunk.Text = chunk.OverlapText + chunk.ChunkText;
            }
        }
    }

    private static string GetOverlap(string source, int amount, OverlapUnit unit)
    {
        if (amount <= 0 || string.IsNullOrEmpty(source))
        {
            return string.Empty;
        }

        switch (unit)
        {
            case OverlapUnit.Sentence:
                return GetSentenceOverlap(source, amount);
            case OverlapUnit.Paragraph:
                return GetParagraphOverlap(source, amount);
            default:
                return GetWordSafeOverlap(source, amount);
        }
    }

    private static string GetWordSafeOverlap(string text, int maxLength)
    {
        var start = Math.Max(0, text.Length - maxLength);
        var candidate = text.AsSpan(start);

        int wordStart = candidate.IndexOfAny(WordBoundaries);
        if (wordStart >= 0 && wordStart < candidate.Length - 1)
        {
            start += wordStart + 1;
        }

        return text[start..];
    }

    private static readonly SearchValues<char> WordBoundaries = SearchValues.Create(
    [
        ' ', '\n', '\r', '\t', '\f',
        '.', ',', ';', ':', '!', '?',
        '(', ')', '[', ']', '{', '}',
        '"', '\'', '。', '，', '；', '：', '！', '？',
    ]);

    private static string GetSentenceOverlap(string source, int sentenceCount)
    {
        // 从末尾找到需要的句子起点，跳过句末的引号和空白。
        for (int i = source.Length - 1; i >= 0; i--)
        {
            if (source[i] is not ('。' or '！' or '？' or '；' or '．' or '.' or '!' or '?' or ';'))
            {
                continue;
            }

            int start = i + 1;
            while (start < source.Length && source[start] is '"' or '\'' or '”' or '’' or ')')
            {
                start++;
            }

            while (start < source.Length && source[start] is ' ' or '\t' or '\n' or '\r')
            {
                start++;
            }

            if (start < source.Length && --sentenceCount == 0)
            {
                return source[start..];
            }
        }

        return source;
    }

    private static string GetParagraphOverlap(string source, int paragraphCount)
    {
        if (paragraphCount <= 0 || string.IsNullOrEmpty(source))
        {
            return string.Empty;
        }

        var parts = BlankLineRegex.Split(source);
        var paragraphs = parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        if (paragraphs.Length == 0)
        {
            return string.Empty;
        }

        var take = Math.Min(paragraphCount, paragraphs.Length);
        return string.Join("\n\n", paragraphs, paragraphs.Length - take, take);
    }

    private static Regex BlankLineRegex { get; } = new(@"\r?\n[ \t]*\r?\n", RegexOptions.Compiled);
}
