using System;
using System.Linq;
using Maomi.ToMarkdown.TextSplit;

namespace Maomi.ToMarkdown.Tests;

public sealed class TextSplitTests
{
    [Fact]
    public void EmptyText_ReturnsEmpty()
    {
        Assert.Empty("".SplitFixedSize(4));
        Assert.Empty("".SplitRecursive(4));
        Assert.Empty("".SplitBySentence(4));
        Assert.Empty("".SplitByParagraph(4));
        Assert.Empty("".SplitByMarkdown(4));
    }

    [Fact]
    public void InvalidChunkSize_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => "abc".SplitFixedSize(0));
        Assert.Equal("chunkSize", ex.ParamName);
    }

    [Fact]
    public void InvalidOverlap_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => "abc".SplitFixedSize(4, -1));
        Assert.Equal("chunkOverlap", ex.ParamName);
    }

    // ---------------- 固定长度 ----------------

    [Fact]
    public void SplitFixedSize_SplitsByExactLength()
    {
        var chunks = "0123456789".SplitFixedSize(4);

        Assert.Equal(3, chunks.Count);
        Assert.Equal("0123", chunks[0].Text);
        Assert.Equal("4567", chunks[1].Text);
        Assert.Equal("89", chunks[2].Text);
    }

    [Fact]
    public void SplitFixedSize_PositionsAreContiguous()
    {
        var chunks = "abcdefghij".SplitFixedSize(4);

        var i = 1;
        foreach (var chunk in chunks)
        {
            Assert.Equal(i, chunk.StartPosition);
            Assert.Equal(i + chunk.ChunkText.Length - 1, chunk.EndPosition);
            Assert.Equal(chunk.ChunkText, chunk.Text);
            i = chunk.EndPosition + 1;
        }

        Assert.Equal(11, i);
    }

    [Fact]
    public void SplitFixedSize_PreservesOriginalWhenReassembled()
    {
        var source = "abcdefghijklmnopqrstuvwxyz";
        var chunks = source.SplitFixedSize(7);

        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitFixedSize_WithOverlap_PrependsWordSafeOverlap()
    {
        var chunks = "abcdefghijklmnop".SplitFixedSize(8, 3);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("fgh", chunks[1].OverlapText);
        Assert.Equal("ijklmnop", chunks[1].ChunkText);
        Assert.Equal("fghijklmnop", chunks[1].Text);
        Assert.Equal("abcdefgh", chunks[0].Text);
    }

    // ---------------- 句子分片 ----------------

    [Fact]
    public void SplitBySentence_BreaksAtSentenceBoundary()
    {
        var source = "第一句。第二句。第三句。";
        var chunks = source.SplitBySentence(8);

        Assert.Equal(2, chunks.Count);
        Assert.True(chunks.All(c => c.ChunkText.Length <= 8));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitBySentence_WesternPunctuation()
    {
        var source = "Hello world. This is a test. Goodbye.";
        var chunks = source.SplitBySentence(20);

        Assert.True(chunks.Count >= 2);
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitBySentence_ExtremelyLongSentence_FallsBackToWordBoundary()
    {
        var source = "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi rho sigma";
        var chunks = source.SplitBySentence(25);

        Assert.True(chunks.Count > 1);
        Assert.True(chunks.All(c => c.ChunkText.Length <= 25));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitBySentence_ExtremelyLongWord_FallsBackToCharacters()
    {
        var source = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var chunks = source.SplitBySentence(12);

        Assert.True(chunks.Count > 1);
        Assert.True(chunks.All(c => c.ChunkText.Length <= 12));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitByParagraph_ExtremelyLongParagraph_FallsBackToSentences()
    {
        var source = "This is a very long paragraph that keeps going. It has multiple sentences inside. They should be separated. Without any blank line at all.";
        var chunks = source.SplitByParagraph(30);

        Assert.True(chunks.Count > 1);
        Assert.True(chunks.All(c => c.ChunkText.Length <= 30));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitBySentence_WithSentenceOverlap()
    {
        var source = "AAAA。BBBB。CCCC。DDDD。";
        var chunks = source.SplitBySentence(14, 1, OverlapUnit.Sentence);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("BBBB。", chunks[1].OverlapText);
        Assert.Equal("CCCC。DDDD。", chunks[1].ChunkText);
        Assert.Equal("BBBB。CCCC。DDDD。", chunks[1].Text);
    }

    // ---------------- 段落分片 ----------------

    [Fact]
    public void SplitFixedSize_SentenceOverlap_SkipsClosingQuotesAndWhitespace()
    {
        const string first = "一。\n“二！”\t三。四？\r\n";
        var chunks = (first + "五。").SplitFixedSize(first.Length, 2, OverlapUnit.Sentence);

        Assert.Equal("三。四？\r\n", chunks[1].OverlapText);
        Assert.Equal("三。四？\r\n五。", chunks[1].Text);
    }

    [Fact]
    public void SplitByParagraph_BreaksAtBlankLine()
    {
        var source = "Alpha beta gamma\n\nDelta epsilon\n\nZeta zeta";
        var chunks = source.SplitByParagraph(10);

        Assert.True(chunks.Count >= 2);
        Assert.True(chunks.All(c => c.ChunkText.Length <= 10));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitByParagraph_WithParagraphOverlap()
    {
        var source = "ParaOne\n\nParaTwo\n\nParaThree";
        var chunks = source.SplitByParagraph(14, 1, OverlapUnit.Paragraph);

        Assert.Equal(3, chunks.Count);
        Assert.Equal("ParaOne", chunks[1].OverlapText);
        Assert.Equal("ParaTwo\n\n", chunks[1].ChunkText);
        Assert.Equal("ParaTwo", chunks[2].OverlapText);
        Assert.Equal("ParaThree", chunks[2].ChunkText);
    }

    // ---------------- 递归分片 ----------------

    [Fact]
    public void SplitRecursive_ReassemblesToOriginal()
    {
        var source = "This is a long paragraph of english text. It contains many words and sentences. " +
                     "它也有一些中文内容。句子之间用标点分隔。\n\nAnother paragraph follows here.";

        var chunks = source.SplitRecursive(20);

        Assert.True(chunks.Count > 1);
        Assert.True(chunks.All(c => c.ChunkText.Length <= 20));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    // ---------------- Markdown 感知分片 ----------------

    [Fact]
    public void SplitByMarkdown_PreservesFencedCodeBlock()
    {
        var source = @"
aa bb cc dd ee ff gg hh ii jj kk
ll mm nn oo pp qq rr ss tt uu

```
let x = 1;
let y = 2;
```

ww xx yy zz abcdefgh ijklmnop
".TrimStart().ReplaceLineEndings("\n");

        var chunks = source.SplitByMarkdown(30);

        Assert.True(chunks.Count > 2);
        var codeChunk = chunks.Single(c => c.ChunkText.Contains("let x = 1;"));
        Assert.Contains("```", codeChunk.ChunkText);
        Assert.Contains("```\nlet x = 1;\nlet y = 2;\n```", codeChunk.ChunkText);
    }

    [Fact]
    public void SplitByMarkdown_ReassemblesToOriginal()
    {
        var source = "# 标题\n\n简介段落。\n\n```js\nlet x = 1;\nlet y = 2;\n```\n\n结尾文字。";

        var chunks = source.SplitByMarkdown(11, 0);

        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitByMarkdown_FitsInOneChunk_WhenShort()
    {
        var source = "short text";
        var chunks = source.SplitByMarkdown(10);

        Assert.Single(chunks);
        Assert.Equal(source, chunks[0].ChunkText);
    }

    // ---------------- 元数据 ----------------

    [Fact]
    public void SplitFixedSize_TracksColumnsAcrossSplitCrLfAndEmptyLines()
    {
        var chunks = "x\r\n\n甲\nZ".SplitFixedSize(2, 1);

        Assert.Equal(new[] { "x\r", "\n\n", "甲\n", "Z" }, chunks.Select(c => c.ChunkText));
        Assert.Equal(new[] { (1, 1), (1, 3), (3, 1), (4, 1) }, chunks.Select(c => (c.StartLine, c.StartColumn)));
        Assert.Equal(new[] { (1, 2), (2, 1), (3, 2), (4, 1) }, chunks.Select(c => (c.EndLine, c.EndColumn)));
        Assert.Equal(new[] { "", "\r", "\n", "\n" }, chunks.Select(c => c.OverlapText));
    }

    [Fact]
    public void SplitRecursive_PreservesPositionsAndSeparatorsAcrossNestedFallback()
    {
        const string text = "a||b||1234567||z";
        var chunks = text.SplitRecursive(6, separators: new[] { "missing", "||", "3" });

        Assert.Equal(new[] { "a||b||", "123", "4567||", "z" }, chunks.Select(c => c.ChunkText));
        Assert.Equal(new[] { "||", "3", "3", "||" }, chunks.Select(c => c.SeparatorUsed));
        Assert.All(chunks, c => Assert.Equal(text[(c.StartPosition - 1)..c.EndPosition], c.ChunkText));
    }

    [Fact]
    public void SplitByMarkdown_KeepsIndentedTildeFencesAndLongLinesIntact()
    {
        const string text = "intro\r\n  ~~~~cs\r\n~~~\nline longer than budget\r\n  ~~~~  \r\nafter";
        var chunks = text.SplitByMarkdown(10);

        Assert.Equal(new[] { "intro\r\n", "  ~~~~cs\r\n", "~~~\n", "line longer than budget\r\n", "  ~~~~  \r\n", "after" },
            chunks.Select(c => c.ChunkText));
        Assert.Equal(Enumerable.Range(1, 6), chunks.Select(c => c.StartLine));
        Assert.All(chunks, c => Assert.Equal(text[(c.StartPosition - 1)..c.EndPosition], c.ChunkText));
    }

    [Fact]
    public void Chunks_ReportOneBasedLineAndColumn()
    {
        var source = "ab\ncd\nef";
        var chunks = source.SplitFixedSize(8);

        Assert.Single(chunks);
        Assert.Equal(1, chunks[0].StartLine);
        Assert.Equal(1, chunks[0].StartColumn);
        Assert.Equal(3, chunks[0].EndLine);
        Assert.Equal(2, chunks[0].EndColumn);
    }

    [Fact]
    public void SplitByMarkdown_CodeBlockLargerThanChunkSize_IsSubSplitByLines()
    {
        var source = "intro\n\n```\n" +
                     string.Join("\n", Enumerable.Repeat("a reasonably long line that exceeds", 20)) +
                     "\n```\n\noutro";

        var chunks = source.SplitByMarkdown(40);

        // A code block larger than the chunk size must still be split at line boundaries,
        // never breaking inside a single line.
        Assert.True(chunks.Count > 2);
        Assert.All(chunks, c => Assert.True(c.ChunkText.Length <= 40));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitByMarkdown_UnterminatedFence_SplitsAtLineBoundaries()
    {
        var source = "above\n\n```\nlet x = 1;\nlet y = 2;\nabc";

        var chunks = source.SplitByMarkdown(12);

        // Reassembly must be lossless, and no single line may be broken in half.
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
        Assert.Contains(chunks, c => c.ChunkText == "let x = 1;\n");
        Assert.Contains(chunks, c => c.ChunkText == "let y = 2;\n");
    }

    [Fact]
    public void SplitByMarkdown_WithHeadingAndListBoundaries()
    {
        var source = "# Heading\n\npara one\n\n- item a\n- item b\n\n## Sub\n\npara two";

        var chunks = source.SplitByMarkdown(12);

        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
        // When a heading fits inside the chunk budget it must remain intact.
        Assert.Contains(chunks, c => c.ChunkText.Contains("# Heading\n"));
        Assert.Contains(chunks, c => c.ChunkText.Contains("## Sub\n"));
        Assert.True(chunks.Count > 1);
    }

    [Fact]
    public void SplitByMarkdown_WithCharacterOverlap_Reassembles()
    {
        var source = "# 标题\n\n简介段落。\n\n```js\nlet x = 1;\nlet y = 2;\n```\n\n结尾文字。";

        var chunks = source.SplitByMarkdown(10, 4);

        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
        Assert.Contains(chunks.Skip(1), c => c.OverlapText.Length > 0);
    }
}

public sealed class CustomSizeCounterTests
{
    /// <summary>A counter that measures length in words, demonstrating the documented ITextSizeCounter extension point.</summary>
    private sealed class WordCountCounter : ITextSizeCounter
    {
        public int Count(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0;
            }

            return text.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries).Length;
        }
    }

    [Fact]
    public void SplitBySentence_WithWordCounter_RespectsWordBudget()
    {
        var source = "one two three four five six seven eight nine ten";
        var counter = new WordCountCounter();

        var chunks = source.SplitBySentence(3, 0, OverlapUnit.Sentence, counter);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(counter.Count(c.ChunkText) <= 3));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitRecursive_WithWordCounter_RebuildsOriginal()
    {
        var source = "alpha beta gamma\n\ndelta epsilon zeta eta theta iota kappa lambda";

        var counter = new WordCountCounter();
        var chunks = source.SplitRecursive(4, 0, OverlapUnit.Character, null, counter);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(counter.Count(c.ChunkText) <= 4));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }
}
