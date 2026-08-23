using System.Text;
using Maomi.ToMarkdown.TextSplit;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Maomi.ToMarkdown.Agent;

/// <summary>
/// Uses an LLM (via <see cref="AIAgent"/> or <see cref="IChatClient"/>) to split text into
/// semantically complete chunks (模型分片). The model re-emits the original text with a
/// separator marker inserted between chunks, then <see cref="ModelChunker"/> splits on that
/// marker and produces <see cref="TextChunk"/> instances consistent with <c>TextSplit</c>.
/// </summary>
/// <remarks>
/// The model is invoked in <b>streaming</b> mode, and only the body text is read:
/// reasoning / thinking content (e.g. <see cref="TextReasoningContent"/>) is ignored.
/// </remarks>
public static class ModelChunker
{
    /// <summary>
    /// The default separator marker the model is asked to insert between chunks.
    /// </summary>
    public const string DefaultSeparator = "<|CHUNK|>";

    /// <summary>
    /// Fallback max chunk length (passed to <see cref="TextSplittingExtensions.SplitRecursive"/>)
    /// when the model returns no separator marker.
    /// </summary>
    private const int FallbackMaxLength = 800;

    /// <summary>
    /// Splits <paramref name="text"/> into chunks using an <see cref="IChatClient"/>.
    /// </summary>
    /// <param name="chatClient">The chat client used to drive the model.</param>
    /// <param name="text">The text to split.</param>
    /// <param name="separator">The separator marker the model is asked to insert between chunks.</param>
    /// <param name="chatOptions">Optional chat options passed to the model.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A list of chunks, or an empty list when <paramref name="text"/> is null or whitespace.</returns>
    public static async Task<IReadOnlyList<TextChunk>> SplitWithChatClientAsync(
        IChatClient chatClient,
        string text,
        string separator = DefaultSeparator,
        ChatOptions? chatOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chatClient);
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<TextChunk>();
        }

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, BuildPrompt(separator)),
            new(ChatRole.User, text),
        };

        var body = new StringBuilder();
        await foreach (var update in chatClient
            .GetStreamingResponseAsync(messages, chatOptions, cancellationToken)
            .ConfigureAwait(false))
        {
            AppendBodyText(body, update.Text, update.Contents);
        }

        return BuildChunks(body.ToString(), text, separator);
    }

    /// <summary>
    /// Splits <paramref name="text"/> into chunks using an <see cref="AIAgent"/>.
    /// </summary>
    /// <param name="agent">The agent used to drive the model.</param>
    /// <param name="text">The text to split.</param>
    /// <param name="separator">The separator marker the agent is asked to insert between chunks.</param>
    /// <param name="options">Optional run options passed to the agent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A list of chunks, or an empty list when <paramref name="text"/> is null or whitespace.</returns>
    public static async Task<IReadOnlyList<TextChunk>> SplitWithAgentAsync(
        AIAgent agent,
        string text,
        string separator = DefaultSeparator,
        AgentRunOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<TextChunk>();
        }

        var body = new StringBuilder();
        await foreach (var update in agent
            .RunStreamingAsync(text, null, options, cancellationToken)
            .ConfigureAwait(false))
        {
            AppendBodyText(body, update.Text, update.Contents);
        }

        return BuildChunks(body.ToString(), text, separator);
    }

    // Only accumulates the body text, deliberately skipping reasoning/thinking content
    // (e.g. TextReasoningContent) and any non-text content such as function calls.
    private static void AppendBodyText(StringBuilder builder, string? text, IList<AIContent>? contents)
    {
        bool appended = false;
        if (contents is not null)
        {
            foreach (var content in contents)
            {
                if (content is TextContent textContent)
                {
                    builder.Append(textContent.Text);
                    appended = true;
                }
            }
        }

        if (!appended && !string.IsNullOrEmpty(text))
        {
            builder.Append(text);
        }
    }

    private static IReadOnlyList<TextChunk> BuildChunks(string modelText, string originalText, string separator)
    {
        if (string.IsNullOrEmpty(modelText))
        {
            return originalText.SplitRecursive(FallbackMaxLength);
        }

        var parts = modelText
            .Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();

        if (parts.Count <= 1)
        {
            return originalText.SplitRecursive(FallbackMaxLength);
        }

        return MapToChunks(parts, originalText, separator);
    }

    // Locates each emitted chunk within the original text so positions/line-column are meaningful.
    private static IReadOnlyList<TextChunk> MapToChunks(IReadOnlyList<string> parts, string originalText, string separator)
    {
        var result = new List<TextChunk>(parts.Count);
        int offset = 0;

        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];

            int found = originalText.IndexOf(part, offset, StringComparison.Ordinal);
            int start = found >= 0 ? found : Math.Min(offset, originalText.Length);
            int end = Math.Min(start + part.Length, originalText.Length);
            int startPos = start + 1;
            int endPos = end;

            var (startLine, startColumn) = GetLineColumn(originalText, start);
            var (endLine, endColumn) = GetLineColumn(originalText, Math.Max(start, endPos - 1));

            result.Add(new TextChunk
            {
                Text = part,
                ChunkText = part,
                OverlapText = string.Empty,
                StartPosition = startPos,
                EndPosition = endPos,
                SeparatorUsed = separator,
                ChunkIndex = i + 1,
                StartLine = startLine,
                StartColumn = startColumn,
                EndLine = endLine,
                EndColumn = endColumn,
            });

            offset = endPos;
        }

        return result;
    }

    private static (int line, int column) GetLineColumn(string text, int position)
    {
        if (position <= 0 || position > text.Length)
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

    private static string BuildPrompt(string separator) =>
        $"""
        You are a text chunking assistant. Re-emit the user's text EXACTLY as it was provided, preserving every
        character, word, markdown marker, whitespace and punctuation. Do not summarize, translate, reword or
        add any commentary.

        Split the text into consecutive chunks, where each chunk is a semantically complete and coherent unit
        (for example a section, paragraph or logical block). Between two adjacent chunks, insert the marker
        "{separator}" on its own line. The first and the last chunk must not have a leading or trailing marker.
        If the whole text is a single coherent unit, do not insert any marker.

        Only output the original text with the markers inserted. Do not wrap the result in code fences.
        """;
}
