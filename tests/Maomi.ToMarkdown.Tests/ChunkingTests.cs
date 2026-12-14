using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Maomi.ToMarkdown.Agent;
using Maomi.ToMarkdown.TextSplit;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Maomi.ToMarkdown.Tests;

public sealed class ModelChunkerTests
{
    private const string Separator = ModelChunker.DefaultSeparator;

    [Fact]
    public async Task SplitWithChatClientAsync_EmptyOrWhitespace_ReturnsEmpty()
    {
        var client = new FakeChatClient("anything");
        Assert.Empty(await ModelChunker.SplitWithChatClientAsync(client, string.Empty));
        Assert.Empty(await ModelChunker.SplitWithChatClientAsync(client, "   "));
    }

    [Fact]
    public async Task SplitWithChatClientAsync_NullClient_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => ModelChunker.SplitWithChatClientAsync(null!, "text"));
    }

    [Fact]
    public async Task SplitWithChatClientAsync_SplitsOnSeparator()
    {
        var client = new FakeChatClient($"first{Separator}second{Separator}third");

        var chunks = await ModelChunker.SplitWithChatClientAsync(client, "first second third");

        Assert.Equal(3, chunks.Count);
        Assert.Equal(new[] { "first", "second", "third" }, chunks.Select(c => c.ChunkText));
    }

    [Fact]
    public async Task SplitWithChatClientAsync_TrimsDanglingSeparators()
    {
        var client = new FakeChatClient($"{Separator}alpha{Separator}{Separator}beta{Separator}");

        var chunks = await ModelChunker.SplitWithChatClientAsync(client, "alpha beta");

        Assert.Equal(new[] { "alpha", "beta" }, chunks.Select(c => c.ChunkText));
    }

    [Fact]
    public async Task SplitWithChatClientAsync_ReportsPositionsWithinOriginalText()
    {
        const string source = "first second third";
        var client = new FakeChatClient($"first{Separator}second third");

        var chunks = await ModelChunker.SplitWithChatClientAsync(client, source);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("first", chunks[0].ChunkText);
        Assert.Equal(1, chunks[0].StartPosition);
        Assert.Equal(5, chunks[0].EndPosition);
        Assert.Equal("second third", chunks[1].ChunkText);
        Assert.Equal(7, chunks[1].StartPosition);
    }

    [Fact]
    public async Task SplitWithChatClientAsync_TracksSkippedWhitespaceAndRepeatedText()
    {
        const string text = "  甲\r\n\n  甲\n乙\n  丙";
        var client = new FakeChatClient($"甲{Separator}甲\n乙{Separator}丙");

        var chunks = await ModelChunker.SplitWithChatClientAsync(client, text);

        Assert.Equal(new[] { (1, 3), (3, 3), (5, 3) }, chunks.Select(c => (c.StartLine, c.StartColumn)));
        Assert.Equal(new[] { (1, 3), (4, 1), (5, 3) }, chunks.Select(c => (c.EndLine, c.EndColumn)));
    }

    [Fact]
    public async Task SplitWithChatClientAsync_NoSeparator_FallsBackToTextSplit()
    {
        var longText = string.Join(" ", Enumerable.Repeat("word", 300));
        var client = new FakeChatClient(longText); // no separator, returns the text unchanged

        var chunks = await ModelChunker.SplitWithChatClientAsync(client, longText);

        Assert.NotEmpty(chunks);
        Assert.All(chunks, c => Assert.True(c.ChunkText.Length <= 800));
        // SplitRecursive reconstructs the original exactly with zero overlap.
        Assert.Equal(longText, string.Concat(chunks.Select(c => c.ChunkText)));
    }

    [Fact]
    public async Task SplitWithChatClientAsync_IgnoresReasoningContent()
    {
        var client = new FakeChatClient($"first{Separator}second", reasoning: "Let me think step by step...");

        var chunks = await ModelChunker.SplitWithChatClientAsync(client, "first second");

        Assert.Equal(new[] { "first", "second" }, chunks.Select(c => c.ChunkText));
        Assert.DoesNotContain(chunks.Select(c => c.ChunkText), t => t.Contains("think"));
    }

    [Fact]
    public async Task SplitWithAgentAsync_NullAgent_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => ModelChunker.SplitWithAgentAsync(null!, "text"));
    }

    private sealed class FakeChatClient : IChatClient
    {
        private readonly string _responseText;
        private readonly string? _reasoning;

        public FakeChatClient(string responseText, string? reasoning = null)
        {
            _responseText = responseText;
            _reasoning = reasoning;
        }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, _responseText)));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!string.IsNullOrEmpty(_reasoning))
            {
                yield return new ChatResponseUpdate(
                    ChatRole.Assistant,
                    new List<AIContent> { new TextReasoningContent(_reasoning) });
            }

            yield return new ChatResponseUpdate(ChatRole.Assistant, _responseText);
            await Task.CompletedTask;
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
