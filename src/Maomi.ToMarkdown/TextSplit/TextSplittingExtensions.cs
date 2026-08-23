using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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

        var chunks = SplitRecursively(text, chunkSize, separators, 0, 0, sizeCounter);
        FinalizeChunks(text, chunks, chunkOverlap, overlapUnit);
        return chunks;
    }

    private static void Validate(int chunkSize, int chunkOverlap)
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

    private static List<TextChunk> SplitRecursively(string text, int chunkSize, string[] separators, int separatorIndex, int startPos, ITextSizeCounter sizeCounter)
    {
        var chunks = new List<TextChunk>();
        int length = text.Length;

        // 整体能装下一个块
        if (sizeCounter.Count(text) <= chunkSize)
        {
            if (length > 0)
            {
                chunks.Add(MakeChunk(text, length, startPos, GetSeparator(separators, separatorIndex)));
            }

            return chunks;
        }

        // 分隔符耗尽，按大小预算兜底
        if (separatorIndex >= separators.Length)
        {
            AddBudgetChunks(text, chunkSize, startPos, chunks, sizeCounter);
            return chunks;
        }

        var separator = separators[separatorIndex];

        // 空分隔符：按大小预算均匀切
        if (separator.Length == 0)
        {
            AddBudgetChunks(text, chunkSize, startPos, chunks, sizeCounter);
            return chunks;
        }

        // 当前分隔符不存在，用下一级分隔符递归
        if (!text.Contains(separator, StringComparison.Ordinal))
        {
            chunks.AddRange(SplitRecursively(text, chunkSize, separators, separatorIndex + 1, startPos, sizeCounter));
            return chunks;
        }

        // 按本分隔符切分，并让分隔符附着在前一段末尾，保证不丢失任何字符。
        var pieces = SplitKeepingSeparator(text, separator);
        var builder = new StringBuilder();
        int curStart = -1;
        int currentSize = 0;

        void Flush()
        {
            if (builder.Length == 0)
            {
                return;
            }

            chunks.Add(MakeChunk(builder.ToString(), builder.Length, curStart, separator));
            builder.Clear();
            curStart = -1;
            currentSize = 0;
        }

        foreach (var piece in pieces)
        {
            int pieceSize = sizeCounter.Count(piece.Text);

            if (pieceSize <= chunkSize)
            {
                if (builder.Length > 0 && currentSize + pieceSize > chunkSize)
                {
                    Flush();
                }

                if (builder.Length == 0)
                {
                    curStart = startPos + piece.Start;
                }

                builder.Append(piece.Text);
                currentSize += pieceSize;
            }
            else
            {
                Flush();
                chunks.AddRange(SplitRecursively(piece.Text, chunkSize, separators, separatorIndex + 1, startPos + piece.Start, sizeCounter));
            }
        }

        Flush();

        return chunks;
    }

    private static List<(string Text, int Start, int End)> SplitKeepingSeparator(string text, string separator)
    {
        var result = new List<(string, int, int)>();
        int last = 0;
        int idx = text.IndexOf(separator, StringComparison.Ordinal);

        while (idx != -1)
        {
            int end = idx + separator.Length;
            result.Add((text.Substring(last, end - last), last, end));
            last = end;
            idx = text.IndexOf(separator, last, StringComparison.Ordinal);
        }

        if (last < text.Length)
        {
            result.Add((text.Substring(last), last, text.Length));
        }

        return result;
    }

    private static void AddBudgetChunks(string text, int chunkSize, int startPos, List<TextChunk> chunks, ITextSizeCounter sizeCounter)
    {
        int n = text.Length;
        int i = 0;

        while (i < n)
        {
            // 二分找到使 counter(text[i..best]) <= chunkSize 的最大边界
            int lo = i + 1;
            int hi = n;
            int best = i + 1;

            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (sizeCounter.Count(text.Substring(i, mid - i)) <= chunkSize)
                {
                    best = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            var chunkText = text.Substring(i, best - i);
            chunks.Add(MakeChunk(chunkText, best - i, startPos + i, string.Empty));
            i = best;
        }
    }

    private static TextChunk MakeChunk(string chunkText, int length, int startPos, string separator)
    {
        return new TextChunk
        {
            Text = chunkText,
            ChunkText = chunkText,
            OverlapText = string.Empty,
            StartPosition = startPos + 1,
            EndPosition = startPos + length,
            SeparatorUsed = separator,
            ChunkIndex = 0,
        };
    }

    private static string GetSeparator(string[] separators, int separatorIndex)
    {
        return separatorIndex < separators.Length ? separators[separatorIndex] : string.Empty;
    }

    // ------------------------------------------------
    //  元数据 + 重叠
    // ------------------------------------------------

    private static void FinalizeChunks(string text, List<TextChunk> chunks, int chunkOverlap, OverlapUnit overlapUnit)
    {
        for (int i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            chunk.ChunkIndex = i + 1;
            (chunk.StartLine, chunk.StartColumn) = GetLineColumn(text, chunk.StartPosition - 1);
            (chunk.EndLine, chunk.EndColumn) = GetLineColumn(text, chunk.EndPosition - 1);
        }

        if (chunkOverlap > 0 && chunks.Count > 1)
        {
            ApplyOverlap(chunks, chunkOverlap, overlapUnit);
        }
    }

    private static void ApplyOverlap(List<TextChunk> chunks, int chunkOverlap, OverlapUnit overlapUnit)
    {
        var first = chunks[0];
        var result = new List<TextChunk> { first };

        for (int i = 1; i < chunks.Count; i++)
        {
            var prev = chunks[i - 1];
            var current = chunks[i];
            var overlap = GetOverlap(prev.ChunkText, chunkOverlap, overlapUnit);

            var newChunk = new TextChunk
            {
                Text = overlap + current.ChunkText,
                OverlapText = overlap,
                ChunkText = current.ChunkText,
                StartPosition = current.StartPosition,
                EndPosition = current.EndPosition,
                SeparatorUsed = current.SeparatorUsed,
                ChunkIndex = current.ChunkIndex,
                StartLine = current.StartLine,
                StartColumn = current.StartColumn,
                EndLine = current.EndLine,
                EndColumn = current.EndColumn,
            };

            result.Add(newChunk);
        }

        // 就地更新前 N-1 块没有变的 Text 部分；此处直接替换列表内容
        for (int i = 0; i < result.Count; i++)
        {
            chunks[i] = result[i];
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
        var candidate = text.Substring(start);

        int wordStart = candidate.IndexOfAny(WordBoundaries);
        if (wordStart >= 0 && wordStart < candidate.Length - 1)
        {
            return candidate.Substring(wordStart + 1);
        }

        return candidate;
    }

    private static char[] WordBoundaries { get; } =
    {
        ' ', '\n', '\r', '\t', '\f',
        '.', ',', ';', ':', '!', '?',
        '(', ')', '[', ']', '{', '}',
        '"', '\'', '。', '，', '；', '：', '！', '？',
    };

    private static string GetSentenceOverlap(string source, int sentenceCount)
    {
        var starts = EnumerateUnitStarts(source, SentenceBoundary, QuoteChars);
        return TakeTailUnsafe(source, starts, sentenceCount);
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

    private static string TakeTailUnsafe(string source, List<int> unitStarts, int count)
    {
        var take = Math.Min(count, unitStarts.Count);
        if (take <= 0)
        {
            return string.Empty;
        }

        var start = unitStarts[unitStarts.Count - take];
        return start > 0 ? source.Substring(start) : source;
    }

    private static List<int> EnumerateUnitStarts(string source, Func<char, bool> isBoundary, char[] quoteChars)
    {
        var starts = new List<int> { 0 };
        int n = source.Length;

        for (int i = 0; i < n; i++)
        {
            if (!isBoundary(source[i]))
            {
                continue;
            }

            int j = i + 1;
            while (j < n && Array.IndexOf(quoteChars, source[j]) >= 0)
            {
                j++;
            }

            // 跳过分隔符后的空白
            while (j < n && (source[j] == ' ' || source[j] == '\t' || source[j] == '\n' || source[j] == '\r'))
            {
                j++;
            }

            if (j < n && j > 0)
            {
                starts.Add(j);
            }
        }

        return starts;
    }

    private static bool SentenceBoundary(char c)
        => c is '。' or '！' or '？' or '；' or '．' or '.' or '!' or '?' or ';';

    private static char[] QuoteChars { get; } = { '"', '\'', '”', '’', ')' };

    private static Regex BlankLineRegex { get; } = new(@"\r?\n[ \t]*\r?\n", RegexOptions.Compiled);

    private static (int line, int column) GetLineColumn(string text, int position)
    {
        if (position < 0 || position > text.Length)
        {
            return (1, 1);
        }

        int line = 1;
        int lastNewline = -1;

        for (int i = 0; i < position; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lastNewline = i;
            }
        }

        return (line, position - lastNewline);
    }

    // 供 MarkdownSplitter 内部复用的基础切分引擎
    internal static List<TextChunk> SplitRecursivelyInternal(string text, int chunkSize, string[] separators, int separatorIndex, int startPos, ITextSizeCounter sizeCounter)
        => SplitRecursively(text, chunkSize, separators, separatorIndex, startPos, sizeCounter);

    internal static void FinalizeInternal(string text, List<TextChunk> chunks, int chunkOverlap, OverlapUnit overlapUnit)
        => FinalizeChunks(text, chunks, chunkOverlap, overlapUnit);
}
