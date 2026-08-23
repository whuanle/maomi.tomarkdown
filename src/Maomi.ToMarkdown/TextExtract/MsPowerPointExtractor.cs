using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// Microsoft PowerPoint (.pptx) 抽取器。
/// </summary>
public sealed class MsPowerPointExtractor : ITextExtractor
{
    private readonly MsPowerPointExtractorConfig _config;
    private readonly ILogger<MsPowerPointExtractor> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="MsPowerPointExtractor"/> class.
    /// </summary>
    /// <param name="config">处理配置。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    public MsPowerPointExtractor(MsPowerPointExtractorConfig? config = null, ILoggerFactory? loggerFactory = null)
    {
        _config = config ?? new MsPowerPointExtractorConfig();
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MsPowerPointExtractor>();
    }

    /// <inheritdoc />
    public bool SupportsMimeType(string mimeType)
    {
        return mimeType != null && mimeType.StartsWith(MimeTypes.MsPowerPointX, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        return ToMarkdown(stream, imageOutputDirectory: null, images: null);
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, string imagePath, IList<string> images, CancellationToken cancellationToken = default)
    {
        return ToMarkdown(stream, imagePath, images);
    }

    private Task<string> ToMarkdown(Stream stream, string? imageOutputDirectory, IList<string>? images)
    {
        _log.LogDebug("Converting MS PowerPoint file to Markdown");

        using PresentationDocument presentationDocument = PresentationDocument.Open(stream, false);
        var slides = new List<string>();

        if (presentationDocument.PresentationPart is PresentationPart presentationPart
            && presentationPart.Presentation is Presentation presentation
            && presentation.SlideIdList is SlideIdList slideIdList
            && slideIdList.Elements<SlideId>().ToList() is List<SlideId> slideIds and { Count: > 0 })
        {
            var slideNumber = 0;
            foreach (SlideId slideId in slideIds)
            {
                slideNumber++;
#pragma warning disable CA1508 // code taken from official MS docs
                if ((string?)slideId.RelationshipId is string relationshipId
                    && presentationPart.GetPartById(relationshipId) is SlidePart slidePart
                    && slidePart != null)
#pragma warning restore CA1508
                {
                    // Check if the slide is hidden and whether to skip it
                    // PowerPoint does not set the value of this property, in general, unless the slide is to be hidden
                    // - Show is null: default, slide is visible
                    // - Show is false: the slide is hidden
                    // - Show is true: the slide is visible
                    bool isVisible = slidePart.Slide?.Show ?? true;
                    if (_config.SkipHiddenSlides && !isVisible)
                    {
                        continue;
                    }

                    var slide = RenderSlide(slidePart, slideNumber, imageOutputDirectory, images);
                    if (!string.IsNullOrEmpty(slide))
                    {
                        slides.Add(slide);
                    }
                }
            }
        }

        return Task.FromResult(string.Join("\n\n", slides));
    }

    // ---------------------------------------------------------------
    //  页面渲染
    // ---------------------------------------------------------------

    private string RenderSlide(SlidePart slidePart, int slideNumber, string? imageOutputDirectory, IList<string>? images)
    {
        var markers = new Dictionary<int, int>();
        var body = new StringBuilder();
        RenderShapeTree(slidePart.Slide?.CommonSlideData?.ShapeTree, slidePart, imageOutputDirectory, images, body, markers);

        var title = GetSlideTitle(slidePart);
        var bodyText = body.ToString().Trim();

        // 幻灯片既没有文字也没有图片时跳过。
        if (bodyText.Length == 0 && string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var sb = new StringBuilder();

        if (_config.WithSlideNumber)
        {
            sb.AppendLineNix(_config.SlideNumberTemplate.Replace("{number}", $"{slideNumber}", StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            sb.AppendLineNix();
            sb.AppendLineNix("## " + title);
        }

        if (bodyText.Length > 0)
        {
            sb.AppendLineNix();
            sb.Append(bodyText);
        }

        if (_config.WithEndOfSlideMarker)
        {
            sb.AppendLineNix();
            sb.AppendLineNix(_config.EndOfSlideMarkerTemplate.Replace("{number}", $"{slideNumber}", StringComparison.OrdinalIgnoreCase));
        }

        return sb.ToString().NormalizeNewlines(true).Trim();
    }

    private void RenderShapeTree(P.ShapeTree? shapeTree, SlidePart slidePart, string? imageOutputDirectory, IList<string>? images, StringBuilder body, Dictionary<int, int> markers)
    {
        if (shapeTree is null)
        {
            return;
        }

        foreach (var element in shapeTree.Elements())
        {
            RenderElement(element, slidePart, imageOutputDirectory, images, body, markers);
        }
    }

    private void RenderElement(OpenXmlElement element, SlidePart slidePart, string? imageOutputDirectory, IList<string>? images, StringBuilder body, Dictionary<int, int> markers)
    {
        if (element is P.GroupShape group && group.Elements<P.ShapeTree>().FirstOrDefault() is P.ShapeTree innerTree)
        {
            foreach (var child in innerTree.Elements())
            {
                RenderElement(child, slidePart, imageOutputDirectory, images, body, markers);
            }

            return;
        }

        var local = new StringBuilder();

        // 标题占位符单独渲染为标题，正文中不再重复。
        var paragraphs = element.Descendants<A.Paragraph>().ToList();
        if (element is P.Shape shape && IsTitleShape(shape))
        {
            paragraphs.Clear();
        }

        if (paragraphs.Count > 0)
        {
            AppendTextBody(paragraphs, local, markers);
        }

        // 图片：抽取并生成 Markdown 图片引用。
        if (images is not null)
        {
            foreach (var blip in element.Descendants<A.Blip>())
            {
                var reference = ExtractBlipImage(blip, slidePart, imageOutputDirectory, images);
                if (reference is not null)
                {
                    if (local.Length > 0)
                    {
                        local.Append('\n');
                    }

                    local.Append(reference);
                }
            }
        }

        if (local.Length == 0)
        {
            return;
        }

        if (body.Length > 0)
        {
            body.Append('\n');
        }

        body.Append(local.ToString().Trim('\n'));
        body.Append('\n');
    }

    private void AppendTextBody(IReadOnlyList<A.Paragraph> paragraphs, StringBuilder sb, Dictionary<int, int> markers)
    {
        foreach (var paragraph in paragraphs)
        {
            var pPr = paragraph.ParagraphProperties;
            var level = Math.Max(0, pPr?.Level?.Value ?? 0);
            var hasBulletNone = pPr is { } && pPr.Elements<A.NoBullet>().Any();
            var hasBulletChar = pPr is { } && pPr.Elements<A.CharacterBullet>().Any();
            var hasBulletAuto = pPr is { } && pPr.Elements<A.AutoNumberedBullet>().Any();

            var text = RenderParagraphText(paragraph).Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (!hasBulletNone && (hasBulletChar || hasBulletAuto))
            {
                var indent = new string(' ', level * 4);
                string marker;
                if (hasBulletAuto)
                {
                    markers.TryGetValue(level, out var n);
                    markers[level] = n + 1;
                    marker = $"{n + 1}. ";
                }
                else
                {
                    marker = "- ";
                }

                sb.Append(indent).Append(marker).Append(text).Append('\n');
            }
            else
            {
                sb.Append(text).Append('\n');
            }
        }
    }

    private static string RenderParagraphText(A.Paragraph paragraph)
    {
        var sb = new StringBuilder();
        foreach (var element in paragraph.Elements())
        {
            switch (element)
            {
                case A.Run run:
                    AppendRun(run, sb);
                    break;
                case A.Break:
                    sb.Append('\n');
                    break;
                case A.TabStop:
                    sb.Append('\t');
                    break;
            }
        }

        return sb.ToString();
    }

    private static void AppendRun(A.Run run, StringBuilder sb)
    {
        var rPr = run.RunProperties;
        var bold = rPr?.Bold?.Value == true;
        var italic = rPr?.Italic?.Value == true;

        var text = string.Concat(run.Elements<A.Text>().Select(t => t.Text));
        if (text.Length == 0)
        {
            return;
        }

        var escaped = EscapeText(text);
        var wrap = (bold, italic) switch
        {
            (true, true) => "***",
            (true, false) => "**",
            (false, true) => "*",
            _ => string.Empty,
        };

        if (wrap.Length == 0)
        {
            sb.Append(escaped);
            return;
        }

        var core = escaped.Trim();
        if (core.Length == 0)
        {
            sb.Append(escaped);
            return;
        }

        var start = escaped.IndexOf(core, StringComparison.Ordinal);
        sb.Append(escaped[..start]).Append(wrap).Append(core).Append(wrap).Append(escaped[(start + core.Length)..]);
    }

    private static string? GetSlideTitle(SlidePart slidePart)
    {
        var shapeTree = slidePart.Slide?.CommonSlideData?.ShapeTree;
        if (shapeTree is null)
        {
            return null;
        }

        foreach (var shape in shapeTree.Descendants<P.Shape>())
        {
            if (!IsTitleShape(shape))
            {
                continue;
            }

            var title = CollectParagraphText(shape.Descendants<A.Paragraph>().ToList());
            if (!string.IsNullOrWhiteSpace(title))
            {
                return title.Trim();
            }
        }

        return null;
    }

    private static string CollectParagraphText(IReadOnlyList<A.Paragraph> paragraphs)
    {
        var lines = paragraphs
            .Select(p => string.Concat(p.Descendants<A.Text>().Select(t => t.Text)).Trim())
            .Where(line => line.Length > 0);
        return string.Join(" ", lines);
    }

    private static bool IsTitleShape(P.Shape shape)
    {
        var placeholder = shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape;
        var type = placeholder?.Type?.Value;
        return type == PlaceholderValues.Title || type == PlaceholderValues.CenteredTitle;
    }

    // ---------------------------------------------------------------
    //  图片抽取
    // ---------------------------------------------------------------

    private static string? ExtractBlipImage(A.Blip blip, SlidePart slidePart, string? imageOutputDirectory, IList<string>? images)
    {
        if (images is null || blip.Embed?.Value is not string relationshipId)
        {
            return null;
        }

        if (slidePart.GetPartById(relationshipId) is not ImagePart imagePart)
        {
            return null;
        }

        var outputDir = string.IsNullOrEmpty(imageOutputDirectory) ? "images" : imageOutputDirectory;
        Directory.CreateDirectory(outputDir);

        var name = Path.GetFileName(imagePart.Uri?.ToString() ?? string.Empty);
        if (string.IsNullOrEmpty(name))
        {
            name = $"{relationshipId}.png";
        }

        var target = Path.Combine(outputDir, name);
        using (var src = imagePart.GetStream())
        using (var dst = File.Create(target))
        {
            src.CopyTo(dst);
        }

        images.Add(target);

        var dirName = Path.GetFileName(outputDir.TrimEnd('\\', '/'));
        var altText = EscapeAltText(Path.GetFileNameWithoutExtension(name));
        return $"![{altText}]({dirName}/{name})";
    }

    // ---------------------------------------------------------------
    //  文本转义
    // ---------------------------------------------------------------

    private static string EscapeText(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            sb.Append(c switch
            {
                '\\' => "\\\\",
                '`' => "\\`",
                '*' => "\\*",
                '_' => "\\_",
                '[' => "\\[",
                ']' => "\\]",
                '<' => "\\<",
                '>' => "\\>",
                '|' => "\\|",
                _ => c.ToString(),
            });
        }

        return sb.ToString();
    }

    private static string EscapeAltText(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            sb.Append(c switch
            {
                '[' => "\\[",
                ']' => "\\]",
                _ => c.ToString(),
            });
        }

        return sb.ToString();
    }
}
