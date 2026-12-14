using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Maomi.ToMarkdown.TextExtract;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Maomi.ToMarkdown.Tests;

public sealed class MimeTypesDetectionTests
{
    [Theory]
    [InlineData("report.pdf", "application/pdf")]
    [InlineData("a.txt", "text/plain")]
    [InlineData("a.md", "text/markdown")]
    [InlineData("a.html", "text/html")]
    [InlineData("a.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("a.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData("a.pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation")]
    public void GetFileType_ReturnsExpected(string fileName, string expected)
    {
        var detection = new MimeTypesDetection();
        Assert.Equal(expected, detection.GetFileType(fileName));
    }

    [Fact]
    public void GetFileType_Unsupported_Throws()
    {
        var detection = new MimeTypesDetection();
        Assert.Throws<NotSupportedException>(() => detection.GetFileType("archive.zip"));
    }

    [Fact]
    public void TryGetFileType_ReturnsFalse_WhenUnsupported()
    {
        var detection = new MimeTypesDetection();
        Assert.False(detection.TryGetFileType("archive.zip", out _));
    }
}

public sealed class TextExtensionsTests
{
    [Fact]
    public void NormalizeNewlines_ConvertsCrLfAndCr_ToLf()
    {
        Assert.Equal("a\nb\nc", "a\r\nb\rc".NormalizeNewlines());
    }

    [Fact]
    public void NormalizeNewlines_Trims_WhenRequested()
    {
        Assert.Equal("a\nb", " \n a\nb \n".NormalizeNewlines(true));
    }

    [Fact]
    public void NormalizeNewlines_PreservesOtherSeparators()
    {
        Assert.Equal("a\u2028b\u0085c\n\nd", "a\u2028b\u0085c\r\r\nd".NormalizeNewlines());
        Assert.Empty(" \r\n\t ".NormalizeNewlines(true));
    }
}

public sealed class DocxToMarkdownConverterTests
{
    [Fact]
    public void ConvertToMarkdown_EscapesTextAndPreservesSpacingAroundEmphasisAndCode()
    {
        using var stream = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(stream, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new W.Document(new W.Body(new W.Paragraph(
                new W.Run(new W.Text(@"前缀\`")),
                new W.Run(new W.RunProperties(new W.Bold(), new W.Italic()), new W.Text("  [a_b]*<>|  ")),
                new W.Run(new W.RunProperties(new W.Bold()), new W.Text(" ")),
                new W.Run(new W.RunProperties(new W.RunStyle { Val = "VerbatimChar" }), new W.Text("a_b")))));
        }

        stream.Position = 0;
        Assert.Equal(@"前缀\\\`  ***\[a\_b\]\*\<\>\|***   `a_b`" + "\n", DocxToMarkdownConverter.ConvertToMarkdown(stream));
    }
}

public sealed class PlainTextExtractorTests
{
    [Fact]
    public async Task ExtractAsync_ReturnsTrimmedText()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("  hello \r\nworld  "));
        var result = await new PlainTextExtractor().ExtractAsync(stream);
        Assert.Equal("hello \r\nworld".Trim(), result);
    }
}

public sealed class HtmlExtractorTests
{
    [Fact]
    public async Task ExtractAsync_ContainsTextNodes()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("<html><body><p>Hello</p><p>World</p></body></html>"));
        var result = await new HtmlExtractor().ExtractAsync(stream);
        Assert.Contains("Hello", result);
        Assert.Contains("World", result);
    }

    [Fact]
    public async Task ExtractAsync_PreservesHeadingAndParagraphs()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(
            "<html><body><h1>Title</h1><p>Hello <b>bold</b> world</p></body></html>"));
        var result = await new HtmlExtractor().ExtractAsync(stream);
        Assert.Contains("# Title", result);
        Assert.Contains("Hello **bold** world", result);
    }

    [Fact]
    public async Task ExtractAsync_SkipsScriptAndStyle()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(
            "<html><body><script>alert(1)</script><style>p{color:red}</style><p>Visible</p></body></html>"));
        var result = await new HtmlExtractor().ExtractAsync(stream);
        Assert.DoesNotContain("alert(1)", result);
        Assert.Contains("Visible", result);
    }

    [Fact]
    public async Task ExtractAsync_ExtractsDataUriImage_WhenImageListProvided()
    {
        var dir = Path.Combine(Path.GetTempPath(), "maomi-tests", Guid.NewGuid().ToString("N"));
        var image = Convert.ToBase64String(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var html = $"<html><body><img src=\"data:image/png;base64,{image}\" alt=\"logo\"></body></html>";
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(html));
        var images = new List<string>();

        var result = await new HtmlExtractor().ExtractAsync(stream, dir, images);

        Assert.NotEmpty(images);
        Assert.True(File.Exists(images[0]));
        Assert.Contains("![logo]", result);
    }

    [Fact]
    public async Task ExtractAsync_KeepsOriginalImageReference_WithoutImages()
    {
        var html = "<html><body><img src=\"https://example.com/a.png\" alt=\"x\"></body></html>";
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(html));

        var result = await new HtmlExtractor().ExtractAsync(stream);

        Assert.Contains("![x](https://example.com/a.png)", result);
    }
}

