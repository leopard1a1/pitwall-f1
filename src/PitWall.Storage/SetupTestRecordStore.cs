using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Storage;

/// <summary>
/// One immutable file per manually recorded setup test. Each record embeds the setup values that were
/// tested, so deleting an old setup version does not erase or reinterpret the evidence.
/// </summary>
public sealed class SetupTestRecordStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    public SetupTestRecordDto Save(SetupTestRecordDto record)
    {
        Validate(record);
        var path = RecordPath(record.Id);
        if (File.Exists(path))
        {
            throw new SessionWriteException("调教测试记录 ID 已存在，不能覆盖。");
        }

        _files.Write(path, record);
        return record;
    }

    public IReadOnlyList<SetupTestRecordDto> List(out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var records = new List<SetupTestRecordDto>();
        if (Directory.Exists(_layout.SetupTestsDirectory))
        {
            foreach (var path in Directory.EnumerateFiles(_layout.SetupTestsDirectory, "*.json"))
            {
                try
                {
                    var record = _files.Read<SetupTestRecordDto>(path);
                    Validate(record);
                    var expected = Path.GetFileNameWithoutExtension(path);
                    if (!string.Equals(record.Id, expected, StringComparison.Ordinal))
                    {
                        throw new SessionWriteException("测试记录文件名与记录 ID 不一致。");
                    }

                    records.Add(record);
                }
                catch (Exception exception) when (exception is CorruptDocumentException or SessionWriteException)
                {
                    problems.Add(new SessionDiagnostic(path, exception.Message));
                }
            }
        }

        diagnostics = problems;
        return records
            .OrderByDescending(record => record.RecordedAt)
            .ThenByDescending(record => record.Id, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Deletes one record after the caller has performed confirmation and audit policy.</summary>
    public void Delete(SetupTestRecordDto target)
    {
        var path = RecordPath(target.Id);
        if (!File.Exists(path))
        {
            throw new SessionWriteException("要删除的调教测试记录不存在。");
        }

        var stored = _files.Read<SetupTestRecordDto>(path);
        if (stored.Id != target.Id || stored.RecordedAt != target.RecordedAt)
        {
            throw new SessionWriteException("调教测试记录与目标不一致，已拒绝删除。");
        }

        File.Delete(path);
    }

    private string RecordPath(string id)
    {
        if (string.IsNullOrWhiteSpace(id) ||
            id.Length > 64 ||
            id.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_')))
        {
            throw new SessionWriteException("调教测试记录 ID 格式无效。");
        }

        return SafeNames.ResolveUnderRoot(_layout.SetupTestsDirectory, id + ".json");
    }

    private void Validate(SetupTestRecordDto record)
    {
        if (!Enum.IsDefined(record.Setup.Game))
        {
            throw new SessionWriteException("调教测试记录包含未识别的枚举或无效标识。");
        }

        var catalog = GameCatalog.For(record.Setup.Game);
        if (record.SchemaVersion != 1 ||
            string.IsNullOrWhiteSpace(record.Id) ||
            string.IsNullOrWhiteSpace(record.Setup.TrackName) ||
            string.IsNullOrWhiteSpace(record.Setup.SetupId) ||
            string.IsNullOrWhiteSpace(record.Setup.SetupVersionId) ||
            string.IsNullOrWhiteSpace(record.Setup.CatalogVersion) ||
            record.Setup.CatalogVersion != catalog.Version ||
            record.Setup.Values.Count == 0 ||
            record.Setup.Values.Count > catalog.Parameters.Count ||
            record.Setup.VersionNumber <= 0 ||
            record.LapTimeMs == 0 ||
            record.LapTimeMs > 3_600_000 ||
            record.FeedbackBalance is < -2 or > 2 ||
            record.FeedbackBrakingStability is < -2 or > 2 ||
            record.FeedbackTraction is < -2 or > 2 ||
            (record.Note?.Length ?? 0) > 1000)
        {
            throw new SessionWriteException("调教测试记录缺少必要字段或数值越界。");
        }

        if (!Enum.IsDefined(record.Setup.Objective) ||
            !Enum.IsDefined(record.Weather) ||
            !string.Equals(record.Setup.SetupVersionId, record.Setup.SetupVersionId.Trim(), StringComparison.Ordinal))
        {
            throw new SessionWriteException("调教测试记录包含未识别的枚举或无效标识。");
        }

        foreach (var (name, value) in record.Setup.Values)
        {
            if (!Enum.TryParse<SetupParameter>(name, ignoreCase: false, out var parameter) ||
                !GameSetupCatalog.IsLegal(catalog.Definition(parameter), value))
            {
                throw new SessionWriteException("调教测试记录的调教值与当前目录不一致。");
            }
        }
    }
}
