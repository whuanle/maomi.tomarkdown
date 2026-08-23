using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Tokens;

namespace Maomi.ToMarkdown;

/// <summary>
/// Converts PDF to Markdown, preserving headings, code blocks, and tables by analyzing fonts and layout.
/// </summary>
public static class PdfToMarkdownConverter
{
    /// <summary>Converts a PDF file to a Markdown string. Does not process images; pass images to extract them.</summary>
    public static string ConvertToMarkdown(string pdfPath, string? imageOutputDirectory = null, IList<string>? images = null)
    {
        using var document = PdfDocument.Open(pdfPath);
        return Convert(document, imageOutputDirectory, images);
    }

    /// <summary>Converts a PDF stream to a Markdown string. Does not process images; pass images to extract them.</summary>
    public static string ConvertToMarkdown(Stream stream, string? imageOutputDirectory = null, IList<string>? images = null)
    {
        using var document = PdfDocument.Open(stream);
        return Convert(document, imageOutputDirectory, images);
    }

    /// <summary>
    /// Extracts an image from a PDF and saves it to disk, returning the file path.
    /// </summary>
    /// <param name="image">The PDF image.</param>
    /// <param name="pageNumber">The page number.</param>
    /// <param name="imageIndex">The image index.</param>
    /// <returns>The saved file path.</returns>
    public static string SaveImage(IPdfImage image, int pageNumber, int imageIndex)
    {
        return SaveImage(image, pageNumber, imageIndex, "images");
    }

    /// <summary>
    /// Extracts an image from a PDF and saves it to disk, returning the file path.
    /// </summary>
    /// <param name="image">The PDF image.</param>
    /// <param name="pageNumber">The page number.</param>
    /// <param name="imageIndex">The image index.</param>
    /// <param name="imageOutputDirectory">The directory to save the image to.</param>
    /// <returns>The saved file path.</returns>
    public static string SaveImage(IPdfImage image, int pageNumber, int imageIndex, string imageOutputDirectory)
    {
        Directory.CreateDirectory(imageOutputDirectory);

        var filename = $"page_{pageNumber}_image_{imageIndex}";

        if (image.TryGetPng(out var pngBytes))
        {
            var filepath = Path.Combine(imageOutputDirectory, filename + ".png");
            File.WriteAllBytes(filepath, pngBytes);
            return filepath;
        }

        if (image.ImageDictionary.TryGet(NameToken.Filter, out var filterToken))
        {
            var filterName = GetFilterName(filterToken);

            if (filterName == "DCTDecode" || filterName == "DCT")
            {
                var filepath = Path.Combine(imageOutputDirectory, filename + ".jpg");
                File.WriteAllBytes(filepath, image.RawBytes.ToArray());
                return filepath;
            }

            if (filterName == "JPXDecode")
            {
                var filepath = Path.Combine(imageOutputDirectory, filename + ".jp2");
                File.WriteAllBytes(filepath, image.RawBytes.ToArray());
                return filepath;
            }
        }

        if (image.TryGetBytesAsMemory(out var decodedBytes))
        {
            var filepath = Path.Combine(imageOutputDirectory, filename + ".raw");
            File.WriteAllBytes(filepath, decodedBytes.ToArray());
            return filepath;
        }

        var fallback = Path.Combine(imageOutputDirectory, filename + ".raw");
        File.WriteAllBytes(fallback, image.RawBytes.ToArray());
        return fallback;
    }

    private static string GetFilterName(IToken filterToken)
    {
        if (filterToken is NameToken nameToken)
        {
            return nameToken.Data;
        }

        if (filterToken is ArrayToken arrayToken && arrayToken.Data.Count > 0)
        {
            if (arrayToken.Data[0] is NameToken firstFilter)
            {
                return firstFilter.Data;
            }
        }

        return string.Empty;
    }

