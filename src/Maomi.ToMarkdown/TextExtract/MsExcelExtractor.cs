using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// Microsoft Excel (.xlsx) 抽取器。
/// </summary>
public sealed class MsExcelExtractor : ITextExtractor
{
    private readonly MsExcelExtractorConfig _config;
    private readonly ILogger<MsExcelExtractor> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="MsExcelExtractor"/> class.
    /// </summary>
    /// <param name="config">处理配置。</param>
    /// <param name="loggerFactory">日志工厂。</param>
    public MsExcelExtractor(MsExcelExtractorConfig? config = null, ILoggerFactory? loggerFactory = null)
    {
        _config = config ?? new MsExcelExtractorConfig();
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<MsExcelExtractor>();
    }

    /// <inheritdoc />
    public bool SupportsMimeType(string mimeType)
    {
        return mimeType != null && mimeType.StartsWith(MimeTypes.MsExcelX, StringComparison.OrdinalIgnoreCase);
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
        _log.LogDebug("Converting MS Excel file to Markdown");

        var worksheets = new List<string>();
        using var workbook = new XLWorkbook(stream);

        var worksheetNumber = 0;
        foreach (var worksheet in workbook.Worksheets)
        {
            worksheetNumber++;
            var blocks = new List<string>();

            if (_config.WithWorksheetNumber)
            {
                blocks.Add(_config.WorksheetNumberTemplate.Replace("{number}", $"{worksheetNumber}", StringComparison.OrdinalIgnoreCase).Trim());
            }

            var range = worksheet.RangeUsed();
            if (range is not null)
            {
                var rows = range.RowsUsed().ToList();
                if (rows.Count > 0)
                {
                    var firstColumn = range.FirstColumn().ColumnNumber();
                    var lastColumn = range.LastColumn().ColumnNumber();
                    var columnCount = Math.Max(1, lastColumn - firstColumn + 1);

                    var table = RenderTable(rows, firstColumn, columnCount).Trim();
                    if (table.Length > 0)
                    {
                        blocks.Add(table);
                    }
                }
            }

            AppendPictureBlocks(worksheet, imageOutputDirectory, images, blocks);

            if (_config.WithEndOfWorksheetMarker)
            {
                blocks.Add(_config.EndOfWorksheetMarkerTemplate.Replace("{number}", $"{worksheetNumber}", StringComparison.OrdinalIgnoreCase).Trim());
            }

            var output = string.Join("\n\n", blocks.Where(block => !string.IsNullOrWhiteSpace(block)))
                .NormalizeNewlines(true)
                .Trim();
            if (output.Length > 0)
            {
                worksheets.Add(output);
            }
        }

        return Task.FromResult(string.Join("\n\n", worksheets));
    }

    // ---------------------------------------------------------------
    //  表格渲染：首行作为表头
    // ---------------------------------------------------------------

    private string RenderTable(IReadOnlyList<IXLRangeRow> rows, int firstColumn, int columnCount)
    {
        var sb = new StringBuilder();

        AppendTableRow(sb, rows[0], firstColumn, columnCount);
        sb.Append('|');
        for (var c = 0; c < columnCount; c++)
        {
            sb.Append(" --- |");
        }

        sb.Append('\n');

        for (var r = 1; r < rows.Count; r++)
        {
            AppendTableRow(sb, rows[r], firstColumn, columnCount);
        }

        return sb.ToString();
    }

    private void AppendTableRow(StringBuilder sb, IXLRangeRow row, int firstColumn, int columnCount)
    {
        sb.Append("| ");
        for (var c = 0; c < columnCount; c++)
        {
            sb.Append(EscapeTableCell(FormatCellValue(row.Cell(firstColumn + c)))).Append(" | ");
        }

        sb.Append('\n');
    }

