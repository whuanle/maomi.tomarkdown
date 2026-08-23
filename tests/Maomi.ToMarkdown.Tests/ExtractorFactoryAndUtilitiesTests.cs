using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Maomi.ToMarkdown.TextExtract;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown.Tests;

public sealed class MimeTypesConstantsTests
{
    [Fact]
    public void Constants_HaveExpectedValues()
    {
        Assert.Equal("text/plain", MimeTypes.PlainText);
        Assert.Equal("text/markdown", MimeTypes.MarkDown);
        Assert.Equal("text/html", MimeTypes.Html);
        Assert.Equal("application/json", MimeTypes.Json);
        Assert.Equal("application/pdf", MimeTypes.Pdf);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", MimeTypes.MsWordX);
        Assert.Equal("application/vnd.openxmlformats-officedocument.presentationml.presentation", MimeTypes.MsPowerPointX);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", MimeTypes.MsExcelX);
    }
}

public sealed class TextExtractorFactoryTests
{
    [Theory]
    [InlineData("text/plain", typeof(PlainTextExtractor))]
    [InlineData("text/markdown", typeof(MarkdownExtractor))]
    [InlineData("text/html", typeof(HtmlExtractor))]
    [InlineData("application/pdf", typeof(PdfExtractor))]
    [InlineData("application/vnd.openxmlformats-officedocument.wordprocessingml.document", typeof(MsWordExtractor))]
    [InlineData("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", typeof(MsExcelExtractor))]
    [InlineData("application/vnd.openxmlformats-officedocument.presentationml.presentation", typeof(MsPowerPointExtractor))]
    public void Create_ByMimeType_ReturnsExpectedExtractor(string mimeType, Type expected)
    {
        var extractor = TextExtractorFactory.Create(mimeType);
        Assert.IsType(expected, extractor);
    }

    [Theory]
    [InlineData("a.txt", typeof(PlainTextExtractor))]
    [InlineData("a.md", typeof(MarkdownExtractor))]
    [InlineData("a.html", typeof(HtmlExtractor))]
    [InlineData("a.pdf", typeof(PdfExtractor))]
    [InlineData("a.docx", typeof(MsWordExtractor))]
    [InlineData("a.xlsx", typeof(MsExcelExtractor))]
    [InlineData("a.pptx", typeof(MsPowerPointExtractor))]
    public void CreateByFileName_ReturnsExpectedExtractor(string fileName, Type expected)
    {
        var extractor = TextExtractorFactory.CreateByFileName(fileName);
        Assert.IsType(expected, extractor);
    }

    [Fact]
    public void Create_EmptyMimeType_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => TextExtractorFactory.Create(""));
        Assert.Equal("mimeType", ex.ParamName);
    }

    [Fact]
    public void Create_UnknownMimeType_Throws()
    {
        Assert.Throws<NotSupportedException>(() => TextExtractorFactory.Create("application/x-unknown"));
    }

    [Fact]
    public void CreateByFileName_Empty_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => TextExtractorFactory.CreateByFileName("  "));
        Assert.Equal("fileName", ex.ParamName);
    }

    [Fact]
    public void CreateByFileName_UnsupportedExtension_Throws()
    {
        Assert.Throws<NotSupportedException>(() => TextExtractorFactory.CreateByFileName("archive.zip"));
    }

    [Fact]
    public void CreateByFileName_IgnoresDirectoryPart()
    {
        var extractor = TextExtractorFactory.CreateByFileName(@"C:\docs\report.docx");
        Assert.IsType<MsWordExtractor>(extractor);
    }

    [Fact]
    public void DefaultExtractorTypes_ContainsAllDefaults()
    {
        var types = TextExtractorFactory.DefaultExtractorTypes;
        Assert.Equal(7, types.Count);
        Assert.Equal("PlainTextExtractor", types[0].Name);
        Assert.Equal("MsPowerPointExtractor", types[6].Name);
    }
}