    private static string Convert(PdfDocument document, string? imageOutputDirectory, IList<string>? images)
    {
        var pages = new List<string>();
        var pageIndex = 0;
        foreach (var page in document.GetPages())
        {
            pageIndex++;
            var parts = new List<string>();

            var pageText = ConvertPage(page);
            if (pageText.Length > 0)
            {
                parts.Add(pageText);
            }

            if (images is not null)
            {
                parts.AddRange(ExtractPageImages(page, imageOutputDirectory ?? "images", images, pageIndex));
            }

            if (parts.Count > 0)
            {
                pages.Add(string.Join("\n\n", parts).Trim());
            }
        }

        return string.Join("\n\n", pages).Trim();
    }

    private static IEnumerable<string> ExtractPageImages(Page page, string imageOutputDirectory, IList<string> images, int pageNumber)
    {
        var result = new List<string>();
        var imageIndex = 0;
        foreach (var image in page.GetImages())
        {
            imageIndex++;
            var path = SaveImage(image, pageNumber, imageIndex, imageOutputDirectory);
            if (string.IsNullOrEmpty(path))
            {
                continue;
            }

            images.Add(path);
            var url = path.Replace('\\', '/');
            result.Add($"![image]({url})");
        }

        return result;
    }

    private static string ConvertPage(Page page)
    {
        var words = page.GetWords()
            .Where(w => w.Letters.Count > 0 && w.BoundingBox.Width > 0)
            .ToList();

        if (words.Count == 0)
        {
            return string.Empty;
        }

        var pageWords = words.Select(BuildWord).ToList();
        var bodySize = EstimateBodySize(pageWords);
        var lines = BuildLines(pageWords, bodySize);
        AssignHeadings(lines, bodySize);

        var parts = new List<string>();
        foreach (var block in BuildBlocks(lines, bodySize))
        {
            parts.Add(Render(block, bodySize));
        }

        return string.Join("\n\n", parts).Trim();
    }

    // ---------------------------------------------------------------
    //  Word / line / block models
    // ---------------------------------------------------------------

    private sealed class PWord
    {
        public string Text = string.Empty;
        public double Left;
        public double Right;
        public double Baseline;
        public double Size;
        public bool Mono;
        public bool Bold;
        public bool Italic;

        public bool IsCode => Mono || IsCodeFallbackFont;
        public bool IsCodeFallbackFont;
    }

    private sealed class PLine
    {
        public List<PWord> Words = new();
        public double Baseline;
        public double Left;
        public double Right;
        public double Size;
        public bool CodeLike => Words.Count > 0 && Words.All(w => w.IsCode);
        public bool Heading;
        public int Level;
        public bool BoldLine;
    }

    private sealed class PBlock
    {
        public List<PLine> Lines = new();
        public bool IsCode;
        public bool IsTable;
        public List<List<List<PWord>>>? TableRows;
        public bool IsParagraph;
    }

    // ---------------------------------------------------------------
    //  Basic classification helpers
    // ---------------------------------------------------------------

    private static bool IsMonoFont(string font)
    {
        if (string.IsNullOrEmpty(font))
        {
            return false;
        }

        var f = font.ToLowerInvariant();
        return f.Contains("mono") || f.Contains("courier") || f.Contains("console")
            || f.Contains("lucida") || f.Contains("consol") || f.Contains("menlo")
            || f.Contains("cascadia") || f.Contains("jetbrains") || f.Contains("fira code")
            || f.Contains("source code") || f.Contains("sf mono");
    }

    // Fallback CJK fonts used in code comments (e.g. SimSun/NSimSun) must not be treated as body text.
    private static bool IsFallbackFont(string font)
    {
        if (string.IsNullOrEmpty(font))
        {
            return false;
        }

        var f = font.ToLowerInvariant();
        return f.Contains("simsun") || f.Contains("nsimsun") || f.Contains("song") || f.Contains("fangsong") || f.Contains("kaiti");
    }

    private static PWord BuildWord(Word w)
    {
        var letter = w.Letters[0];
        var font = letter.FontName ?? string.Empty;
        return new PWord
        {
            Text = w.Text.Trim(),
            Left = w.BoundingBox.Left,
            Right = w.BoundingBox.Right,
            Baseline = letter.StartBaseLine.Y,
            Size = letter.PointSize,
            Mono = IsMonoFont(font),
            IsCodeFallbackFont = IsFallbackFont(font),
            Bold = font.Contains("Bold", StringComparison.OrdinalIgnoreCase),
            Italic = font.Contains("Italic", StringComparison.OrdinalIgnoreCase),
        };
    }

