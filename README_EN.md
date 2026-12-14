# Maomi.ToMarkdown

> Cats are animals with a mind of their own.

English | [简体中文](./README.md)

**Maomi.ToMarkdown** is a self-maintained .NET library that converts files into structured Markdown. It extracts common office documents into well-formed Markdown text, useful for document tidying, building corpora quickly, feeding into large language models, and more.

Unlike typical plain text extractors that dump every character, Maomi.ToMarkdown strives to preserve the **semantic structure** of the document: headings, code blocks, lists, tables, inline code, hyperlinks, and image references.

## Features

- Supports **PDF, Word (.docx), Excel (.xlsx), PowerPoint (.pptx), HTML, Markdown, plain text, and JSON**.
- Automatically picks the right extractor based on the **MIME type** (detected from the file extension).
- Built around the `ITextExtractor` abstraction with dependency injection for easy registration, extension, and replacement.
- Can extract **embedded images**: writes them to disk and rewrites references to local relative paths (`![...](images/xxx.png)`).
- **Text splitting (TextSplit)**: cuts long text into RAG-ready chunks using multiple granularities (recursive, fixed size, sentence, paragraph, Markdown-aware) with configurable overlap.
- Optimized for CJK text: auto-inserts spaces between Chinese and Latin words, and distinguishes CJK fonts from code blocks.

## Conversion quality per format

| Format | What it reconstructs |
|--------|----------------------|
| PDF | Headings, code blocks, lists, tables, inline code via font-size & layout analysis |
| Word (.docx) | Headings, ordered/unordered lists, code blocks, inline code, tables (incl. merged cells), hyperlinks, images |
| Excel (.xlsx) | Each worksheet as a Markdown table, plus images |
| PowerPoint (.pptx) | Titles, bullet lists, body text, images; can skip hidden slides |
| HTML | Semantic Markdown; supports data URI / http(s) / local image extraction |
| Markdown / plain text / JSON | Passed through as-is |

## Installation

The core library, `Maomi.ToMarkdown.Token`, and `Maomi.ToMarkdown.Agent` target **.NET 8, 9, 10, and 11**. File conversion and rule-based splitting run locally without a model. Use the .NET 11 SDK to build the solution or run the Agent sample.

Install from NuGet:

```bash
dotnet add package Maomi.ToMarkdown --version 1.0.0-alpha.3
```

Or add to your project file:

```xml
<ItemGroup>
  <PackageReference Include="Maomi.ToMarkdown" Version="1.0.0-alpha.3" />
</ItemGroup>
```

To work with the source locally, clone and reference the project:

```bash
git clone https://github.com/whuanle/maomi.tomarkdown.git
```

```xml
<ItemGroup>
  <ProjectReference Include="path/to/maomi.tomarkdown/src/Maomi.ToMarkdown/Maomi.ToMarkdown.csproj" />
</ItemGroup>
```

## Usage

### Option 1: Dependency injection + TextExtractionService (recommended)

Register the services (e.g. in `Program.cs`):

```csharp
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddTextExtraction();          // registers all default extractors
var provider = services.BuildServiceProvider();

var service = provider.GetRequiredService<TextExtractionService>();
```

Then extract a file or a stream:

```csharp
// 1) Extract from a file path (MIME type is detected from the extension)
string markdown = await service.ExtractAsync(@"C:\docs\report.pdf");

// 2) Extract from a stream (pass the file name explicitly)
await using var stream = File.OpenRead(@"C:\docs\report.docx");
string markdown2 = await service.ExtractAsync(stream, "report.docx");
```

> `AddTextExtraction()` registers `TextExtractionService` plus all default `ITextExtractor` implementations at once.

### Option 2: Use TextExtractorFactory

Create an extractor directly from a MIME type or file name, without a container:

```csharp
using Maomi.ToMarkdown.TextExtract;

// By MIME type
ITextExtractor extractor = TextExtractorFactory.Create("application/pdf");

// Or by file name
ITextExtractor extractor2 = TextExtractorFactory.CreateByFileName(@"C:\docs\report.docx");

string markdown = await extractor.ExtractAsync(stream);
```

> A `NotSupportedException` is thrown when no extractor matches.

