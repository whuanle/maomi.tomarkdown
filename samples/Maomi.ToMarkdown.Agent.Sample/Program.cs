using Maomi.ToMarkdown.Agent;
using Maomi.ToMarkdown.TextSplit;
using Microsoft.Extensions.AI;
using OpenAI;
using System.ClientModel;

// LM Studio 本地 OpenAI 兼容端点。
const string BaseUrl = "http://localhost:1234/v1";
const string Model = "qwen/qwen3.5-9b";
const string ApiKey = "lm-studio"; // LM Studio 不校验 key，任意非空值即可，OpenAI SDK 要求提供。

var inputFile = Path.Combine(AppContext.BaseDirectory, "1.2.openai_chat.md");
var text = File.ReadAllText(inputFile);

// 用 OpenAI SDK 指向 LM Studio，再转为 IChatClient。
var clientOptions = new OpenAIClientOptions { Endpoint = new Uri(BaseUrl) };
var openAIClient = new OpenAIClient(new ApiKeyCredential(ApiKey), clientOptions);
IChatClient chatClient = openAIClient.GetChatClient(Model).AsIChatClient();

Console.WriteLine($"正在使用模型 {Model} 对文件进行语义分片：{inputFile}");
Console.WriteLine($"原文长度：{text.Length} 字符");
Console.WriteLine(new string('-', 60));

var options = new ChatOptions { Temperature = 0 };
IReadOnlyList<TextChunk> chunks = await ModelChunker.SplitWithChatClientAsync(chatClient, text, "<|CHUNK|>", options);

Console.WriteLine($"共切出 {chunks.Count} 个分块。");
Console.WriteLine(new string('-', 60));

foreach (var chunk in chunks)
{
    Console.WriteLine($"[{chunk.ChunkIndex}] 行 {chunk.StartLine}-{chunk.EndLine}, 字符 {chunk.StartPosition}-{chunk.EndPosition}");
    Console.WriteLine(chunk.ChunkText);
    Console.WriteLine(new string('-', 40));
}
