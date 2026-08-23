using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;

namespace Maomi.ToMarkdown;

/// <summary>
/// Word (.docx) → Markdown 转换器。核心思路：
/// 1) 依据段落样式(<c>w:pStyle</c>)识别标题(Heading1..)、代码块(SourceCode)、正文；
/// 2) 依据编号属性(<c>w:numPr</c>)识别列表(无序/有序)，并按 <c>ilvl</c> 缩进；
/// 3) 依据字符样式 <c>VerbatimChar</c> 或等宽字体识别行内代码 <c>`...`</c>；
/// 4) 还原 <c>w:tbl</c> 为 Markdown 表格(支持合并单元格)；
/// 5) 抽取嵌入图片并落盘，输出 <c>![...](images/xxx.png)</c>；
/// 6) 还原 <c>w:hyperlink</c> 为 <c>[text](url)</c>；
/// 7) 代码块内以 <c>w:br</c> 作为换行，保留原始缩进与空行。
/// 注意：.doc 老式二进制格式不受 OpenXML 支持，需要先转存为 .docx。
/// </summary>
public static class DocxToMarkdownConverter
{
    private const string InlineCodeStyle = "VerbatimChar";

    /// <summary>把 .docx 文件转换为 Markdown 字符串。不处理图片；传入 images 时抽取图片到 imageOutputDirectory 并回填图片路径。</summary>
    public static string ConvertToMarkdown(string filePath, string? imageOutputDirectory = null, IList<string>? images = null)
    {
        using var document = WordprocessingDocument.Open(filePath, false);
        var baseDir = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? ".";
        return Convert(document, imageOutputDirectory ?? Path.Combine(baseDir, "images"), images);
    }

    /// <summary>把 .docx 流转换为 Markdown 字符串。不处理图片；传入 images 时抽取图片到 imageOutputDirectory 并回填图片路径。</summary>
    public static string ConvertToMarkdown(Stream stream, string? imageOutputDirectory = null, IList<string>? images = null)
    {
        using var document = WordprocessingDocument.Open(stream, false);
        return Convert(document, imageOutputDirectory ?? "images", images);
    }

    private static string Convert(WordprocessingDocument document, string? imageOutputDirectory, IList<string>? images)
    {
        var main = document.MainDocumentPart
            ?? throw new InvalidOperationException("The main document part is missing.");
        var body = main.Document.Body
            ?? throw new InvalidOperationException("The document body is missing.");

        var numbering = BuildNumberingMap(main);
        var decimalCounters = new Dictionary<string, int>();

        var sb = new StringBuilder();
        var codeLines = new List<string>();
        var listItems = new List<(int Level, string Marker, string Text)>();

        void FlushCode()
        {
            if (codeLines.Count == 0)
            {
                return;
            }

            sb.Append("```").Append('\n');
            foreach (var line in codeLines)
            {
                sb.Append(line).Append('\n');
            }

            sb.Append("```").Append('\n');
            codeLines.Clear();
        }

        void FlushList()
        {
            if (listItems.Count == 0)
            {
                return;
            }

            var minLevel = listItems.Min(x => x.Level);
            foreach (var item in listItems)
            {
                var indent = new string(' ', Math.Max(0, item.Level - minLevel) * 2);
                sb.Append(indent).Append(item.Marker).Append(item.Text).Append('\n');
            }

            sb.Append('\n');
            listItems.Clear();
        }

        foreach (var element in body.ChildElements)
        {
            switch (element)
            {
                case Paragraph p:
                    var styleId = GetParagraphStyle(p);
                    if (IsCodeParagraph(p))
                    {
                        FlushList();
                        codeLines.Add(RenderCodeLine(p));
                    }
                    else if (TryGetNumbering(p, out var numId, out var level))
                    {
                        FlushCode();
                        var marker = ResolveListMarker(numbering, numId, level, decimalCounters);
                        var text = RenderBody(p, main, imageOutputDirectory, images).Trim();
                        listItems.Add((level, marker, text));
                    }
                    else
                    {
                        var text = RenderBody(p, main, imageOutputDirectory, images).Trim();
                        if (text.Length == 0)
                        {
                            continue;
                        }

                        FlushCode();
                        FlushList();
                        if (IsHeading(styleId, out var headingLevel))
                        {
                            sb.Append(new string('#', headingLevel)).Append(' ').Append(text).Append('\n');
                        }
                        else
                        {
                            sb.Append(text).Append('\n');
                        }

                        sb.Append('\n');
                    }

                    break;

                case Table t:
                    FlushCode();
                    FlushList();
                    sb.Append(RenderTable(t, main, imageOutputDirectory, images)).Append('\n');
                    break;
            }
        }

        FlushCode();
        FlushList();

        var result = sb.ToString();
        return result.TrimEnd() + "\n";
    }