    private static double EstimateBodySize(List<PWord> words)
    {
        // Mode of the body (non-monospace) font size.
        var freq = new Dictionary<double, int>();
        foreach (var w in words)
        {
            if (!w.IsCode && !w.Bold)
            {
                var key = Math.Round(w.Size, 1);
                freq[key] = freq.TryGetValue(key, out var c) ? c + 1 : 1;
            }
        }

        if (freq.Count == 0)
        {
            return 9.75;
        }

        return freq.OrderByDescending(kv => kv.Value).First().Key;
    }

    private static List<PLine> BuildLines(List<PWord> words, double bodySize)
    {
        var ordered = words
            .OrderByDescending(w => w.Baseline)
            .ThenBy(w => w.Left)
            .ToList();

        var lines = new List<PLine>();
        var tolerance = Math.Max(2.5, bodySize * 0.4);

        foreach (var w in ordered)
        {
            if (lines.Count == 0 || Math.Abs(lines[^1].Baseline - w.Baseline) > tolerance)
            {
                lines.Add(new PLine { Baseline = w.Baseline, Left = w.Left, Right = w.Right, Words = { w } });
            }
            else
            {
                var line = lines[^1];
                line.Words.Add(w);
                line.Right = Math.Max(line.Right, w.Right);
                line.Left = Math.Min(line.Left, w.Left);
            }
        }

        foreach (var line in lines)
        {
            line.Size = line.Words.Max(w => w.Size);
        }

        return lines;
    }

    private static void AssignHeadings(List<PLine> lines, double bodySize)
    {
        foreach (var line in lines)
        {
            if (line.CodeLike)
            {
                continue;
            }

            var bodyFontWords = line.Words.Where(w => !w.IsCode).ToList();
            if (bodyFontWords.Count == 0)
            {
                continue;
            }

            // Only treat a line as a heading if the whole line is enlarged (avoid isolated large words).
            var minBodySize = bodyFontWords.Min(w => w.Size);
            if (minBodySize < bodySize * 1.35)
            {
                continue;
            }

            line.Heading = true;
            double ratio = line.Size / bodySize;
            line.Level = ratio >= 1.9 ? 1 : ratio >= 1.6 ? 2 : 3;
            line.BoldLine = true;
        }
    }

    // ---------------------------------------------------------------
    //  Block segmentation + rendering
    // ---------------------------------------------------------------

    private static List<PBlock> BuildBlocks(List<PLine> lines, double bodySize)
    {
        var blocks = new List<PBlock>();

        var runs = SplitByType(lines);
        foreach (var run in runs)
        {
            if (run[0].CodeLike)
            {
                // Merge adjacent code blocks to avoid malformed ``` ``` fences.
                if (blocks.Count > 0 && blocks[^1].IsCode)
                {
                    blocks[^1].Lines.AddRange(run);
                }
                else
                {
                    blocks.Add(new PBlock { Lines = run, IsCode = true });
                }
            }
            else
            {
                SegmentBodyRun(run, bodySize, blocks);
            }
        }

        // Fallback: merge any adjacent code blocks to avoid malformed ``` ``` fences.
        var merged = new List<PBlock>();
        foreach (var block in blocks)
        {
            if (block.IsCode && merged.Count > 0 && merged[^1].IsCode)
            {
                merged[^1].Lines.AddRange(block.Lines);
            }
            else
            {
                merged.Add(block);
            }
        }

        return merged;
    }

    private static List<List<PLine>> SplitByType(List<PLine> lines)
    {
        var runs = new List<List<PLine>> { new() };
        foreach (var line in lines)
        {
            var last = runs[^1];
            if (last.Count > 0 && last[0].CodeLike != line.CodeLike)
            {
                runs.Add(new List<PLine>());
            }

            runs[^1].Add(line);
        }

        return runs;
    }

