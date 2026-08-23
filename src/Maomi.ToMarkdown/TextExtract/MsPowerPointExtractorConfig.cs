namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// PowerPoint 抽取器配置。
/// </summary>
public class MsPowerPointExtractorConfig
{
    /// <summary>
    /// 每页开头可选编号的模板。
    /// </summary>
    public string SlideNumberTemplate { get; set; } = "# Slide {number}";

    /// <summary>
    /// 每页结尾可选标记的模板。
    /// </summary>
    public string EndOfSlideMarkerTemplate { get; set; } = "# End of slide {number}";

    /// <summary>
    /// 是否在文本前加入页码。
    /// </summary>
    public bool WithSlideNumber { get; set; } = true;

    /// <summary>
    /// 是否在每页文本后加入标记。
    /// </summary>
    public bool WithEndOfSlideMarker { get; set; } = false;

    /// <summary>
    /// 是否跳过隐藏页。
    /// </summary>
    public bool SkipHiddenSlides { get; set; } = true;
}
