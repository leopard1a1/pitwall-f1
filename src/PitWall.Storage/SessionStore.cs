using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PitWall.Contracts;

namespace PitWall.Storage;

public sealed class SessionStore
{
    private readonly DataDirectoryLayout _layout;
    private readonly AtomicFileWriter _writer;
    private readonly JsonFileStore _files;

    public SessionStore(DataDirectoryLayout layout, AtomicFileWriter writer)
    {
        _layout = layout;
        _writer = writer;
        _files = new JsonFileStore(writer);
    }

    /// <summary>Raised after a session transitions from Active to Ended or StoppedIncomplete.</summary>
    public event Action<SessionManifest>? SessionClosed;

    public SessionWriter Create(SessionCreateRequest request, DateTimeOffset now)
    {
        if (request.GameSessionUid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "场次唯一标识不能为 0。");
        }

        var gameName = GameNames.Display(request.Game);
        var date = request.StartedAt.ToString("yyyy-MM-dd");
        var track = SafeNames.SanitizeSegment(request.TrackName);
        var time = request.StartedAt.ToString("HH-mm-ss");
        var folder = $"{SafeNames.SanitizeSegment(request.SessionType)}_{SafeNames.SanitizeSegment(request.RaceLength)}_{time}";
        var parent = SafeNames.ResolveUnderRoot(_layout.SessionsDirectory, SafeNames.SanitizeSegment(gameName), date, track);
        var directory = SafeNames.CreateUniqueDirectory(parent, folder);
        var manifest = new SessionManifest
        {
            Id = Guid.CreateVersion7().ToString("N"),
            Game = request.Game.ToString(),
            GameSessionUid = request.GameSessionUid.ToString("X16"),
            TrackName = request.TrackName,
            SessionType = request.SessionType,
            RaceLength = request.RaceLength,
            StartedAt = request.StartedAt,
            Status = StoredSessionStatus.Active,
            Simulated = request.Simulated,
            WeatherCode = request.WeatherCode,
            UpdatedAt = now,
        };
        var writer = new SessionWriter(directory, manifest, _writer, _files, closed => SessionClosed?.Invoke(closed));
        writer.PersistNewManifest();
        return writer;
    }

    public IReadOnlyList<SessionManifest> List(out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var results = new List<SessionManifest>();
        var problems = new List<SessionDiagnostic>();
        foreach (var manifestPath in EnumerateManifestPaths())
        {
            try
            {
                var manifest = _files.Read<SessionManifest>(manifestPath);
                if (manifest.SchemaVersion != 1)
                {
                    throw new InvalidDataException($"不支持的场次清单格式 {manifest.SchemaVersion}。");
                }

                results.Add(manifest);
            }
            catch (Exception exception) when (exception is CorruptDocumentException or InvalidDataException or StorageWriteException)
            {
                problems.Add(new SessionDiagnostic(Path.GetDirectoryName(manifestPath)!, exception.Message));
            }
        }

        diagnostics = problems;
        return results.OrderByDescending(item => item.StartedAt).ToArray();
    }

    public string? FindSessionDirectory(string sessionId)
    {
        foreach (var manifestPath in EnumerateManifestPaths())
        {
            try
            {
                var manifest = _files.Read<SessionManifest>(manifestPath);
                if (string.Equals(manifest.Id, sessionId, StringComparison.Ordinal))
                {
                    return Path.GetDirectoryName(manifestPath)!;
                }
            }
            catch (Exception exception) when (exception is CorruptDocumentException or StorageWriteException or InvalidDataException)
            {
                // Other sessions remain discoverable even when one manifest is damaged.
            }
        }

        return null;
    }

    /// <summary>
    /// Permanently deletes one non-active session directory after re-reading its manifest. The caller
    /// is responsible for host/confirmation policy and audit logging. No business copy is retained.
    /// </summary>
    public SessionManifest DeleteSession(string sessionId)
    {
        var directory = FindSessionDirectory(sessionId)
            ?? throw new SessionWriteException("未找到该场比赛记录。");
        var root = _layout.SessionsDirectory;
        var fullDirectory = Path.GetFullPath(directory);
        if (!fullDirectory.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new SessionWriteException("场次目录不在比赛记录根目录下，已拒绝删除。");
        }

        var manifest = _files.Read<SessionManifest>(SafeNames.ResolveUnderRoot(directory, "manifest.json"));
        if (!string.Equals(manifest.Id, sessionId, StringComparison.Ordinal))
        {
            throw new SessionWriteException("场次清单与目标不一致，已拒绝删除。");
        }

        if (manifest.Status == StoredSessionStatus.Active)
        {
            throw new SessionWriteException("该场次正在记录中，不能删除；请先停止接收并等待场次封存。");
        }

        try
        {
            Directory.Delete(fullDirectory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SessionWriteException("删除场次记录失败，请关闭占用文件的程序后重试。", exception);
        }

        return manifest;
    }

    public int RecoverIncompleteSessions(DateTimeOffset now, out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var recovered = 0;
        foreach (var manifestPath in EnumerateManifestPaths())
        {
            try
            {
                var manifest = _files.Read<SessionManifest>(manifestPath);
                if (manifest.Status != StoredSessionStatus.Active)
                {
                    continue;
                }

                var directory = Path.GetDirectoryName(manifestPath)!;
                var next = manifest with
                {
                    Status = StoredSessionStatus.RecoveredIncomplete,
                    EndedAt = now,
                    UpdatedAt = now,
                    IncompleteReason = "上次退出时没有收到有效的结束信号。",
                };
                _files.Write(manifestPath, next);
                recovered++;
            }
            catch (Exception exception) when (exception is CorruptDocumentException or StorageWriteException or InvalidDataException)
            {
                problems.Add(new SessionDiagnostic(Path.GetDirectoryName(manifestPath)!, exception.Message));
            }
        }

        diagnostics = problems;
        return recovered;
    }

    public IReadOnlyList<LapRecord> ReadCommittedLaps(string sessionDirectory, SessionManifest manifest)
    {
        var result = new List<LapRecord>();
        foreach (var lap in manifest.Laps.OrderBy(item => item.LapNumber))
        {
            var path = SafeNames.ResolveUnderRoot(sessionDirectory, "laps", lap.FileName);
            VerifyFile(path, lap.Sha256, lap.LengthBytes);
            result.Add(_files.Read<LapRecord>(path));
        }

        return result;
    }

    public IReadOnlyList<SessionEventRecord> ReadCommittedEvents(string sessionDirectory, SessionManifest manifest)
    {
        var result = new List<SessionEventRecord>();
        foreach (var item in manifest.Events.OrderBy(item => item.Sequence))
        {
            var path = SafeNames.ResolveUnderRoot(sessionDirectory, "events", item.FileName);
            VerifyFile(path, item.Sha256, item.LengthBytes);
            result.Add(_files.Read<SessionEventRecord>(path));
        }

        return result;
    }

    public string ReadRawSegmentJson(string sessionDirectory, CommittedSegment segment)
    {
        var path = SafeNames.ResolveUnderRoot(sessionDirectory, "raw", segment.FileName);
        VerifyFile(path, segment.Sha256, segment.LengthBytes);
        using var input = File.OpenRead(path);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private IEnumerable<string> EnumerateManifestPaths()
    {
        if (!Directory.Exists(_layout.SessionsDirectory))
        {
            return [];
        }

        return Directory.EnumerateFiles(_layout.SessionsDirectory, "manifest.json", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void VerifyFile(string path, string expectedHash, long expectedLength)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != expectedLength)
        {
            throw new CorruptDocumentException(path, new IOException("已提交文件缺失或长度不符。"));
        }

        using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant();
        if (!string.Equals(hash, expectedHash, StringComparison.Ordinal))
        {
            throw new CorruptDocumentException(path, new IOException("已提交文件校验值不符。"));
        }
    }
}

public sealed class SessionWriter
{
    private static readonly JsonSerializerOptions CompactJson = PitWallJson.Create(indented: false);
    private readonly object _gate = new();
    private readonly AtomicFileWriter _writer;
    private readonly JsonFileStore _files;
    private readonly Action<SessionManifest>? _onClosed;
    private SessionManifest _manifest;

    internal SessionWriter(
        string directory,
        SessionManifest manifest,
        AtomicFileWriter writer,
        JsonFileStore files,
        Action<SessionManifest>? onClosed = null)
    {
        DirectoryPath = directory;
        _manifest = manifest;
        _writer = writer;
        _files = files;
        _onClosed = onClosed;
    }

    public string DirectoryPath { get; }

    public SessionManifest Manifest
    {
        get
        {
            lock (_gate)
            {
                return _manifest;
            }
        }
    }

    internal void PersistNewManifest()
    {
        lock (_gate)
        {
            _files.Write(ManifestPath, _manifest);
        }
    }

    public CommittedLap CommitLap(LapRecord record, DateTimeOffset now)
    {
        lock (_gate)
        {
            EnsureOpen();
            if (record.LapNumber <= 0 || record.SessionId != _manifest.Id)
            {
                throw new SessionWriteException("圈记录与当前场次不匹配或圈号无效。");
            }

            var existing = _manifest.Laps.FirstOrDefault(item => item.LapNumber == record.LapNumber);
            if (existing is not null)
            {
                var existingPath = Resolve("laps", existing.FileName);
                VerifyFile(existingPath, existing.Sha256, existing.LengthBytes);
                var existingRecord = _files.Read<LapRecord>(existingPath);
                if (existingRecord.LapTimeMs == record.LapTimeMs &&
                    existingRecord.Valid == record.Valid &&
                    existingRecord.Simulated == record.Simulated)
                {
                    return existing;
                }

                throw new DuplicateLapException(_manifest.Id, record.LapNumber);
            }

            var fileName = $"{record.LapNumber:D4}.json";
            var path = Resolve("laps", fileName);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(record, PitWallJson.Options);
            _writer.Write(path, bytes);
            var entry = new CommittedLap(record.LapNumber, fileName, Hash(bytes), bytes.LongLength, now);
            var next = _manifest with
            {
                Laps = _manifest.Laps.Append(entry).ToArray(),
                UpdatedAt = now,
            };
            _files.Write(ManifestPath, next);
            _manifest = next;
            return entry;
        }
    }

    public CommittedEvent CommitEvent(string type, string? detail, DateTimeOffset occurredAt, bool simulated, DateTimeOffset now)
    {
        lock (_gate)
        {
            EnsureOpen();
            if (string.IsNullOrWhiteSpace(type))
            {
                throw new SessionWriteException("事件类型不能为空。");
            }

            var sequence = _manifest.LastEventSequence + 1;
            var record = new SessionEventRecord
            {
                Id = Guid.CreateVersion7().ToString("N"),
                SessionId = _manifest.Id,
                Sequence = sequence,
                Type = type,
                OccurredAt = occurredAt,
                Detail = detail,
                Simulated = simulated,
            };
            var fileName = $"{sequence:D6}.json";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(record, PitWallJson.Options);
            _writer.Write(Resolve("events", fileName), bytes);
            var entry = new CommittedEvent(sequence, type, fileName, Hash(bytes), bytes.LongLength, occurredAt);
            var next = _manifest with
            {
                Events = _manifest.Events.Append(entry).ToArray(),
                UpdatedAt = now,
            };
            _files.Write(ManifestPath, next);
            _manifest = next;
            return entry;
        }
    }

    public CommittedSegment CommitRawSegment(IReadOnlyList<RawTelemetryFrame> frames, DateTimeOffset now)
    {
        lock (_gate)
        {
            EnsureOpen();
            if (frames.Count == 0)
            {
                throw new SessionWriteException("原始遥测段不能为空。");
            }

            var index = _manifest.Segments.Count == 0 ? 1 : _manifest.Segments.Max(item => item.Index) + 1;
            var fileName = $"seg-{index:D6}.jsonl.gz";
            byte[] compressed;
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                using (var text = new StreamWriter(gzip, new UTF8Encoding(false)))
                {
                    foreach (var frame in frames)
                    {
                        text.WriteLine(JsonSerializer.Serialize(frame, CompactJson));
                    }
                }

                compressed = output.ToArray();
            }

            _writer.Write(Resolve("raw", fileName), compressed);
            var entry = new CommittedSegment(
                index,
                fileName,
                Hash(compressed),
                compressed.LongLength,
                frames.Count,
                now);
            var next = _manifest with
            {
                Segments = _manifest.Segments.Append(entry).ToArray(),
                UpdatedAt = now,
            };
            _files.Write(ManifestPath, next);
            _manifest = next;
            return entry;
        }
    }

    public SessionManifest Close(StoredSessionStatus status, DateTimeOffset now, string? reason)
    {
        SessionManifest closed;
        lock (_gate)
        {
            if (_manifest.Status != StoredSessionStatus.Active)
            {
                return _manifest;
            }

            if (status is not (StoredSessionStatus.Ended or StoredSessionStatus.StoppedIncomplete))
            {
                throw new ArgumentOutOfRangeException(nameof(status), "关闭场次只能标为 Ended 或 StoppedIncomplete。");
            }

            var next = _manifest with
            {
                Status = status,
                EndedAt = now,
                UpdatedAt = now,
                IncompleteReason = status == StoredSessionStatus.Ended ? null : reason ?? "未收到有效的结束信号。",
            };
            _files.Write(ManifestPath, next);
            _manifest = next;
            closed = next;
        }

        _onClosed?.Invoke(closed);
        return closed;
    }

    public SessionManifest UpdateWeather(byte weatherCode, sbyte airTemperatureC, sbyte trackTemperatureC, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_manifest.Status != StoredSessionStatus.Active)
            {
                return _manifest;
            }

            if (_manifest.WeatherCode == weatherCode &&
                _manifest.AirTemperatureC == airTemperatureC &&
                _manifest.TrackTemperatureC == trackTemperatureC)
            {
                return _manifest;
            }

            var next = _manifest with
            {
                WeatherCode = weatherCode,
                AirTemperatureC = airTemperatureC,
                TrackTemperatureC = trackTemperatureC,
                UpdatedAt = now,
            };
            _files.Write(ManifestPath, next);
            _manifest = next;
            return next;
        }
    }

    private void EnsureOpen()
    {
        if (_manifest.Status != StoredSessionStatus.Active)
        {
            throw new SessionWriteException($"场次已处于 {_manifest.Status}，不能继续追加。");
        }
    }

    private string ManifestPath => Resolve("manifest.json");

    private string Resolve(params string[] segments) => SafeNames.ResolveUnderRoot(DirectoryPath, segments);

    private static string Hash(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

    private static void VerifyFile(string path, string expectedHash, long expectedLength)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != expectedLength)
        {
            throw new CorruptDocumentException(path, new IOException("已提交文件缺失或长度不符。"));
        }

        var bytes = File.ReadAllBytes(path);
        if (!string.Equals(Hash(bytes), expectedHash, StringComparison.Ordinal))
        {
            throw new CorruptDocumentException(path, new IOException("已提交文件校验值不符。"));
        }
    }
}

public static class GameNames
{
    public static string Display(GameTitle game) => game switch
    {
        GameTitle.F1_25 => "F1 25",
        GameTitle.F1_24 => "F1 24",
        GameTitle.F1_23 => "F1 23",
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };
}