public sealed class TextExtractionServiceTests
{
    private sealed class FakeExtractor : ITextExtractor
    {
        private readonly string _mimeType;
        private readonly string _name;

        public FakeExtractor(string mimeType, string name)
        {
            _mimeType = mimeType;
            _name = name;
        }

        public string Name => _name;

        public bool SupportsMimeType(string mimeType) => mimeType != null && mimeType.StartsWith(_mimeType, StringComparison.OrdinalIgnoreCase);

        public Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default) => Task.FromResult(_name);
    }

    [Fact]
    public async Task ExtractAsync_PicksMatchingExtractor()
    {
        var extractors = new ITextExtractor[]
        {
            new FakeExtractor("text/plain", "plain"),
            new FakeExtractor("text/markdown", "markdown"),
        };
        var service = new TextExtractionService(extractors);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("hello"));

        var result = await service.ExtractAsync(stream, "doc.md");

        Assert.Equal("markdown", result);
    }

    [Fact]
    public async Task ExtractAsync_LastMatchWins()
    {
        var extractors = new ITextExtractor[]
        {
            new FakeExtractor("text/plain", "first"),
            new FakeExtractor("text/plain", "second"),
        };
        var service = new TextExtractionService(extractors);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("hello"));

        var result = await service.ExtractAsync(stream, "doc.txt");

        Assert.Equal("second", result);
    }

    [Fact]
    public async Task ExtractAsync_UnsupportedMime_Throws()
    {
        var extractors = new ITextExtractor[] { new FakeExtractor("text/plain", "plain") };
        var service = new TextExtractionService(extractors);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("hello"));

        await Assert.ThrowsAsync<NotSupportedException>(async () => await service.ExtractAsync(stream, "doc.zip"));
    }

    [Fact]
    public async Task ExtractAsync_MissingFile_Throws()
    {
        var service = new TextExtractionService(Array.Empty<ITextExtractor>());
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await service.ExtractAsync("does-not-exist.pdf"));
    }
}

public sealed class MsExcelExtractorTests
{
    private static byte[] TinyPng => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII=");

    private static MemoryStream CreateWorkbook()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Data");
        ws.Cell(1, 1).Value = "Name";
        ws.Cell(1, 2).Value = "Age";
        ws.Cell(1, 3).Value = "City";
        ws.Cell(2, 1).Value = "Alice";
        ws.Cell(2, 2).Value = 30;
        ws.Cell(2, 3).Value = "New York";
        ws.Cell(3, 1).Value = "Bob";
        ws.Cell(3, 2).Value = 25;
        ws.Cell(3, 3).Value = "London";

        var stream = new MemoryStream();
        wb.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task ExtractAsync_RendersMarkdownTable()
    {
        var stream = CreateWorkbook();
        var result = await new MsExcelExtractor().ExtractAsync(stream);

        Assert.Contains("# Worksheet 1", result);
        Assert.Contains("| Name | Age | City |", result);
        Assert.Contains("| --- | --- | --- |", result);
        Assert.Contains("| Alice | 30 | New York |", result);
        Assert.Contains("| Bob | 25 | London |", result);
    }

    [Fact]
    public async Task ExtractAsync_ExtractsImages_WhenImageListProvided()
    {
        var dir = Path.Combine(Path.GetTempPath(), "maomi-tests", Guid.NewGuid().ToString("N"));
        var pngPath = Path.Combine(dir, "logo.png");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(pngPath, TinyPng);

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Data");
        ws.Cell(1, 1).Value = "Name";
        ws.Cell(1, 2).Value = "Age";
        ws.AddPicture(pngPath).MoveTo(ws.Cell(3, 1));
        var stream = new MemoryStream();
        wb.SaveAs(stream);
        stream.Position = 0;

        var images = new List<string>();
        var result = await new MsExcelExtractor().ExtractAsync(stream, Path.Combine(dir, "images"), images);

        Assert.Single(images);
        Assert.True(File.Exists(images[0]));
        Assert.Contains("![", result);
        Assert.Contains("images/", result);
    }
}

