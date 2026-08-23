using Maomi.ToMarkdown;
using Maomi.ToMarkdown.TextExtract;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// 文本抽取相关的依赖注入扩展。
/// </summary>
public static class TextExtractionExtensions
{
    /// <summary>
    /// 注册默认的文本抽取器与 <see cref="TextExtractionService"/>。
    /// 抽取器列表由 <see cref="TextExtractorFactory.DefaultExtractorTypes"/> 统一提供。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合。</returns>
    public static IServiceCollection AddTextExtraction(this IServiceCollection services)
    {
        services.TryAddSingleton<MsExcelExtractorConfig>();
        services.TryAddSingleton<MsPowerPointExtractorConfig>();

        foreach (var extractorType in TextExtractorFactory.DefaultExtractorTypes)
        {
            services.TryAddEnumerable(ServiceDescriptor.Singleton(typeof(ITextExtractor), extractorType));
        }

        services.TryAddSingleton<TextExtractionService>();

        return services;
    }
}
