using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ReverseMarkdown;

namespace Maomi.ToMarkdown.TextExtract;

/// <summary>
/// HTML 抽取器：使用 <see cref="ReverseMarkdown.Converter"/> 把网页还原为格式良好的 Markdown。
/// 转换前通过一次正则扫描把 <c>&lt;img&gt;</c> 的 data URI / http(s) / 本地图片来源落到磁盘，
/// 并把 <c>src</c> 改写为本地相对路径，因此能同时满足 <see cref="ITextExtractor"/> 的图片列表契约。
/// </summary>
public sealed class HtmlExtractor : ITextExtractor
{
    private readonly ILogger<HtmlExtractor> _log;
    private readonly Converter _converter;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    // 匹配整段 <img ...> 标签（不含 >）。src 可能缺失，配合 LazySrc 回退。
    private static readonly Regex ImgTagRegex = new(
        @"<img\b(?<tag>[^>]*)>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SrcAttributeRegex = new(
        @"src\s*=\s*(?<q>['""])(?<url>.*?)\k<q>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex LazySrcRegex = new(
        @"(?:data-src|data-original|data-lazy-src)\s*=\s*(?<q>['""])(?<url>.*?)\k<q>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Initializes a new instance of the <see cref="HtmlExtractor"/> class.
    /// </summary>
    /// <param name="loggerFactory">日志工厂。</param>
    public HtmlExtractor(ILoggerFactory? loggerFactory = null)
    {
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<HtmlExtractor>();

        // 默认 Flavor 做干净的语义转换；GithubFlavored 让 pre 变为围栏代码块、启用任务列表。
        // 不要用 CommonMark/GitHub Flavor：这两者会把以块级标签开头的输入原样当作 HTML 透传。
        var config = new Config
        {
            Flavor = Config.MarkdownFlavor.Default,
            GithubFlavored = true,
            Links = { SmartHref = true },
            Images =
            {
                Base64Handling = Config.Base64ImageHandling.Skip,
                LazySrcFallback = true,
            },
            Formatting = { OutputLineEnding = "\n" },
        };

        config.Preprocess
            .RemoveScripts()
            .RemoveStyles()
            .RemoveComments()
            .Remove("nav, aside, .advertisement")
            .Unwrap("span, font");

        _converter = new Converter(config);
    }

    /// <inheritdoc />
    public bool SupportsMimeType(string mimeType)
    {
        return mimeType != null && mimeType.StartsWith(MimeTypes.Html, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Converting HTML file to Markdown");

        var html = ReadHtml(stream);
        return Task.FromResult(_converter.Convert(html));
    }

    /// <inheritdoc />
    public Task<string> ExtractAsync(Stream stream, string imagePath, IList<string> images, CancellationToken cancellationToken = default)
    {
        _log.LogDebug("Converting HTML file to Markdown with images");

        var html = ResolveImages(ReadHtml(stream), imagePath, images);
        return Task.FromResult(_converter.Convert(html));
    }

    // ---------------------------------------------------------------
    //  读取 HTML
    // ---------------------------------------------------------------

    private static string ReadHtml(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    // ---------------------------------------------------------------
    //  图片落地与 src 改写
    // ---------------------------------------------------------------

    private static string ResolveImages(string html, string imageOutputDirectory, IList<string>? images)
    {
        if (string.IsNullOrEmpty(imageOutputDirectory) || images is null)
        {
            return html;
        }

        Directory.CreateDirectory(imageOutputDirectory);
        var dirName = Path.GetFileName(imageOutputDirectory.TrimEnd('\\', '/'));
        var saved = new Dictionary<string, (string Rel, string Path)>(StringComparer.OrdinalIgnoreCase);
        var counter = 0;

        return ImgTagRegex.Replace(html, match =>
        {
            var attrs = match.Groups["tag"].Value;

            var srcMatch = SrcAttributeRegex.Match(attrs);
            var url = srcMatch.Success ? srcMatch.Groups["url"].Value : string.Empty;

            // 惰性加载占位符（空 src 或 data: 占位）时回退到 data-src 等。
            if (IsPlaceholder(url) && LazySrcRegex.Match(attrs) is { Success: true } lazy)
            {
                url = lazy.Groups["url"].Value;
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                return match.Value;
            }

            url = WebUtility.HtmlDecode(url).Trim();
            if (!TrySaveImage(url, imageOutputDirectory, dirName, saved, images, ref counter, out var rel))
            {
                return match.Value;
            }

            // 重写 src 为本地相对路径；无 src 时补一个。
            var safeRel = WebUtility.HtmlEncode(rel);
            if (srcMatch.Success)
            {
                var start = srcMatch.Index;
                var len = srcMatch.Length;
                var q = srcMatch.Groups["q"].Value;
                attrs = attrs[..start] + "src=" + q + safeRel + q + attrs[(start + len)..];
            }
            else
            {
                attrs = $" src=\"{safeRel}\"{attrs}";
            }

            return "<img" + attrs + ">";
        });
    }

    private static bool IsPlaceholder(string url)
    {
        return string.IsNullOrWhiteSpace(url) ||
            url.TrimStart().StartsWith("data:", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TrySaveImage(
        string url,
        string outputDir,
        string dirName,
        Dictionary<string, (string Rel, string Path)> saved,
        IList<string> images,
        ref int counter,
        out string rel)
    {
        rel = string.Empty;

        if (saved.TryGetValue(url, out var existing))
        {
            rel = existing.Rel;
            return true;
        }

        byte[] bytes;
        string ext;

        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = url.IndexOf(',');
            if (comma < 0 || comma <= 5 || !url.AsSpan(5, comma - 5).ToString().Contains("base64", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            try
            {
                bytes = Convert.FromBase64String(url[(comma + 1)..]);
            }
            catch (FormatException)
            {
                return false;
            }

            ext = ExtFromMime(url.AsSpan(5, comma - 5).ToString());
        }
        else if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                bytes = Http.GetByteArrayAsync(url).GetAwaiter().GetResult();
            }
            catch (HttpRequestException)
            {
                return false;
            }

            ext = ExtFromUrl(url);
        }
        else
        {
            // 本地路径：仅当文件存在时拷贝，否则保留原始引用。
            if (!File.Exists(url))
            {
                return false;
            }

            bytes = File.ReadAllBytes(url);
            ext = Path.GetExtension(url);
        }

        if (string.IsNullOrEmpty(ext))
        {
            ext = ".png";
        }

        var name = BaseNameFrom(url);
        if (name.Length == 0)
        {
            name = $"image-{++counter}";
        }

        name = Sanitize(name, ext);
        var target = UniqueTarget(outputDir, name);
        File.WriteAllBytes(target, bytes);

        rel = string.IsNullOrEmpty(dirName) ? Path.GetFileName(target) : dirName + "/" + Path.GetFileName(target);
        saved[url] = (rel, target);
        images.Add(target);
        return true;
    }

    private static string ExtFromMime(string mime)
    {
        var match = Regex.Match(mime, @"image/([\w+\-]+)");
        if (!match.Success)
        {
            return string.Empty;
        }

        return match.Groups[1].Value.ToLowerInvariant() switch
        {
            "png" => ".png",
            "jpeg" or "jpg" => ".jpg",
            "gif" => ".gif",
            "webp" => ".webp",
            "bmp" => ".bmp",
            "svg+xml" => ".svg",
            "x-icon" or "vnd.microsoft.icon" => ".ico",
            "tiff" => ".tiff",
            "avif" => ".avif",
            _ => ".png",
        };
    }

    private static string ExtFromUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.AbsolutePath))
        {
            var ext = Path.GetExtension(uri.AbsolutePath);
            if (!string.IsNullOrEmpty(ext))
            {
                return ext.ToLowerInvariant();
            }
        }

        return string.Empty;
    }

    private static string BaseNameFrom(string url)
    {
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.AbsolutePath))
        {
            return Path.GetFileNameWithoutExtension(uri.AbsolutePath);
        }

        return Path.GetFileNameWithoutExtension(url);
    }

    private static string Sanitize(string name, string ext)
    {
        var baseName = Regex.Replace(name, @"[^\w\-]", "_");
        if (baseName.Length == 0)
        {
            baseName = "image";
        }

        return baseName + ext.ToLowerInvariant();
    }

    private static string UniqueTarget(string dir, string name)
    {
        var target = Path.Combine(dir, name);
        if (!File.Exists(target))
        {
            return target;
        }

        var baseName = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        var n = 1;
        while (File.Exists(target))
        {
            target = Path.Combine(dir, $"{baseName}_{n}{ext}");
            n++;
        }

        return target;
    }
}
