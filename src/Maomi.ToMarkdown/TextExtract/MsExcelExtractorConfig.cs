using System.Globalization;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// Excel 抽取器配置。
/// </summary>
public class MsExcelExtractorConfig
{
    /// <summary>
    /// 是否在每个工作表开头写入工作表编号。
    /// </summary>
    public bool WithWorksheetNumber { get; set; } = true;

    /// <summary>
    /// 是否在每个工作表结尾写入结束标记。
    /// </summary>
    public bool WithEndOfWorksheetMarker { get; set; } = false;

    /// <summary>
    /// 单元格值是否用引号包裹。
    /// </summary>
    public bool WithQuotes { get; set; } = true;

    /// <summary>
    /// 工作表编号模板。
    /// </summary>
    public string WorksheetNumberTemplate { get; set; } = "\n# Worksheet {number}\n";

    /// <summary>
    /// 工作表结束标记模板。
    /// </summary>
    public string EndOfWorksheetMarkerTemplate { get; set; } = "\n# End of worksheet {number}";

    /// <summary>
    /// 每行前缀。
    /// </summary>
    public string RowPrefix { get; set; } = string.Empty;

    /// <summary>
    /// 列分隔符。
    /// </summary>
    public string ColumnSeparator { get; set; } = ", ";

    /// <summary>
    /// 每行后缀。
    /// </summary>
    public string RowSuffix { get; set; } = string.Empty;

    /// <summary>
    /// 空白单元格占位值。
    /// </summary>
    public string BlankCellValue { get; set; } = string.Empty;

    /// <summary>
    /// 布尔真值表示。
    /// </summary>
    public string BooleanTrueValue { get; set; } = "TRUE";

    /// <summary>
    /// 布尔假值表示。
    /// </summary>
    public string BooleanFalseValue { get; set; } = "FALSE";

    /// <summary>
    /// TimeSpan 格式。
    /// </summary>
    public string TimeSpanFormat { get; set; } = "g";

    /// <summary>
    /// TimeSpan 格式化提供程序。
    /// </summary>
    public IFormatProvider TimeSpanProvider { get; set; } = CultureInfo.CurrentCulture;

    /// <summary>
    /// 日期格式。
    /// </summary>
    public string DateFormat { get; set; } = "d";

    /// <summary>
    /// 日期格式化提供程序。
    /// </summary>
    public IFormatProvider DateFormatProvider { get; set; } = CultureInfo.CurrentCulture;
}