    private static void SegmentBodyRun(List<PLine> lines, double bodySize, List<PBlock> blocks)
    {
        var used = new HashSet<int>();
        var tableGroup = DetectTable(lines, bodySize, out var tableIndices);
        foreach (var i in tableIndices)
        {
            used.Add(i);
        }

        var cur = new List<PLine>();
        void Flush()
        {
            if (cur.Count > 0)
            {
                blocks.Add(new PBlock { Lines = cur, IsParagraph = true });
                cur = new List<PLine>();
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];

            // Always isolate headings in their own block so they don't merge with following body text.
            if (line.Heading)
            {
                Flush();
                blocks.Add(new PBlock { Lines = { line }, IsParagraph = true });
                continue;
            }

            if (used.Contains(i))
            {
                if (tableGroup is not null && tableGroup.IsTable)
                {
                    blocks.Add(new PBlock { IsTable = true, TableRows = tableGroup.Rows });
                    i = tableGroup.LastIndex;
                    Flush();
                    continue;
                }

                continue;
            }

            if (cur.Count > 0)
            {
                var gap = cur[^1].Baseline - line.Baseline;
                var threshold = Math.Max(cur[^1].Size, line.Size) * 1.9;
                if (gap > threshold)
                {
                    Flush();
                }
            }

            cur.Add(line);
        }

        Flush();
    }

    // ---------------------------------------------------------------
    //  Table detection (column-alignment heuristic)
    // ---------------------------------------------------------------

    private sealed class TableGroup
    {
        public bool IsTable;
        public int LastIndex;
        public List<List<List<PWord>>> Rows = new();
    }

    private static bool IsTableRow(PLine line, double wordSpace)
    {
        var cells = SplitCells(line, wordSpace);
        if (cells.Count < 2)
        {
            return false;
        }

        // The first column must be a monospace identifier or a bold header to tell it apart from body text.
        var first = cells[0];
        return (first.Words.All(w => w.IsCode) && first.Words.All(w => !w.Bold))
            || (first.Words.All(w => w.Bold) && !first.Words.Any(w => w.IsCode));
    }

    private static TableGroup? DetectTable(List<PLine> lines, double bodySize, out HashSet<int> indices)
    {
        indices = new HashSet<int>();
        var wordSpace = EstimateWordSpace(lines);

        var best = new List<PLine>();
        var current = new List<PLine>();
        foreach (var line in lines)
        {
            if (line.CodeLike || line.Heading)
            {
                current = new List<PLine>();
                continue;
            }

            if (IsTableRow(line, wordSpace))
            {
                current.Add(line);
            }
            else
            {
                if (current.Count > best.Count)
                {
                    best = current;
                }

                current = new List<PLine>();
            }
        }

        if (current.Count > best.Count)
        {
            best = current;
        }

        if (best.Count < 2)
        {
            return null;
        }

        // Validate column alignment by clustering first/second column start positions.
        var colStarts = new List<double>();
        foreach (var line in best)
        {
            var cells = SplitCells(line, wordSpace);
            foreach (var c in cells.Take(2))
            {
                colStarts.Add(c.Start);
            }
        }

        var clusters = Cluster(colStarts, bodySize * 1.2);
        if (clusters.Count < 2)
        {
            return null;
        }

        // Map the best run back to the source line indices.
        int start = lines.IndexOf(best[0]);
        int end = start + best.Count - 1;
        for (var i = start; i <= end; i++)
        {
            indices.Add(i);
        }

        var rows = new List<List<List<PWord>>>();
        foreach (var line in best)
        {
            var cells = SplitCells(line, wordSpace);
            var padded = new List<PWord>[clusters.Count];
            for (var k = 0; k < padded.Length; k++)
            {
                padded[k] = new List<PWord>();
            }

            foreach (var cell in cells)
            {
                var idx = clusters.Select((c, k) => (c, k)).OrderBy(x => Math.Abs(x.c - cell.Start)).First().k;
                padded[idx].AddRange(cell.Words);
            }

            rows.Add(RebuildCells(padded));
        }

        return new TableGroup
        {
            IsTable = true,
            LastIndex = end,
            Rows = rows,
        };
    }