public sealed class MsPowerPointExtractorTests
{
    private static byte[] TinyPng => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII=");

    private static MemoryStream CreatePresentation(bool includeImage)
    {
        var stream = new MemoryStream();
        WritePptx(stream, includeImage, TinyPng);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task ExtractAsync_RendersTitleBulletsAndText()
    {
        var stream = CreatePresentation(includeImage: false);
        var result = await new MsPowerPointExtractor().ExtractAsync(stream);

        Assert.Contains("# Slide 1", result);
        Assert.Contains("## Hello PowerPoint", result);
        Assert.Contains("- First bullet", result);
        Assert.Contains("- Second bullet", result);
        Assert.Contains("Third line", result);
        Assert.Contains(@"Third line **\[a\_b\]** end", result);
    }

    [Fact]
    public async Task ExtractAsync_ExtractsImages_WhenImageListProvided()
    {
        var dir = Path.Combine(Path.GetTempPath(), "maomi-tests", Guid.NewGuid().ToString("N"));
        var stream = CreatePresentation(includeImage: true);
        var images = new List<string>();

        var result = await new MsPowerPointExtractor().ExtractAsync(stream, Path.Combine(dir, "images"), images);

        Assert.Single(images);
        Assert.True(File.Exists(images[0]));
        Assert.Contains("![", result);
        Assert.Contains("images/", result);
    }

    private static void WritePptx(Stream stream, bool includeImage, byte[] png)
    {
        const string rootRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>" +
            "</Relationships>";

        var presentation =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<p:presentation xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">" +
            "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\"/></p:sldIdLst>" +
            "</p:presentation>";

        var presentationRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide1.xml\"/>" +
            "</Relationships>";

        var imageRelationship = includeImage
            ? "<a:blip r:embed=\"rId2\"/>"
            : string.Empty;
        var imageRelPart = includeImage
            ? "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/image1.png\"/>"
            : string.Empty;

        var slide =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">" +
            "<p:cSld><p:spTree>" +
            "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>" +
            "<p:grpSpPr/>" +
            "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title 1\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr>" +
            "<p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Hello PowerPoint</a:t></a:r></a:p></p:txBody></p:sp>" +
            "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Content Placeholder 2\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"body\"/></p:nvPr></p:nvSpPr>" +
            "<p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>" +
            "<a:p><a:pPr marL=\"285750\" indent=\"285750\"><a:buChar char=\"\u2022\"/></a:pPr><a:r><a:t>First bullet</a:t></a:r></a:p>" +
            "<a:p><a:pPr marL=\"285750\" indent=\"285750\"><a:buChar char=\"\u2022\"/></a:pPr><a:r><a:t>Second bullet</a:t></a:r></a:p>" +
            "<a:p><a:r><a:t>Third line</a:t></a:r><a:r><a:rPr b=\"1\"/><a:t> [a_b] </a:t></a:r><a:r><a:t>end</a:t></a:r></a:p>" +
            "</p:txBody></p:sp>" +
            (includeImage
                ? "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Picture 1\"/><p:cNvPicPr/></p:nvPicPr>" +
                  "<p:blipFill>" + imageRelationship +
                  "<a:stretch><a:fillRect/></a:stretch></p:blipFill>" +
                  "<p:spPr><a:xfrm><a:off x=\"1000000\" y=\"2000000\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm>" +
                  "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>"
                : string.Empty) +
            "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>";

        var contentTypes =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Default Extension=\"png\" ContentType=\"image/png\"/>" +
            "<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>" +
            "<Override PartName=\"/ppt/slides/slide1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>" +
            "</Types>";

        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        void WriteEntry(string name, string content)
        {
            var entry = zip.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        WriteEntry("[Content_Types].xml", contentTypes);
        WriteEntry("_rels/.rels", rootRels);
        WriteEntry("ppt/presentation.xml", presentation);
        WriteEntry("ppt/_rels/presentation.xml.rels", presentationRels);
        WriteEntry("ppt/slides/slide1.xml", slide);
        WriteEntry("ppt/slides/_rels/slide1.xml.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + imageRelPart +
            "</Relationships>");

        if (includeImage)
        {
            var entry = zip.CreateEntry("ppt/media/image1.png");
            using var src = new MemoryStream(png);
            using var dst = entry.Open();
            src.CopyTo(dst);
        }
    }
}