    private string FormatCellValue(IXLCell cell)
    {
        /* Note: some data types are not well supported; for example the values below
         *       are extracted incorrectly regardless of the cell configuration.
         *       In these cases using Text cell type might be better.
         *
         * - Date: "Monday, December 25, 2090"  => "69757"
         * - Time: "12:55:00"                   => "0.5381944444444444"
         * - Time: "12:55"                      => "12/31/1899"
         * - Currency symbols are not extracted
         */
        var value = cell.Value;
        if (value.IsBlank)
        {
            return _config.BlankCellValue;
        }

        if (value.IsTimeSpan)
        {
            return value.GetTimeSpan().ToString(_config.TimeSpanFormat, _config.TimeSpanProvider);
        }

        if (value.IsDateTime)
        {
            return value.GetDateTime().ToString(_config.DateFormat, _config.DateFormatProvider);
        }

        if (value.IsBoolean)
        {
            return value.GetBoolean() ? _config.BooleanTrueValue : _config.BooleanFalseValue;
        }

        if (value.IsText)
        {
            return value.GetText();
        }

        if (value.IsNumber)
        {
            return Convert.ToString(value.GetNumber(), CultureInfo.InvariantCulture) ?? string.Empty;
        }

        if (value.IsUnifiedNumber)
        {
            return Convert.ToString(value.GetUnifiedNumber(), CultureInfo.InvariantCulture) ?? string.Empty;
        }

        if (value.IsError)
        {
            return value.GetError().ToString();
        }

        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static string EscapeTableCell(string value)
    {
        var text = value.Replace("\\", "\\\\", StringComparison.Ordinal);
        text = text.Replace("|", "\\|", StringComparison.Ordinal);
        text = text.Replace("\r\n", "<br/>", StringComparison.Ordinal);
        text = text.Replace("\n", "<br/>", StringComparison.Ordinal);
        return text;
    }

    // ---------------------------------------------------------------
    //  图片抽取
    // ---------------------------------------------------------------

    private void AppendPictureBlocks(IXLWorksheet worksheet, string? imageOutputDirectory, IList<string>? images, List<string> blocks)
    {
        if (images is null)
        {
            return;
        }

        var outputDir = string.IsNullOrEmpty(imageOutputDirectory) ? "images" : imageOutputDirectory;

        // 单元格图片通常悬浮于表格上方，统一放在每张工作表表格之后。
        var pictureCount = 0;
        foreach (var picture in worksheet.Pictures)
        {
            var reference = ExtractPicture(picture, outputDir, images, ref pictureCount);
            if (reference is not null)
            {
                blocks.Add(reference);
            }
        }
    }

    private static string? ExtractPicture(IXLPicture picture, string outputDir, IList<string> images, ref int pictureCount)
    {
        var sourceName = picture.Name;
        var baseName = string.IsNullOrWhiteSpace(sourceName)
            ? $"image{pictureCount + 1}"
            : Path.GetFileNameWithoutExtension(sourceName);

        var slug = Slugify(baseName);
        if (slug.Length == 0)
        {
            slug = $"image{pictureCount + 1}";
        }

        var fileName = $"{slug}-{pictureCount + 1}-{Guid.NewGuid().ToString("N")[..8]}.{GetPictureExtension(picture.Format)}";
        pictureCount++;

        Directory.CreateDirectory(outputDir);

        var target = Path.Combine(outputDir, fileName);
        using (var src = picture.ImageStream)
        {
            src.Position = 0;
            using var dst = File.Create(target);
            src.CopyTo(dst);
        }

        images.Add(target);

        var dirName = Path.GetFileName(outputDir.TrimEnd('\\', '/'));
        return $"![{EscapeAltText(sourceName ?? baseName)}]({dirName}/{fileName})";
    }

    private static string Slugify(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }

        return sb.ToString().Trim('-');
    }

    private static string GetPictureExtension(XLPictureFormat format)
    {
        return format switch
        {
            XLPictureFormat.Bmp => "bmp",
            XLPictureFormat.Gif => "gif",
            XLPictureFormat.Png => "png",
            XLPictureFormat.Tiff => "tiff",
            XLPictureFormat.Icon => "ico",
            XLPictureFormat.Pcx => "pcx",
            XLPictureFormat.Jpeg => "jpg",
            XLPictureFormat.Emf => "emf",
            XLPictureFormat.Wmf => "wmf",
            XLPictureFormat.Webp => "webp",
            _ => "png",
        };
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
