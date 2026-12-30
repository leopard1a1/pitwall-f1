using System.Text.Json;
using System.Text.Json.Serialization;

namespace PitWall.Storage;

public static class PitWallJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    public static JsonSerializerOptions Create(bool indented = true) => new(JsonSerializerDefaults.Web)
    {
        WriteIndented = indented,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };
}

public sealed class CorruptDocumentException(string path, Exception innerException)
    : Exception($"文件内容损坏或格式无法识别：{path}", innerException)
{
    public string Path { get; } = path;
}

public sealed class JsonFileStore(AtomicFileWriter writer)
{
    private readonly AtomicFileWriter _writer = writer;

    public T Read<T>(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new StorageWriteException($"无法读取文件：{path}", path, exception);
        }

        try
        {
            return JsonSerializer.Deserialize<T>(bytes, PitWallJson.Options)
                ?? throw new CorruptDocumentException(path, new JsonException("文档值为 null。"));
        }
        catch (JsonException exception)
        {
            throw new CorruptDocumentException(path, exception);
        }
    }

    public bool TryRead<T>(string path, out T? value)
    {
        if (!File.Exists(path))
        {
            value = default;
            return false;
        }

        value = Read<T>(path);
        return true;
    }

    public void Write<T>(string path, T value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, PitWallJson.Options);
        _writer.Write(path, bytes);
    }
}