    // ---------------------------------------------------------------
    //  结构判定
    // ---------------------------------------------------------------

    private static string? GetParagraphStyle(Paragraph paragraph)
    {
        return paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
    }

    private static bool IsCodeParagraph(Paragraph paragraph)
    {
        var styleId = GetParagraphStyle(paragraph);
        return !string.IsNullOrEmpty(styleId)
            && styleId.StartsWith("SourceCode", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHeading(string? styleId, out int level)
    {
        level = 1;
        if (string.IsNullOrEmpty(styleId))
        {
            return false;
        }

        if (styleId == "Title")
        {
            level = 1;
            return true;
        }

        if (styleId.StartsWith("Heading", StringComparison.OrdinalIgnoreCase))
        {
            var suffix = styleId["Heading".Length..];
            level = int.TryParse(suffix, out var n) ? Math.Clamp(n, 1, 6) : 1;
            return true;
        }

        return false;
    }

    private static bool TryGetNumbering(Paragraph paragraph, out string numId, out int level)
    {
        numId = string.Empty;
        level = 0;

        var numPr = paragraph.ParagraphProperties?.NumberingProperties;
        if (numPr is null)
        {
            return false;
        }

        // 通过 OuterXml 解析 numId / ilvl，避免 SDK 属性名差异。
        var xml = numPr.OuterXml;
        var numIdMatch = System.Text.RegularExpressions.Regex.Match(xml, "<w:numId[^>]*w:val=\"(\\d+)\"");
        if (!numIdMatch.Success)
        {
            return false;
        }

        var id = numIdMatch.Groups[1].Value;
        if (id == "0")
        {
            return false;
        }

        numId = id;
        var lvlMatch = System.Text.RegularExpressions.Regex.Match(xml, "<w:ilvl[^>]*w:val=\"(\\d+)\"");
        level = lvlMatch.Success ? int.Parse(lvlMatch.Groups[1].Value) : 0;
        return true;
    }

    // ---------------------------------------------------------------
    //  编号解析：区分无序/有序列表
    // ---------------------------------------------------------------

    private sealed class NumberingMap
    {
        public Dictionary<int, int> NumToAbstract = new();
        public Dictionary<int, Dictionary<int, string>> AbstractFormats = new();
    }

    private static NumberingMap BuildNumberingMap(MainDocumentPart main)
    {
        var map = new NumberingMap();
        var numberingPart = main.Parts
            .Select(p => p.OpenXmlPart)
            .FirstOrDefault(p => p is not null
                && p.Uri?.ToString().EndsWith("/numbering.xml", StringComparison.OrdinalIgnoreCase) == true);
        if (numberingPart is null)
        {
            return map;
        }

        string xml;
        using (var stream = numberingPart.GetStream())
        using (var reader = new StreamReader(stream))
        {
            xml = reader.ReadToEnd();
        }

        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
            xml, "<w:num w:numId=\"(\\d+)\"><w:abstractNumId w:val=\"(\\d+)\" />"))
        {
            map.NumToAbstract[int.Parse(m.Groups[1].Value)] = int.Parse(m.Groups[2].Value);
        }

        foreach (System.Text.RegularExpressions.Match am in System.Text.RegularExpressions.Regex.Matches(
            xml, "<w:abstractNum w:abstractNumId=\"(\\d+)\">(.*?)</w:abstractNum>", System.Text.RegularExpressions.RegexOptions.Singleline))
        {
            var absId = int.Parse(am.Groups[1].Value);
            var formats = new Dictionary<int, string>();
            foreach (System.Text.RegularExpressions.Match lm in System.Text.RegularExpressions.Regex.Matches(
                am.Groups[2].Value, "<w:lvl w:ilvl=\"(\\d+)\">(.*?)</w:lvl>", System.Text.RegularExpressions.RegexOptions.Singleline))
            {
                var idx = int.Parse(lm.Groups[1].Value);
                var fm = System.Text.RegularExpressions.Regex.Match(lm.Groups[2].Value, "<w:numFmt w:val=\"([^\"]+)\"");
                if (fm.Success)
                {
                    formats[idx] = fm.Groups[1].Value;
                }
            }

            map.AbstractFormats[absId] = formats;
        }

        return map;
    }

