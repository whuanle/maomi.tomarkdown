# Maomi.ToMarkdown

> 猫是一个很有自己想法的动物。

[English](./README_EN.md) | 简体中文

**Maomi.ToMarkdown** 是一个自研维护的 .NET 文件转 Markdown 工具库。它把常见办公文档抽取为结构化的 Markdown 文本，可用于文档整理、快速构建语料库、喂给大语言模型等场景。

与常见的"逐页逐个字"的文本抽取工具不同，Maomi.ToMarkdown 会尽量还原文档**语义结构**：标题、代码块、列表、表格、行内代码、超链接与图片引用。

## 特性

- 支持 **PDF、Word (.docx)、Excel (.xlsx)、PowerPoint (.pptx)、HTML、Markdown、纯文本、JSON** 的转换。
- 依据 **MIME 类型**（由文件扩展名识别）自动挑选合适的抽取器。
- 通过 `ITextExtractor` 抽象与依赖注入，方便注册、扩展与替换。
- 支持抽取**嵌入图片**：把图片落盘并改写成本地相对路径（`![...](images/xxx.png)`）。
- 针对中文场景做了优化：中英文之间自动补空格、CJK 字体与代码块区分等。

## 各格式还原效果

| 格式 | 还原能力 |
|------|----------|
| PDF | 通过字体大小与版面分析识别标题、代码块、列表、表格、行内代码 |
| Word (.docx) | 标题、有序/无序列表、代码块、行内代码、表格（含合并单元格）、超链接、图片 |
| Excel (.xlsx) | 每个工作表渲染为一个 Markdown 表格，另支持图片 |
| PowerPoint (.pptx) | 标题、项目符号列表、正文、图片，可跳过隐藏页 |
| HTML | 语义化 Markdown，支持 data URI / http(s) / 本地图片落地 |
| Markdown / 纯文本 / JSON | 原样透传 |

## 安装

通过 NuGet 安装：

```bash
dotnet add package Maomi.ToMarkdown
```

或在项目文件中添加：

```xml
<ItemGroup>
  <PackageReference Include="Maomi.ToMarkdown" Version="1.0.0-alpha.1" />
</ItemGroup>
```

如需本地调试源码，可克隆后直接引用项目：

```bash
git clone https://github.com/whuanle/maomi.tomarkdown.git
```

```xml
<ItemGroup>
  <ProjectReference Include="path/to/maomi.tomarkdown/src/Maomi.ToMarkdown/Maomi.ToMarkdown.csproj" />
</ItemGroup>
```

## 使用

### 方式一：依赖注入 + TextExtractionService（推荐）

在 `Program.cs`（或其他容器注册处）注册服务：

```csharp
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddTextExtraction();          // 注册全部默认抽取器
var provider = services.BuildServiceProvider();

var service = provider.GetRequiredService<TextExtractionService>();
```

然后任意抽取文件或文件流：

```csharp
// 1) 根据文件路径抽取（按扩展名识别 MIME 类型）
string markdown = await service.ExtractAsync(@"C:\docs\report.pdf");

// 2) 根据文件流抽取（显式传入文件名）
await using var stream = File.OpenRead(@"C:\docs\report.docx");
string markdown2 = await service.ExtractAsync(stream, "report.docx");
```

> `AddTextExtraction()` 会一次性注册 `TextExtractionService` 与全部默认 `ITextExtractor`。

### 方式二：使用 TextExtractorFactory

不依赖容器，直接通过 MIME 类型或文件名创建抽取器：

```csharp
using Maomi.ToMarkdown.TextExtract;

// 按 MIME 类型创建
ITextExtractor extractor = TextExtractorFactory.Create("application/pdf");

// 或按文件名创建
ITextExtractor extractor2 = TextExtractorFactory.CreateByFileName(@"C:\docs\report.docx");

string markdown = await extractor.ExtractAsync(stream);
```

> 未注册或未匹配到抽取器时会抛出 `NotSupportedException`。

### 方式三：调用转换器

希望对某个具体格式做细粒度控制、或需要抽取图片时，可以直接使用封装好的转换器：

