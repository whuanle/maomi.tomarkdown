using System;
using System.Collections.Generic;
using static Maomi.ToMarkdown.TextSplit.TextSplittingExtensions;

namespace Maomi.ToMarkdown.TextSplit;

/// <summary>
/// Markdown 感知分片：保护围栏代码块不被切碎，其余文本按块结构切分。
/// </summary>
internal static class MarkdownSplitter
{
    private static readonly string[] MarkdownSeparators =
    {
        "\r\n\r\n", "\n\n", "\r\n", "\n",
        "## ", "### ", "#### ", "##### ", "###### ", "# ",
        "。", "！", "？", "；", ". ", "! ", "? ", ".", "!", "?", ";",
        ", ", "，", " ",
        "",
    };

    public static IReadOnlyList<TextChunk> Split(string text, int chunkSize, int chunkOverlap, OverlapUnit overlapUnit, ITextSizeCounter sizeCounter)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<TextChunk>();
        }

        Validate(chunkSize, chunkOverlap);

        var chunks = new List<TextChunk>();
        int chunkStart = 0;
        int currentSize = 0;
        int blockStart = 0;
        ReadOnlySpan<char> fence = default;

        // 只扫描行首和围栏，保留原文中的换行符和偏移量。
        for (int start = 0; start < text.Length;)
        {
            int end = GetLineEnd(text, start);
            var line = text.AsSpan(start, end - start).TrimStart(' ');
            if (fence.IsEmpty)
            {
                fence = OpeningFence(line);
                if (!fence.IsEmpty)
                {
                    PackBlock(blockStart, start, isCode: false);
                    blockStart = start;
                }
            }
            else if (line.StartsWith(fence) && line[fence.Length..].IsWhiteSpace())
            {
                PackBlock(blockStart, end, isCode: true);
                blockStart = end;
                fence = default;
            }

            start = end;
        }

        // 未闭合的围栏一直延续到文末。
        PackBlock(blockStart, text.Length, isCode: !fence.IsEmpty);
        Flush(text.Length);
        FinalizeChunks(text, chunks, chunkOverlap, overlapUnit);
        return chunks;

        void Flush(int end)
        {
            if (chunkStart < end)
            {
                chunks.Add(MakeChunk(text, chunkStart, end, string.Empty));
                chunkStart = end;
                currentSize = 0;
            }
        }

        void PackBlock(int start, int end, bool isCode)
        {
            if (start == end)
            {
                return;
            }

            int size = CountRange(text, start, end, sizeCounter);
            if (size > chunkSize - currentSize)
            {
                Flush(start);
            }

            if (size <= chunkSize)
            {
                currentSize += size;
                return;
            }

            if (isCode)
            {
                SplitCodeLines(text, start, end, chunkSize, sizeCounter, chunks);
            }
            else
            {
                SplitOversized(text, start, end, chunkSize, MarkdownSeparators, 0, sizeCounter, chunks);
            }

            chunkStart = end;
        }
    }

    private static ReadOnlySpan<char> OpeningFence(ReadOnlySpan<char> line)
    {
        if (line.Length < 3 || line[0] is not ('~' or '`'))
        {
            return default;
        }

        int length = 1;
        while (length < line.Length && line[length] == line[0])
        {
            length++;
        }

        return length >= 3 ? line[..length] : default;
    }

    private static int GetLineEnd(string text, int start)
    {
        int newline = text.IndexOf('\n', start);
        return newline < 0 ? text.Length : newline + 1;
    }

    // 超出预算的代码块按整行打包，单行超长时也不从中间切断。
    private static void SplitCodeLines(string text, int start, int end, int chunkSize,
        ITextSizeCounter sizeCounter, List<TextChunk> chunks)
    {
        int chunkStart = start;
        int currentSize = 0;
        while (start < end)
        {
            int lineEnd = GetLineEnd(text, start);
            int size = CountRange(text, start, lineEnd, sizeCounter);
            if (start > chunkStart && size > chunkSize - currentSize)
            {
                chunks.Add(MakeChunk(text, chunkStart, start, string.Empty));
                chunkStart = start;
                currentSize = 0;
            }

            currentSize += size;
            start = lineEnd;
        }

        chunks.Add(MakeChunk(text, chunkStart, end, string.Empty));
    }
}
