using PitWall.Contracts;
using PitWall.Core;
using PitWall.Engine;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class SetupTestEndpoints
{
    public static void MapSetupTestEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/setup-tests", (
            GameTitle? game,
            string? track,
            string? setupId,
            SetupTestRecordStore records) =>
        {
            var all = records.List(out var diagnostics);
            var filtered = all.Where(record =>
                (game is null || record.Setup.Game == game) &&
                (string.IsNullOrWhiteSpace(track) || string.Equals(record.Setup.TrackName, track, StringComparison.Ordinal)) &&
                (string.IsNullOrWhiteSpace(setupId) || string.Equals(record.Setup.SetupId, setupId, StringComparison.Ordinal)));
            return Results.Ok(new SetupTestHistoryDto(
                filtered.ToArray(),
                diagnostics.Select(item => item.Message).ToArray()));
        });

        app.MapPost("/api/v1/setup-tests", async (
            HttpContext context,
            SetupStore setups,
            SetupTestRecordStore records,
            IDataClock clock) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<CreateSetupTestRecordRequest>(context);
            Validate(request);
            var versions = setups.List(request.Game, request.TrackName, out _);
            var source = versions.SingleOrDefault(item => item.Id == request.SetupVersionId)
                ?? throw new ApiProblemException(
                    404,
                    "SETUP_VERSION_NOT_FOUND",
                    "未找到要记录测试的调教版本。",
                    "请刷新调教库并重新选择已保存的版本。");
            var snapshot = new SetupTestSetupSnapshotDto(
                source.Game,
                source.TrackName,
                source.SetupId,
                source.Id,
                source.VersionNumber,
                source.CatalogVersion,
                source.Analysis?.ModelVersion,
                source.IsWet,
                source.Orientation,
                ObjectiveOf(source),
                source.Suggestions
                    .Where(item => item.Value is not null)
                    .ToDictionary(item => item.Parameter.ToString(), item => item.Value!.Value));
            var now = clock.UtcNow;
            var record = new SetupTestRecordDto(
                Guid.CreateVersion7().ToString("N"),
                now,
                snapshot,
                request.Weather,
                request.AirTemperatureC,
                request.TrackTemperatureC,
                request.LapTimeMs,
                request.FeedbackBalance,
                request.FeedbackBrakingStability,
                request.FeedbackTraction,
                string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                request.IncludeInCalibration,
                false);
            try
            {
                return Results.Ok(records.Save(record));
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "SETUP_TEST_SAVE_CONFLICT",
                    exception.Message,
                    "请刷新测试记录后重试，不覆盖已有记录。");
            }
        }).RequireCapability(Capability.ManageSetupTests);

        app.MapDelete("/api/v1/setup-tests/{recordId}", (
            string recordId,
            SetupTestRecordStore records,
            SetupTestDeletionAuditLog audit,
            IDataClock clock) =>
        {
            var all = records.List(out _);
            var target = all.SingleOrDefault(record => string.Equals(record.Id, recordId, StringComparison.Ordinal))
                ?? throw new ApiProblemException(
                    404,
                    "SETUP_TEST_RECORD_NOT_FOUND",
                    "未找到要删除的调教测试记录。",
                    "请刷新测试记录后重试。");
            try
            {
                records.Delete(target);
            }
            catch (SessionWriteException exception)
            {
                throw new ApiProblemException(
                    409,
                    "SETUP_TEST_DELETE_CONFLICT",
                    exception.Message,
                    "请刷新测试记录后重新确认要删除的记录。");
            }

            var now = clock.UtcNow;
            audit.Append(new SetupTestDeletionAuditEntry(
                now,
                target.Id,
                target.Setup.Game.ToString(),
                target.Setup.TrackName,
                target.Setup.SetupId,
                target.Setup.SetupVersionId,
                target.LapTimeMs,
                target.IncludeInCalibration));
            return Results.Ok(new SetupTestRecordDeletedDto(
                target.Id,
                target.Weather,
                target.LapTimeMs,
                now,
                audit.LogPath));
        }).RequireCapability(Capability.ManageSetupTests);
    }

    private static void Validate(CreateSetupTestRecordRequest request)
    {
        if (!Enum.IsDefined(request.Game) ||
            !Enum.IsDefined(request.Weather) ||
            string.IsNullOrWhiteSpace(request.SetupVersionId) ||
            string.IsNullOrWhiteSpace(request.TrackName) ||
            !TrackCatalog.IsCatalogTrack(request.Game, request.TrackName) ||
            request.LapTimeMs == 0 ||
            request.LapTimeMs > 3_600_000 ||
            request.FeedbackBalance is < -2 or > 2 ||
            request.FeedbackBrakingStability is < -2 or > 2 ||
            request.FeedbackTraction is < -2 or > 2 ||
            request.AirTemperatureC is < -50 or > 80 ||
            request.TrackTemperatureC is < -50 or > 100 ||
            (request.Note?.Length ?? 0) > 1000)
        {
            throw new ApiProblemException(
                400,
                "SETUP_TEST_INVALID",
                "测试记录字段无效或数值越界。",
                "请检查圈速、天气、温度和反馈评分后重试。");
        }
    }

    private static SetupObjective ObjectiveOf(SetupVersion version)
    {
        if (version.Analysis is not null)
        {
            return version.Analysis.Objective;
        }

        if (version.IsWet)
        {
            return SetupObjective.WetStability;
        }

        return string.Equals(version.Orientation, "Qualifying", StringComparison.OrdinalIgnoreCase)
            ? SetupObjective.QualifyingPace
            : SetupObjective.RaceBalance;
    }
}
