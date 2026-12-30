using System.Text;
using PitWall.Contracts;

namespace PitWall.Core;

public sealed record DisclaimerDocument(
    string Version,
    string Hash,
    string Title,
    IReadOnlyList<string> KeyPoints,
    string FullText,
    string ShortText);

public static class DisclaimerCatalog
{
    public const string Version = "1.0";
    public const string ProductName = "PitWall · F1 工程师台";
    public const string ProductWordmark = "PITWALL";
    public const string Subtitle = "F1 工程师台";
    public const string AppVersion = "1.0.1";

    // Until a licensed copy of the old project's icon is supplied, no release may claim final branding.
    public const bool HasProductionBrandAssets = true;

    public static IReadOnlyList<string> KeyPoints { get; } =
    [
        "非官方粉丝工具：与 EA、Codemasters、Formula 1、FIA、车队和车手均无隶属或合作关系。",
        "由用户借助 DeepSeek Harness 辅助生成、修改和整理，如有雷同纯属巧合。",
        "只读取正常接口并给出本地分析建议，不操作、不注入、不修改游戏。",
        "画像、调教、策略、预测和 AI 内容均不保证结果，请以游戏实际表现和来源为准。",
    ];

    public static DisclaimerDocument Document { get; } = Load();

    public static DisclaimerDto ToDto(DisclaimerDocument? document = null)
    {
        var value = document ?? Document;
        return new(value.Version, value.Hash, value.Title, value.KeyPoints, value.FullText, value.ShortText);
    }

    private static DisclaimerDocument Load()
    {
        var full = Normalize(ReadResource("PitWall.Core.Legal.disclaimer-full.txt"));
        var shortText = Normalize(ReadResource("PitWall.Core.Legal.disclaimer-short.txt"));
        var title = full.Split('\n', 2)[0].Trim();
        return new DisclaimerDocument(
            Version,
            Fingerprints.Sha256Hex(full),
            title,
            KeyPoints,
            full,
            shortText);
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(DisclaimerCatalog).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"找不到嵌入式免责声明资源：{name}");
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string Normalize(string value) =>
        value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd();
}
