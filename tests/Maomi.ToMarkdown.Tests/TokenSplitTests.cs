using System;
using System.Linq;
using Maomi.ToMarkdown.TextSplit;
using Maomi.ToMarkdown.Token;

namespace Maomi.ToMarkdown.Tests;

public sealed class TokenSplitTests
{
    [Fact]
    public void TiktokenSizeCounter_CountsTokens()
    {
        var counter = new TiktokenSizeCounter("cl100k_base");
        Assert.Equal(4, counter.Count("Hello, world!"));
        Assert.True(counter.Count("This is a much longer sentence of english text.") > 4);
    }

    [Fact]
    public void TiktokenSizeCounter_EnumConstructor_MatchesEncodingName()
    {
        var byEnum = new TiktokenSizeCounter(TiktokenEncoding.Cl100kBase);
        var byName = new TiktokenSizeCounter("cl100k_base");
        Assert.Equal(byEnum.Count("Hello, world!"), byName.Count("Hello, world!"));
    }

    [Fact]
    public void TiktokenSizeCounter_ModelName_ResolvesEncoding()
    {
        var counter = new TiktokenSizeCounter("gpt-4o");
        Assert.True(counter.Count("Hello, world!") > 0);
    }

    [Fact]
    public void CharacterCounter_EqualsTextLength()
    {
        var counter = CharacterSizeCounter.Instance;
        Assert.Equal(11, counter.Count("Hello world"));
    }

    [Fact]
    public void SplitFixedSize_WithTokenCounter_SplitsByTokenBudget()
    {
        var source = "Hello, world! This is a test. Goodbye, world! Again and again.";
        var counter = new TiktokenSizeCounter("cl100k_base");

        var chunks = source.SplitFixedSize(6, 0, OverlapUnit.Character, counter);

        Assert.True(chunks.Count > 1);
        Assert.True(chunks.All(c => counter.Count(c.ChunkText) <= 6));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitRecursive_WithTokenCounter_RebuildsOriginal()
    {
        var source = "This is a reasonably long paragraph of english text. It has multiple sentences and words. " +
                     "第二段有一些中文内容。用来测试 token 计数分片是否无损。";

        var counter = new TiktokenSizeCounter("cl100k_base");
        var chunks = source.SplitRecursive(20, 0, OverlapUnit.Character, null, counter);

        Assert.True(chunks.Count > 1);
        Assert.True(chunks.All(c => counter.Count(c.ChunkText) <= 20));
        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public void SplitByMarkdown_WithTokenCounter_RebuildsOriginal()
    {
        var source = "# 标题\n\n介绍段落。\n\n```js\nlet x = 1;\nlet y = 2;\n```\n\n结尾文字。";

        var counter = new TiktokenSizeCounter("cl100k_base");
        var chunks = source.SplitByMarkdown(12, 0, OverlapUnit.Character, counter);

        Assert.Equal(source, string.Concat(chunks.Select(c => c.ChunkText)));
    }
}
