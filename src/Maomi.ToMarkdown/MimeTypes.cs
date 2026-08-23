namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// 文件 MIME 类型常量。
/// </summary>
public static class MimeTypes
{
    /// <summary>
    /// 纯文本。
    /// </summary>
    public const string PlainText = "text/plain";

    /// <summary>
    /// Markdown。
    /// </summary>
    public const string MarkDown = "text/markdown";

    /// <summary>
    /// HTML 网页。
    /// </summary>
    public const string Html = "text/html";

    /// <summary>
    /// JSON。
    /// </summary>
    public const string Json = "application/json";

    /// <summary>
    /// PDF。
    /// </summary>
    public const string Pdf = "application/pdf";

    /// <summary>
    /// Word (.docx)。
    /// </summary>
    public const string MsWordX = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    /// <summary>
    /// PowerPoint (.pptx)。
    /// </summary>
    public const string MsPowerPointX = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    /// <summary>
    /// Excel (.xlsx)。
    /// </summary>
    public const string MsExcelX = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
}
