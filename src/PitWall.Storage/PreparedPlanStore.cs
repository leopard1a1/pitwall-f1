using PitWall.Contracts;

namespace PitWall.Storage;

/// <summary>
/// Append-only ready-plan revisions under data/备战方案/{game}/{track}/vNNNN.json. A new revision is
/// always a new file; earlier revisions are never rewritten. "Current" is the highest revision found.
/// </summary>
public sealed class PreparedPlanStore(DataDirectoryLayout layout, JsonFileStore files)
{
    private readonly DataDirectoryLayout _layout = layout;
    private readonly JsonFileStore _files = files;

    public PreparedPlanDto Save(PreparedPlanDto plan, DateTimeOffset now)
    {
        var existing = List(plan.Game, plan.TrackName, out _);
        var nextRevision = existing.Count == 0 ? 1 : existing.Max(item => item.Revision) + 1;
        var stored = plan with
        {
            Id = string.IsNullOrWhiteSpace(plan.Id) ? Guid.CreateVersion7().ToString("N") : plan.Id,
            Revision = nextRevision,
            CreatedAt = plan.CreatedAt == default ? now : plan.CreatedAt,
        };
        var directory = PlanDirectory(plan.Game, plan.TrackName);
        var path = SafeNames.ResolveUnderRoot(directory, $"v{nextRevision:D4}.json");
        if (File.Exists(path))
        {
            throw new SessionWriteException($"就绪方案修订 {nextRevision} 已存在，不能覆盖。");
        }

        _files.Write(path, stored);
        return stored;
    }

    public PreparedPlanStateDto Get(GameTitle game, string trackName)
    {
        var versions = List(game, trackName, out var diagnostics);
        return new PreparedPlanStateDto(
            versions.OrderByDescending(item => item.Revision).FirstOrDefault(),
            versions.OrderByDescending(item => item.Revision).ToArray(),
            diagnostics.Select(item => item.Message).ToArray());
    }

    public IReadOnlyList<PreparedPlanDto> List(
        GameTitle game,
        string trackName,
        out IReadOnlyList<SessionDiagnostic> diagnostics)
    {
        var problems = new List<SessionDiagnostic>();
        var plans = new List<PreparedPlanDto>();
        var directory = PlanDirectory(game, trackName);
        if (Directory.Exists(directory))
        {
            foreach (var path in Directory.EnumerateFiles(directory, "v*.json").OrderBy(path => path, StringComparer.Ordinal))
            {
                try
                {
                    var plan = _files.Read<PreparedPlanDto>(path);
                    if (plan.Revision <= 0 ||
                        string.IsNullOrWhiteSpace(plan.SetupVersionId) ||
                        string.IsNullOrWhiteSpace(plan.StrategyVersionId) ||
                        plan.TotalLaps < 2)
                    {
                        throw new SessionWriteException("就绪方案缺少版本号或版本引用。");
                    }

                    plans.Add(plan);
                }
                catch (Exception exception) when (exception is CorruptDocumentException or SessionWriteException)
                {
                    problems.Add(new SessionDiagnostic(path, exception.Message));
                }
            }
        }

        diagnostics = problems;
        return plans.OrderBy(item => item.Revision).ToArray();
    }

    private string PlanDirectory(GameTitle game, string trackName) =>
        SafeNames.ResolveUnderRoot(
            _layout.PreparationsDirectory,
            SafeNames.SanitizeSegment(GameNames.Display(game)),
            SafeNames.SanitizeSegment(trackName));
}