### Option 3: Call the converters directly

For fine-grained control over a specific format, or when you need to extract images, use the ready-made converters:

```csharp
using Maomi.ToMarkdown;

// Word (.docx) -> Markdown
string md = DocxToMarkdownConverter.ConvertToMarkdown(@"C:\docs\report.docx");

// PDF -> Markdown
string md2 = PdfToMarkdownConverter.ConvertToMarkdown(@"C:\docs\report.pdf");
```

Extract images (saved into an `images` directory, paths appended to a list):

```csharp
var images = new List<string>();
string md = DocxToMarkdownConverter.ConvertToMarkdown(@"C:\docs\report.docx", "images", images);
// 'images' now holds the full path of every extracted image
```

## Supported MIME types

| Extension | MIME type | Extractor |
|-----------|-----------|-----------|
| `.txt` | `text/plain` | `PlainTextExtractor` |
| `.json` | `application/json` | `PlainTextExtractor` |
| `.md` / `.markdown` | `text/markdown` | `MarkdownExtractor` |
| `.html` / `.htm` | `text/html` | `HtmlExtractor` |
| `.pdf` | `application/pdf` | `PdfExtractor` |
| `.docx` | `application/vnd.openxmlformats-officedocument.wordprocessingml.document` | `MsWordExtractor` |
| `.xlsx` | `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` | `MsExcelExtractor` |
| `.pptx` | `application/vnd.openxmlformats-officedocument.presentationml.presentation` | `MsPowerPointExtractor` |

> Note: the legacy binary `.doc` format is not supported by OpenXML; convert it to `.docx` first.

## Custom extractors

Implement `ITextExtractor` to support new file types:

```csharp
public interface ITextExtractor
{
    bool SupportsMimeType(string mimeType);

    Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default);

    // Optional: override this to support image extraction
    Task<string> ExtractAsync(Stream stream, string imagePath, IList<string> images, CancellationToken cancellationToken = default);
}
```

Register it with DI:

```csharp
services.AddSingleton<ITextExtractor, MyCustomExtractor>();
```

> When multiple extractors support the same MIME type, `TextExtractionService` uses **the last match wins** rule, so a custom extractor overrides the default behavior.

## Text splitting (TextSplit)

Cuts long text into smaller pieces for building corpora or feeding into RAG / LLMs. The splitting module is a set of **stateless static extension methods** that operate on `string` and return `IReadOnlyList<TextChunk>`.

### Splitting methods

| Method | Description | Default overlap unit |
|--------|-------------|----------------------|
| `SplitRecursive(text, chunkSize, ...)` | General recursive splitting: paragraph → sentence → word → character fallback; best semantics | `Character` |
| `SplitFixedSize(text, chunkSize, ...)` | Ignores semantics, splits by a fixed character count | `Character` |
| `SplitBySentence(text, chunkSize, ...)` | Splits as long as possible at sentence boundaries | `Sentence` |
| `SplitByParagraph(text, chunkSize, ...)` | Splits as long as possible at paragraph (blank line) boundaries | `Paragraph` |
| `SplitByMarkdown(text, chunkSize, ...)` | Protects fenced code blocks, prioritizes splitting at heading / list / table structure boundaries | `Character` |

### TextChunk

Each chunk carries the following metadata:

| Field | Meaning |
|-------|---------|
| `Text` | Full chunk text including overlap |
| `ChunkText` | Original chunk text with overlap removed |
| `OverlapText` | Text overlapped in from the previous chunk (empty for the first chunk) |
| `ChunkIndex` | 1-based index |
| `StartPosition` / `EndPosition` | 1-based character start/end positions in the original text |
| `SeparatorUsed` | Separator used to cut out this chunk |
| `StartLine` / `StartColumn` / `EndLine` / `EndColumn` | 1-based line/column coordinates in the original text |

### Overlap

The overlap unit is specified by `OverlapUnit`: `Character` (fixed character count, vocabulary-safe), `Sentence` (overlap N sentences), `Paragraph` (overlap N paragraphs). `chunkOverlap` defaults to `0` meaning no overlap.