    private static string ResolveListMarker(NumberingMap numbering, string numId, int level, Dictionary<string, int> counters)
    {
        var ordered = false;
        if (int.TryParse(numId, out var id)
            && numbering.NumToAbstract.TryGetValue(id, out var absId)
            && numbering.AbstractFormats.TryGetValue(absId, out var formats))
        {
            var fmt = formats.TryGetValue(level, out var f) ? f : formats.TryGetValue(0, out var f0) ? f0 : "bullet";
            ordered = !fmt.Equals("bullet", StringComparison.OrdinalIgnoreCase);
        }

        if (!ordered)
        {
            return "- ";
        }

        counters.TryGetValue(numId, out var n);
        counters[numId] = n + 1;
        return $"{n + 1}. ";
    }

    // ---------------------------------------------------------------
    //  行内正文渲染(含格式/行内代码/图片/超链接)
    // ---------------------------------------------------------------

    private static string RenderBody(Paragraph paragraph, MainDocumentPart main, string? imageOutputDirectory, IList<string>? images)
    {
        var sb = new StringBuilder();
        foreach (var child in paragraph.ChildElements)
        {
            switch (child)
            {
                case Run run:
                    AppendRun(run, main, imageOutputDirectory, images, sb);
                    break;
                case Hyperlink hyperlink:
                    AppendHyperlink(hyperlink, main, imageOutputDirectory, images, sb);
                    break;
                case SimpleField field:
                    foreach (var run in field.Elements<Run>())
                    {
                        AppendRun(run, main, imageOutputDirectory, images, sb);
                    }

                    break;
            }
        }

        return sb.ToString();
    }

    private static void AppendHyperlink(Hyperlink hyperlink, MainDocumentPart main, string? imageOutputDirectory, IList<string>? images, StringBuilder sb)
    {
        var relId = hyperlink.Id?.Value;
        var url = relId is not null
            ? main.HyperlinkRelationships.FirstOrDefault(r => r.Id == relId)?.Uri?.OriginalString ?? string.Empty
            : hyperlink.Anchor?.Value ?? string.Empty;

        var inner = new StringBuilder();
        foreach (var run in hyperlink.Elements<Run>())
        {
            AppendRun(run, main, imageOutputDirectory, images, inner);
        }

        var text = inner.ToString().Trim();
        if (text.Length == 0)
        {
            text = url;
        }

        sb.Append('[').Append(text).Append("](").Append(url).Append(')');
    }