public sealed class MarkdownExtractorTests
{
    [Fact]
    public void SupportsMimeType_Markdown_True()
    {
        var extractor = new MarkdownExtractor();
        Assert.True(extractor.SupportsMimeType(MimeTypes.MarkDown));
        Assert.True(extractor.SupportsMimeType("text/markdown; charset=utf-8"));
        Assert.True(extractor.SupportsMimeType("TEXT/MARKDOWN"));
    }

    [Fact]
    public void SupportsMimeType_Other_False()
    {
        var extractor = new MarkdownExtractor();
        Assert.False(extractor.SupportsMimeType("text/plain"));
        Assert.False(extractor.SupportsMimeType(null!));
    }

    [Fact]
    public async Task ExtractAsync_ReturnsTrimmedContent()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("  # Title  \n\nSome body.  "));
        var result = await new MarkdownExtractor().ExtractAsync(stream);
        Assert.Equal("# Title  \n\nSome body.", result);
    }

    [Fact]
    public async Task ExtractAsync_WithNullLoggerFactory_Succeeds()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("hello"));
        var extractor = new MarkdownExtractor(NullLoggerFactory.Instance);
        Assert.Equal("hello", await extractor.ExtractAsync(stream));
    }
}

public sealed class StringBuilderExtensionsTests
{
    [Fact]
    public void AppendLineNix_AppendsNewline()
    {
        var sb = new StringBuilder();
        sb.AppendLineNix();
        Assert.Equal("\n", sb.ToString());
    }

    [Fact]
    public void AppendLineNix_WithValue_AppendsValueAndNewline()
    {
        var sb = new StringBuilder();
        sb.AppendLineNix("  value");
        Assert.Equal("  value\n", sb.ToString());
    }

    [Fact]
    public void AppendLineNix_SequentialCalls_KeepOriginalSpacing()
    {
        var sb = new StringBuilder();
        sb.AppendLineNix("a");
        sb.AppendLineNix("b");
        Assert.Equal("a\nb\n", sb.ToString());
    }
}

public sealed class TextExtractionServiceIntegrationTests
{
    private static string GetTempFile(string name, string content)
    {
        var path = Path.Combine(Path.GetTempPath(), "maomi-tests", Guid.NewGuid().ToString("N"), name);
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task ExtractAsync_ByFullPath_ReadsFileContent()
    {
        var path = GetTempFile("doc.md", "# Hello\n\nworld");
        var service = new TextExtractionService(new ITextExtractor[] { new MarkdownExtractor() });
        var result = await service.ExtractAsync(path);
        Assert.Equal("# Hello\n\nworld", result);
        File.Delete(path);
    }

    [Fact]
    public async Task ExtractAsync_WithMarkdownExtension_PicksMarkdownExtractor()
    {
        var path = GetTempFile("doc.md", "content");
        var service = new TextExtractionService(new ITextExtractor[]
        {
            new PlainTextExtractor(),
            new MarkdownExtractor(),
        });
        var result = await service.ExtractAsync(path);
        Assert.Equal("content", result);
        File.Delete(path);
    }
}

public sealed class AddTextExtractionExtensionTests
{
    [Fact]
    public void AddTextExtraction_RegistersServiceAndAllDefaultExtractors()
    {
        var services = new ServiceCollection();
        services.AddTextExtraction();

        using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<TextExtractionService>();
        Assert.NotNull(service);

        var extractors = provider.GetServices<ITextExtractor>();
        Assert.Equal(TextExtractorFactory.DefaultExtractorTypes.Count, System.Linq.Enumerable.Count(extractors));
    }

    [Fact]
    public async Task AddTextExtraction_ResolvesAndExtractsFromStream()
    {
        var services = new ServiceCollection();
        services.AddTextExtraction();
        using var provider = services.BuildServiceProvider();

        var service = provider.GetRequiredService<TextExtractionService>();
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("  plain text  "));
        var result = await service.ExtractAsync(stream, "notes.txt");

        Assert.Equal("plain text", result);
    }
}