```csharp
using Maomi.ToMarkdown;

// Word (.docx) -> Markdown
string md = DocxToMarkdownConverter.ConvertToMarkdown(@"C:\docs\report.docx");

// PDF -> Markdown
string md2 = PdfToMarkdownConverter.ConvertToMarkdown(@"C:\docs\report.pdf");
```

抽取图片（图片落盘到 `images` 目录，并回填路径列表）：

```csharp
var images = new List<string>();
string md = DocxToMarkdownConverter.ConvertToMarkdown(@"C:\docs\report.docx", "images", images);
// images 中保存了所有已落盘图片的完整路径
```

## 支持的 MIME 类型

| 扩展名 | MIME 类型 | 抽取器 |
|--------|-----------|--------|
| `.txt` | `text/plain` | `PlainTextExtractor` |
| `.json` | `application/json` | `PlainTextExtractor` |
| `.md` / `.markdown` | `text/markdown` | `MarkdownExtractor` |
| `.html` / `.htm` | `text/html` | `HtmlExtractor` |
| `.pdf` | `application/pdf` | `PdfExtractor` |
| `.docx` | `application/vnd.openxmlformats-officedocument.wordprocessingml.document` | `MsWordExtractor` |
| `.xlsx` | `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` | `MsExcelExtractor` |
| `.pptx` | `application/vnd.openxmlformats-officedocument.presentationml.presentation` | `MsPowerPointExtractor` |

> 注：旧式 `.doc` 二进制格式不受 OpenXML 支持，需先转存为 `.docx`。

## 自定义抽取器

实现 `ITextExtractor` 接口即可接入新的文件类型。接口定义：

```csharp
public interface ITextExtractor
{
    bool SupportsMimeType(string mimeType);

    Task<string> ExtractAsync(Stream stream, CancellationToken cancellationToken = default);

    // 可选：支持图片抽取时重写此方法
    Task<string> ExtractAsync(Stream stream, string imagePath, IList<string> images, CancellationToken cancellationToken = default);
}
```

通过依赖注入注册：

```csharp
services.AddSingleton<ITextExtractor, MyCustomExtractor>();
```

> 当多个抽取器支持同一 MIME 类型时，`TextExtractionService` 采用**最后匹配者优先**，因此可以用自定义抽取器覆盖默认行为。

## 项目结构

```text
Maomi.ToMarkdown.slnx
Directory.Packages.props        # 统一管理包版本
src/Maomi.ToMarkdown/
    ITextExtractor.cs           # 抽取器抽象
    TextExtractionService.cs    # 按 MIME 类型编排抽取
    TextExtractionExtensions.cs # AddTextExtraction() 依赖注入扩展
    MimeTypes.cs                # MIME 类型常量
    MimeTypesDetection.cs       # 扩展名 -> MIME 类型
    Converters/
        DocxToMarkdownConverter.cs
        PdfToMarkdownConverter.cs
    TextExtract/
        PlainTextExtractor.cs
        MarkdownExtractor.cs
        HtmlExtractor.cs
        PdfExtractor.cs
        MsWordExtractor.cs
        MsExcelExtractor.cs
        MsExcelExtractorConfig.cs
        MsPowerPointExtractor.cs
        MsPowerPointExtractorConfig.cs
        TextExtractorFactory.cs
        StringExtensions.cs
        StringBuilderExtensions.cs
tests/Maomi.ToMarkdown.Tests/    # xunit 单元测试
```

## 依赖

| 包 | 用途 |
|----|------|
| [PdfPig](https://www.nuget.org/packages/PdfPig) | PDF 内容解析 |
| [DocumentFormat.OpenXml](https://www.nuget.org/packages/DocumentFormat.OpenXml) | Word / PowerPoint 解析 |
| [ClosedXML](https://www.nuget.org/packages/ClosedXML) | Excel 解析 |
| [ReverseMarkdown](https://www.nuget.org/packages/ReverseMarkdown) | HTML 转 Markdown |
| Microsoft.Extensions.DependencyInjection.Abstractions / Logging.Abstractions | DI 与日志抽象 |

## 运行测试

```bash
dotnet test Maomi.ToMarkdown.slnx
```

## License

MIT