```csharp
using Maomi.ToMarkdown.TextSplit;

string text = ...; // long text (e.g. Markdown extracted from a file)

// General recursive splitting, max 500 characters per chunk with 80 characters of overlap
var chunks = text.SplitRecursive(500, 80);

// Paragraph splitting, overlapping by one paragraph
var paragraphChunks = text.SplitByParagraph(1000, 1, OverlapUnit.Paragraph);

// Markdown-aware splitting, protecting code blocks
var mdChunks = text.SplitByMarkdown(600, 60);

foreach (var chunk in chunks)
{
    Console.WriteLine($"[{chunk.ChunkIndex}] {chunk.Text}");
}
```

> An `ArgumentException` is thrown when `chunkSize <= 0` or `chunkOverlap < 0`; empty text returns an empty list.

### Counting by characters / tokens (optional)

The unit of `chunkSize` is determined by `ITextSizeCounter`, defaulting to the dependency-free `CharacterSizeCounter` (by character count). To split by **tokens**, add the optional **Maomi.ToMarkdown.Token** package; it provides `TiktokenSizeCounter` built on [SharpToken](https://www.nuget.org/packages/SharpToken) (tiktoken-compatible):

```bash
dotnet add package Maomi.ToMarkdown.Token --version 1.0.0-alpha.3
```

```csharp
using Maomi.ToMarkdown.TextSplit;
using Maomi.ToMarkdown.Token;

// Specify the encoding via an enum (recommended)
var counter = new TiktokenSizeCounter(TiktokenEncoding.O200kBase);

// Or map automatically by model name
var counter2 = new TiktokenSizeCounter("gpt-4o");

// Every method has an optional ITextSizeCounter parameter at the end; pass one to replace the default counting
var chunks = text.SplitRecursive(500, 80, sizeCounter: counter);

foreach (var chunk in chunks)
{
    Console.WriteLine($"[{chunk.ChunkIndex}] {counter.Count(chunk.ChunkText)} tokens");
}
```

> Without referencing `Maomi.ToMarkdown.Token`, the main library counts by **characters** with no extra dependencies. You can also implement your own `ITextSizeCounter` to plug in any counting strategy.

## Model chunking (Maomi.ToMarkdown.Agent)

> Separate NuGet package: **Maomi.ToMarkdown.Agent**. On top of text splitting, it uses a large model to cut long text into **semantically complete** chunks. The model converses in **streaming** mode and only reads the **body** text, ignoring reasoning / thinking content (`TextReasoningContent`).

### Installation

```bash
dotnet add package Maomi.ToMarkdown.Agent --version 1.0.0-alpha.3
```

```xml
<ItemGroup>
  <PackageReference Include="Maomi.ToMarkdown.Agent" Version="1.0.0-alpha.3" />
</ItemGroup>
```

> This package transitively depends on `Maomi.ToMarkdown` (which provides the `TextChunk` chunking model).

### Usage

`ModelChunker` provides two static methods, based on `Microsoft.Extensions.AI.IChatClient` and `Microsoft.Agents.AI.AIAgent`. Both ask the model to insert a separator (default `<|CHUNK|>`) between **semantically complete chunks**, then split at the separators and map to `TextChunk`; if the model returns no separator, it falls back to `text.SplitRecursive(...)`.

#### Based on IChatClient

```csharp
using Maomi.ToMarkdown.Agent;
using Maomi.ToMarkdown.TextSplit;
using Microsoft.Extensions.AI;

IChatClient client = ...; // your model client, e.g. OpenAI / Ollama / Azure
string text = ...;        // long text (e.g. Markdown extracted from a file)

// Streaming chunking with the default separator "<|CHUNK|>"
IReadOnlyList<TextChunk> chunks = await ModelChunker.SplitWithChatClientAsync(client, text);

// Custom separator and ChatOptions
var options = new ChatOptions { Temperature = 0 };
var myChunks = await ModelChunker.SplitWithChatClientAsync(client, text, "<|CHUNK|>", options);

foreach (var chunk in chunks)
{
    Console.WriteLine($"[{chunk.ChunkIndex}] {chunk.Text}");
}
```

#### Based on AIAgent

```csharp
using Maomi.ToMarkdown.Agent;
using Microsoft.Agents.AI;

AIAgent agent = ...; // any Microsoft Agent Framework Agent (e.g. ChatClientAgent)

IReadOnlyList<TextChunk> chunks = await ModelChunker.SplitWithAgentAsync(agent, text);
```

### Notes

- The default separator `<|CHUNK|>` can be replaced via the second parameter; the separator must not appear in the original text to avoid accidental splits.
- It uses `IChatClient.GetStreamingResponseAsync` and `AIAgent.RunStreamingAsync` in **streaming** mode; only body text (`TextContent`) is read, while reasoning/thinking (`TextReasoningContent`) and other non-body content are ignored.
- It returns `IReadOnlyList<TextChunk>`, consistent with the `TextSplit` chunking model; `ChunkIndex` starts at 1 and positions / line-column coordinates are based on the original text.
- Empty or all-whitespace text returns an empty list; when the model returns no separator it automatically falls back to `SplitRecursive`.
- In `Microsoft.Agents.AI.Abstractions` 1.19.0, the Agent base class type is `Microsoft.Agents.AI.AIAgent`.

## Project structure

```text
Maomi.ToMarkdown.slnx
Directory.Packages.props        # centralized package versions
src/Maomi.ToMarkdown/
    ITextExtractor.cs           # extractor abstraction
    TextExtractionService.cs    # orchestrates extraction by MIME type
    TextExtractionExtensions.cs # AddTextExtraction() DI extension
    MimeTypes.cs                # MIME type constants
    MimeTypesDetection.cs       # extension -> MIME type
    Converters/
        DocxToMarkdownConverter.cs
        PdfToMarkdownConverter.cs
    TextExtract/
        PlainTextExtractor.cs
        MarkdownExtractor.cs
        HtmlExtractor.cs
        PdfExtractor.cs
        MsWordExtractor.cs
        MsExcelExtractor.cs
        MsExcelExtractorConfig.cs
        MsPowerPointExtractor.cs
        MsPowerPointExtractorConfig.cs
        TextExtractorFactory.cs
        StringExtensions.cs
        StringBuilderExtensions.cs
    TextSplit/
        TextChunk.cs                # chunking result model
        OverlapUnit.cs              # overlap unit
        ITextSizeCounter.cs         # size counter abstraction
        CharacterSizeCounter.cs     # default: by character count (zero dependencies)
        TextSplittingExtensions.cs  # splitting extension methods (recursive engine + 5 methods)
        MarkdownSplitter.cs         # Markdown-aware splitting
src/Maomi.ToMarkdown.Token/
    TiktokenSizeCounter.cs          # token counting (based on SharpToken)
src/Maomi.ToMarkdown.Agent/
    ModelChunker.cs                 # model-based semantic chunking (Agent / IChatClient)
tests/Maomi.ToMarkdown.Tests/    # xunit unit tests
```

## Dependencies

| Package | Purpose |
|---------|---------|
| [PdfPig](https://www.nuget.org/packages/PdfPig) | PDF content parsing |
| [DocumentFormat.OpenXml](https://www.nuget.org/packages/DocumentFormat.OpenXml) | Word / PowerPoint parsing |
| [ClosedXML](https://www.nuget.org/packages/ClosedXML) | Excel parsing |
| [ReverseMarkdown](https://www.nuget.org/packages/ReverseMarkdown) | HTML to Markdown |
| Microsoft.Extensions.DependencyInjection.Abstractions / Logging.Abstractions | DI and logging abstractions |
| Microsoft.Agents.AI.Abstractions / Microsoft.Extensions.AI.Abstractions | Model chunking abstractions for `Maomi.ToMarkdown.Agent` (Agent / IChatClient) |
| [SharpToken](https://www.nuget.org/packages/SharpToken) | Token counting for `Maomi.ToMarkdown.Token` (tiktoken-compatible, optional) |

## Running tests

The full suite uses the .NET 8, 9, 10, and 11 runtimes. To test only .NET 11, use the second command.

```bash
dotnet test Maomi.ToMarkdown.slnx
dotnet test tests/Maomi.ToMarkdown.Tests -f net11.0
```

## License

MIT