    private static void AppendRun(Run run, MainDocumentPart main, string? imageOutputDirectory, IList<string>? images, StringBuilder sb)
    {
        var rp = run.RunProperties;
        var code = IsCodeRun(rp);
        var bold = IsOn(rp?.Bold);
        var italic = IsOn(rp?.Italic);

        var runText = new StringBuilder();
        foreach (var el in run.ChildElements)
        {
            switch (el)
            {
                case Text t:
                    runText.Append(t.Text);
                    break;
                case Break:
                    runText.Append('\n');
                    break;
                case TabChar:
                    runText.Append('\t');
                    break;
                case CarriageReturn:
                    runText.Append('\n');
                    break;
                case DocumentFormat.OpenXml.Wordprocessing.NoBreakHyphen:
                    runText.Append('-');
                    break;
                case Drawing drawing:
                    break;
            }
        }

        // 图片：独立于文本追加。
        foreach (var drawing in run.Elements<Drawing>())
        {
            var img = ExtractImage(drawing, main, imageOutputDirectory, images);
            if (img is not null)
            {
                sb.Append(img);
            }
        }

        // 可能存在 AlternateContent 里的 drawing。
        if (!run.Elements<Drawing>().Any())
        {
            foreach (var drawing in run.Descendants<Drawing>())
            {
                var img = ExtractImage(drawing, main, imageOutputDirectory, images);
                if (img is not null)
                {
                    sb.Append(img);
                }
            }
        }

        AppendFormatted(runText.ToString(), code, bold, italic, sb);
    }

    private static void AppendFormatted(string text, bool code, bool bold, bool italic, StringBuilder sb)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (code)
        {
            sb.Append(WrapInlineCode(text));
            return;
        }

        var escaped = EscapeText(text);
        var core = escaped.Trim();
        if (core.Length == 0)
        {
            sb.Append(escaped);
            return;
        }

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