    private static List<List<PWord>> RebuildCells(List<PWord>[] padded)
    {
        var cells = new List<List<PWord>>();
        foreach (var p in padded)
        {
            if (p.Count > 0)
            {
                cells.Add(p);
            }
        }

        return cells;
    }

    private sealed class Cell
    {
        public double Start;
        public List<PWord> Words = new();
    }

    private static List<Cell> SplitCells(PLine line, double wordSpace)
    {
        var threshold = Math.Max(wordSpace * 2.5, 5.0);
        var cells = new List<Cell>();
        foreach (var w in line.Words.OrderBy(w => w.Left))
        {
            if (cells.Count == 0)
            {
                cells.Add(new Cell { Start = w.Left, Words = { w } });
            }
            else
            {
                var cell = cells[^1];
                if (w.Left - cell.Words.Max(x => x.Right) > threshold)
                {
                    cells.Add(new Cell { Start = w.Left, Words = { w } });
                }
                else
                {
                    cell.Words.Add(w);
                }
            }
        }

        return cells;
    }

    private static double EstimateWordSpace(List<PLine> lines)
    {
        var gaps = new List<double>();
        foreach (var line in lines)
        {
            var ordered = line.Words.OrderBy(w => w.Left).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                var gap = ordered[i].Left - ordered[i - 1].Right;
                if (gap > 0 && gap < 20)
                {
                    gaps.Add(gap);
                }
            }
        }

        if (gaps.Count == 0)
        {
            return 2.5;
        }

