using System.Text;

namespace PitWall.Storage;

public enum AtomicWritePhase
{
    AfterTempCreated,
    BeforeReplace,
    AfterReplace,
}

public interface IFileFaultInjector
{
    void Before(AtomicWritePhase phase, string targetPath);
}

public sealed class StorageWriteException(string message, string targetPath, Exception innerException)
    : Exception(message, innerException)
{
    public string TargetPath { get; } = targetPath;
}

/// <summary>
/// Writes a sibling temporary file, flushes it to disk and atomically replaces the target.
/// The target is never opened for truncation, so a failure before replacement leaves old bytes intact.
/// </summary>
public sealed class AtomicFileWriter(IFileFaultInjector? faultInjector = null)
{
    private readonly IFileFaultInjector? _faultInjector = faultInjector;

    public void Write(string targetPath, ReadOnlySpan<byte> bytes)
    {
        var fullPath = Path.GetFullPath(targetPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("目标路径没有父目录。", nameof(targetPath));
        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.tmp-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 16 * 1024,
                FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            _faultInjector?.Before(AtomicWritePhase.AfterTempCreated, fullPath);
            _faultInjector?.Before(AtomicWritePhase.BeforeReplace, fullPath);
            File.Move(temporaryPath, fullPath, overwrite: true);
            _faultInjector?.Before(AtomicWritePhase.AfterReplace, fullPath);
        }
        catch (StorageWriteException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new StorageWriteException($"无法安全写入文件：{fullPath}", fullPath, exception);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
            catch (IOException)
            {
                // A leftover temp file is ignored by readers and can be cleaned on the next startup.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public void WriteText(string targetPath, string content) =>
        Write(targetPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content));
}