        // 只包裹有实际内容的文字，前后空白保留在标记之外。
        var start = escaped.IndexOf(core, StringComparison.Ordinal);
        sb.Append(escaped[..start]).Append(wrap).Append(core).Append(wrap).Append(escaped[(start + core.Length)..]);
    }

    private static string WrapInlineCode(string text)
    {
        if (text.Contains('`'))
        {
            return "`` " + text + " ``";
        }

        return "`" + text + "`";
    }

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

    private static bool IsCodeRun(RunProperties? rp)
    {
        if (rp?.RunStyle?.Val?.Value is string styleId
            && styleId.Equals(InlineCodeStyle, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var fonts = rp?.RunFonts;
        var name = fonts?.Ascii?.Value ?? fonts?.HighAnsi?.Value ?? fonts?.ComplexScript?.Value;
        return !string.IsNullOrEmpty(name) && IsMonospaceFont(name);
    }

    private static bool IsMonospaceFont(string font)
    {
        var f = font.ToLowerInvariant();
        return f.Contains("consol") || f.Contains("courier") || f.Contains("mono") || f.Contains("source code")
            || f.Contains("menlo") || f.Contains("fira") || f.Contains("jetbrains") || f.Contains("cascadia")
            || f.Contains("sf mono") || f.Contains("lucida console");
    }

    private static bool IsOn(OnOffType? value)
    {
        if (value is null)
        {
            return false;
        }

        var v = value.Val?.ToString();
        return string.IsNullOrEmpty(v)
            || v.Equals("On", StringComparison.OrdinalIgnoreCase)
            || v.Equals("True", StringComparison.OrdinalIgnoreCase)
            || v == "1";
    }

    // ---------------------------------------------------------------
    //  代码块(段落内 <w:br> 即换行)
    // ---------------------------------------------------------------

    private static string RenderCodeLine(Paragraph paragraph)
    {
        var sb = new StringBuilder();
        foreach (var run in paragraph.Elements<Run>())
        {
            foreach (var el in run.ChildElements)
            {
                switch (el)
                {
                    case Text t:
                        sb.Append(t.Text);
                        break;
                    case Break:
                        sb.Append('\n');
                        break;
                    case TabChar:
                        sb.Append('\t');
                        break;
                    case CarriageReturn:
                        sb.Append('\n');
                        break;
                    case DocumentFormat.OpenXml.Wordprocessing.NoBreakHyphen:
                        sb.Append('-');
                        break;
                }
            }
        }

        return sb.ToString().TrimEnd('\n');
    }

    // ---------------------------------------------------------------
    //  表格
    // ---------------------------------------------------------------

    private static string RenderTable(Table table, MainDocumentPart main, string? imageOutputDirectory, IList<string>? images)
    {
        var rows = table.Elements<TableRow>().ToList();
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        var columnCount = table.Elements<TableGrid>().FirstOrDefault()?.Elements<GridColumn>().Count() ?? 0;
        if (columnCount == 0)
        {
            columnCount = rows.Max(r => r.Elements<TableCell>().Count());
        }

        var sb = new StringBuilder();
        AppendTableRow(sb, GetRowCells(rows[0], columnCount, main, imageOutputDirectory, images));

        sb.Append('|');
        for (var c = 0; c < columnCount; c++)
        {
            sb.Append(" --- |");
        }

        sb.Append('\n');

        for (var r = 1; r < rows.Count; r++)
        {
            AppendTableRow(sb, GetRowCells(rows[r], columnCount, main, imageOutputDirectory, images));
        }

        return sb.ToString().TrimEnd('\n');
    }

    private static void AppendTableRow(StringBuilder sb, IReadOnlyList<string> cells)
    {
        sb.Append("| ");
        foreach (var cell in cells)
        {
            sb.Append(cell).Append(" | ");
        }

        sb.Append('\n');
    }

    private static List<string> GetRowCells(TableRow row, int columnCount, MainDocumentPart main, string? imageOutputDirectory, IList<string>? images)
    {
        var cells = new List<string>();
        foreach (var tc in row.Elements<TableCell>())
        {
            var vm = tc.TableCellProperties?.VerticalMerge;
            if (vm?.Val?.Value is MergedCellValues merge && merge == MergedCellValues.Continue)
            {
                cells.Add(string.Empty);
                continue;
            }

            var span = Math.Max(1, tc.TableCellProperties?.GridSpan?.Val?.Value ?? 1);
            cells.Add(RenderCell(tc, main, imageOutputDirectory, images));
            for (var i = 1; i < span; i++)
            {
                cells.Add(string.Empty);
            }
        }

        while (cells.Count < columnCount)
        {
            cells.Add(string.Empty);
        }

        return cells;
    }

    private static string RenderCell(TableCell cell, MainDocumentPart main, string? imageOutputDirectory, IList<string>? images)
    {
        var sb = new StringBuilder();
        foreach (var paragraph in cell.Descendants<Paragraph>())
        {
            var text = RenderBody(paragraph, main, imageOutputDirectory, images).Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append("<br/>");
            }

            sb.Append(text);
        }

        return sb.ToString();
    }

    // ---------------------------------------------------------------
    //  图片抽取
    // ---------------------------------------------------------------

    private static string? ExtractImage(Drawing drawing, MainDocumentPart main, string? imageOutputDirectory, IList<string>? images)
    {
        // 未提供 images 时不处理图片（不抽取、不生成引用）。
        if (images is null)
        {
            return null;
        }

        var outputDir = imageOutputDirectory
            ?? throw new InvalidOperationException("imageOutputDirectory is required when extracting images.");

        var blip = drawing.Descendants<A.Blip>().FirstOrDefault();
        if (blip?.Embed?.Value is not string relId)
        {
            return null;
        }

        if (main.GetPartById(relId) is not ImagePart imagePart)
        {
            return null;
        }

        Directory.CreateDirectory(outputDir);

        var name = Path.GetFileName(imagePart.Uri.ToString());
        if (string.IsNullOrEmpty(name))
        {
            name = relId + ".png";
        }

        var target = Path.Combine(outputDir, name);
        using (var src = imagePart.GetStream())
        using (var dst = File.Create(target))
        {
            src.CopyTo(dst);
        }

        images.Add(target);

        var dirName = Path.GetFileName(outputDir.TrimEnd('\\', '/'));
        return $"![{Path.GetFileNameWithoutExtension(name)}]({dirName}/{name})";
    }
}