        gaps.Sort();
        return gaps[gaps.Count / 2];
    }

    private static List<double> Cluster(List<double> values, double tolerance)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var clusters = new List<double>();
        foreach (var v in sorted)
        {
            if (clusters.Count == 0 || v - clusters[^1] > tolerance)
            {
                clusters.Add(v);
            }
        }

        return clusters;
    }

    // ---------------------------------------------------------------
    //  Text rendering
    // ---------------------------------------------------------------

    private static string Render(PBlock block, double bodySize)
    {
        if (block.IsCode)
        {
            return RenderCodeBlock(block.Lines);
        }

        if (block.IsTable && block.TableRows is not null)
        {
            return RenderTable(block.TableRows);
        }

        return RenderParagraph(block.Lines);
    }

    private static string RenderCodeBlock(List<PLine> lines)
    {
        var sb = new StringBuilder();
        var minLeft = lines.Min(l => l.Left);
        var charWidth = EstimateCharWidth(lines);

        foreach (var line in lines)
        {
            var indent = (int)Math.Round((line.Left - minLeft) / charWidth);
            var text = JoinWords(line.Words, coalesceCjk: false);
            if (indent > 0)
            {
                sb.Append(' ', Math.Min(indent, 32));
            }

            sb.Append(text);
            sb.Append('\n');
        }

        return "```\n" + sb.ToString().TrimEnd('\n') + "\n```";
    }

    private static double EstimateCharWidth(List<PLine> lines)
    {
        var widths = new List<double>();
        foreach (var line in lines)
        {
            foreach (var w in line.Words)
            {
                if (w.Mono && w.Text.Length > 0)
                {
                    widths.Add((w.Right - w.Left) / w.Text.Trim().Length);
                }
            }
        }

        if (widths.Count == 0)
        {
            return Math.Max(4, lines.Max(l => l.Size) * 0.6);
        }

        widths.Sort();
        var med = widths[widths.Count / 2];
        return med > 0 ? med : Math.Max(4, lines.Max(l => l.Size) * 0.6);
    }

    private static string RenderTable(List<List<List<PWord>>> rows)
    {
        var sb = new StringBuilder();

        var first = rows[0];
        sb.Append("| ");
        for (var c = 0; c < first.Count; c++)
        {
            sb.Append(JoinWords(first[c], coalesceCjk: true))
              .Append(" | ");
        }

        sb.AppendLine();

        sb.Append("|");
        for (var c = 0; c < first.Count; c++)
        {
            sb.Append(" --- |");
        }

        sb.AppendLine();

        for (var r = 1; r < rows.Count; r++)
        {
            sb.Append("| ");
            for (var c = 0; c < first.Count; c++)
            {
                var text = c < rows[r].Count ? JoinWords(rows[r][c], coalesceCjk: true) : string.Empty;
                sb.Append(text).Append(" | ");
            }

            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    private static string RenderParagraph(List<PLine> lines)
    {
        // Heading
        if (lines.Count == 1 && lines[0].Heading)
        {
            var text = JoinWords(lines[0].Words, coalesceCjk: true);
            return new string('#', lines[0].Level) + " " + text;
        }

        if (lines.Count == 1 && TryRenderList(lines[0], out var listText))
        {
            return listText;
        }

        var flattened = new List<PWord>();
        foreach (var line in lines)
        {
            flattened.AddRange(line.Words.OrderBy(w => w.Left));
        }

        var sb = new StringBuilder();
        for (var i = 0; i < flattened.Count; i++)
        {
            if (i > 0)
            {
                var prev = flattened[i - 1].Text;
                var next = flattened[i].Text;
                if (NeedsSpace(prev, next))
                {
                    sb.Append(' ');
                }
            }

            sb.Append(FormatWord(flattened[i]));
        }

        return sb.ToString().Trim();
    }

    private static bool TryRenderList(PLine line, out string text)
    {
        text = string.Empty;
        var words = line.Words.OrderBy(w => w.Left).ToList();
        if (words.Count == 0)
        {
            return false;
        }

        var firstText = words[0].Text;
        char bullet = '\0';
        if (firstText.Length == 1 && IsBullet(firstText[0]))
        {
            bullet = firstText[0];
        }
        else if (firstText.Length >= 2 && int.TryParse(firstText.AsSpan(0, firstText.Length - 1), out _)
            && (firstText[^1] == '.' || firstText[^1] == ')'))
        {
            bullet = words[0].Text[0];
            // Numbered list: keep the prefix
            text = $"{firstText} {JoinWords(words.Skip(1).ToList(), coalesceCjk: true)}";
            return true;
        }

        if (bullet != '\0')
        {
            text = $"- {JoinWords(words.Skip(1).ToList(), coalesceCjk: true)}";
            return true;
        }

        return false;
    }

    private static bool IsBullet(char ch)
    {
        return ch is '•' or '·' or '▪' or '◦' or '-' or '*';
    }

    private static string JoinWords(List<PWord> words, bool coalesceCjk)
    {
        var pieces = words.Select(w => w.Text).Where(t => t.Length > 0).ToList();
        if (pieces.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder(pieces[0]);
        for (var i = 1; i < pieces.Count; i++)
        {
            if (coalesceCjk && !NeedsSpace(pieces[i - 1], pieces[i]))
            {
                continue;
            }

            sb.Append(' ').Append(pieces[i]);
        }

        return sb.ToString();
    }

    private static bool NeedsSpace(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            return true;
        }

        var l = left[^1];
        var r = right[0];
        return !(IsCjkChar(l) && IsCjkChar(r));
    }

    private static bool IsCjkChar(char c)
    {
        return (c >= 0x4E00 && c <= 0x9FFF)
            || (c >= 0x3400 && c <= 0x4DBF)
            || (c >= 0xF900 && c <= 0xFAFF)
            || (c >= 0x3000 && c <= 0x303F || c >= 0xFF00 && c <= 0xFFEF)
            || c is '\u2014' or '\u2018' or '\u2019' or '\u201C' or '\u201D' or '\u3001';
    }

    private static string FormatWord(PWord w)
    {
        if (w.Text.Length == 0)
        {
            return string.Empty;
        }

        // Inline code
        if (w.Mono && !w.Bold && !w.Italic)
        {
            return "`" + w.Text + "`";
        }

        var prefix = w.Bold && w.Italic ? "***" : w.Bold ? "**" : w.Italic ? "*" : string.Empty;
        if (prefix.Length == 0)
        {
            return w.Text;
        }

        if (w.Text[0] == '`' || w.Text[^1] == '`')
        {
            return w.Text;
        }

        return prefix + w.Text + prefix;
    }
}
