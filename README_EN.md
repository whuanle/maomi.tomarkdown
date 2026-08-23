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

Install from NuGet:

```bash
dotnet add package Maomi.ToMarkdown
```

Or add to your project file:

```xml
<ItemGroup>
  <PackageReference Include="Maomi.ToMarkdown" Version="1.0.0-alpha.1" />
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

## Running tests

```bash
dotnet test Maomi.ToMarkdown.slnx
```

## License

MIT
