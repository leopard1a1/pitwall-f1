using System.Text.Json;

namespace PitWall.Storage;

public sealed record DataFormatMarker(
    int DataFormatVersion,
    int MinimumReaderVersion,
    string WriterVersion);

public static class DataRootBootstrapper
{
    public const int SupportedFormatVersion = 1;
    public const string WriterVersion = "1.0.0";

    public static void InitializeOrValidate(DataDirectoryLayout layout, AtomicFileWriter? writer = null)
    {
        writer ??= new AtomicFileWriter();
        try
        {
            Directory.CreateDirectory(layout.Root);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new StorageWriteException($"数据目录不可写：{layout.Root}", layout.Root, exception);
        }

        if (!File.Exists(layout.VersionFile))
        {
            var fresh = new DataFormatMarker(
                SupportedFormatVersion,
                SupportedFormatVersion,
                WriterVersion);
            writer.Write(layout.VersionFile, JsonSerializer.SerializeToUtf8Bytes(fresh, PitWallJson.Options));
            return;
        }

        var store = new JsonFileStore(writer);
        DataFormatMarker? marker;
        try
        {
            marker = store.Read<DataFormatMarker>(layout.VersionFile);
        }
        catch (CorruptDocumentException exception)
        {
            throw new DataFormatException(
                DataFormatErrorKind.CorruptMarker,
                $"无法读取数据格式标记：{layout.VersionFile}。原文件已保留，请从备份恢复。",
                exception);
        }

        if (marker is null || marker.DataFormatVersion <= 0 || marker.MinimumReaderVersion <= 0)
        {
            throw new DataFormatException(
                DataFormatErrorKind.InvalidMarker,
                "数据格式标记内容无效，已保留原资料。");
        }

        if (marker.DataFormatVersion > SupportedFormatVersion ||
            marker.MinimumReaderVersion > SupportedFormatVersion)
        {
            throw new DataFormatException(
                DataFormatErrorKind.NewerFormat,
                $"数据目录由更新版本写入（格式 {marker.DataFormatVersion}），当前程序只能读取格式 {SupportedFormatVersion}。请升级 PitWall；原资料未修改。");
        }
    }
}

public sealed class DataDirectoryLock : IDisposable
{
    private FileStream? _stream;

    private DataDirectoryLock(FileStream stream)
    {
        _stream = stream;
    }

    public static DataDirectoryLock? TryAcquire(DataDirectoryLayout layout)
    {
        Directory.CreateDirectory(layout.Root);
        try
        {
            var stream = new FileStream(
                layout.LockFile,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None,
                bufferSize: 1,
                FileOptions.None);
            return new DataDirectoryLock(stream);
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _stream, null)?.Dispose();
    }
}

