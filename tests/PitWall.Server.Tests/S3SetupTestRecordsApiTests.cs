using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S3SetupTestRecordsApiTests
{
    [Fact]
    public async Task Host_records_three_tests_and_only_later_setup_generation_uses_them_for_calibration()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var request = Request(SamePerformanceState.Enabled) with
        {
            Objective = SetupObjective.RaceBalance,
            Symptoms = [SetupSymptom.LowSpeedUndersteer],
            CurrentValues = CurrentValues(),
            LockedValues = new Dictionary<string, decimal> { ["FrontWing"] = 25m },
        };

        var previewResponse = await SendAsync(host, HttpMethod.Post, "/api/v1/setups/generate", request, bootstrap.CsrfToken, origin);
        var preview = await previewResponse.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        Assert.NotNull(preview!.Analysis);
        Assert.Equal(SetupObjective.RaceBalance, preview.Analysis.Objective);
        Assert.All(preview.Analysis.Metrics, metric => Assert.NotNull(metric.Current));
        Assert.Single(preview.Analysis.Diagnoses);
        Assert.Empty(preview.Analysis.CalibrationSampleIds);

        var saveResponse = await SendAsync(host, HttpMethod.Post, "/api/v1/setups", request, bootstrap.CsrfToken, origin);
        var saved = await saveResponse.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, saveResponse.StatusCode);
        Assert.Equal(1, saved!.VersionNumber);

        var baselineResponse = await SendAsync(
            host,
            HttpMethod.Post,
            "/api/v1/setups/generate",
            request with { SetupId = saved.SetupId },
            bootstrap.CsrfToken,
            origin);
        var baseline = await baselineResponse.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Empty(baseline!.Analysis!.CalibrationSampleIds);

        var created = new List<SetupTestRecordDto>();
        for (var index = 1; index <= 3; index++)
        {
            var createResponse = await SendAsync(
                host,
                HttpMethod.Post,
                "/api/v1/setup-tests",
                new CreateSetupTestRecordRequest(
                    saved.Id,
                    GameTitle.F1_25,
                    "巴林国际赛道",
                    SetupTestWeather.Dry,
                    26,
                    31,
                    (uint)(91_000 + index),
                    0,
                    0,
                    index == 3 ? -1 : 0,
                    $"测试 {index}",
                    true),
                bootstrap.CsrfToken,
                origin);
            Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
            created.Add((await createResponse.Content.ReadFromJsonAsync<SetupTestRecordDto>(PitWallJson.Options))!);
        }

        Assert.Equal(3, created.Count);
        Assert.All(created, record =>
        {
            Assert.Equal(saved.Id, record.Setup.SetupVersionId);
            Assert.Equal("setup-model/2", record.Setup.ModelVersion);
            Assert.Equal(25m, record.Setup.Values["FrontWing"]);
            Assert.False(record.Simulated);
            Assert.True(record.IncludeInCalibration);
        });

        var list = await host.Client.GetFromJsonAsync<SetupTestHistoryDto>(
            $"/api/v1/setup-tests?game=F1_25&track={Uri.EscapeDataString("巴林国际赛道")}&setupId={saved.SetupId}",
            PitWallJson.Options);
        Assert.Equal(3, list!.Records.Count);
        Assert.Empty(list.Diagnostics);

        var calibratedResponse = await SendAsync(
            host,
            HttpMethod.Post,
            "/api/v1/setups/generate",
            request with { SetupId = saved.SetupId },
            bootstrap.CsrfToken,
            origin);
        var calibrated = await calibratedResponse.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options);
        Assert.Equal(3, calibrated!.Analysis!.CalibrationSampleIds.Count);
        Assert.True(calibrated.Analysis.ConfidenceAdjustment > 0m);
        Assert.Equal(baseline.Suggestions.Select(item => item.Value), calibrated.Suggestions.Select(item => item.Value));
        Assert.Equal(25m, calibrated.Suggestions.Single(item => item.Parameter == "FrontWing").Value);
        Assert.True(
            calibrated.Suggestions[0].Confidence >= baseline.Suggestions[0].Confidence);

        var history = await host.Client.GetFromJsonAsync<SetupHistoryDto>(
            $"/api/v1/setups?game=F1_25&track={Uri.EscapeDataString("巴林国际赛道")}",
            PitWallJson.Options);
        var frozen = history!.Versions.Single(version => version.Id == saved.Id);
        Assert.Empty(frozen.Analysis!.CalibrationSampleIds);
        Assert.Equal(saved.Analysis!.ConfidenceAdjustment, frozen.Analysis.ConfidenceAdjustment);
    }

    [Fact]
    public async Task Setup_tests_are_host_only_for_writes_and_deletes_but_remote_can_read_and_bad_inputs_are_rejected()
    {
        await using var host = await ServerTestHost.StartAsync(lanReachable: true);
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var saved = await SaveSetupAsync(host, bootstrap, origin);
        using var remote = host.CreateRemoteClient();
        var remoteBootstrap = await host.GetBootstrapAsync(remote);
        var remoteOrigin = host.RemoteBaseUri!.GetLeftPart(UriPartial.Authority);
        var request = CreateRequest(saved.Id);

        var remotePost = await SendAsync(host, HttpMethod.Post, "/api/v1/setup-tests", request, remoteBootstrap.CsrfToken, remoteOrigin, remote);
        Assert.Equal(HttpStatusCode.Forbidden, remotePost.StatusCode);
        var remoteDelete = await SendAsync(host, HttpMethod.Delete, "/api/v1/setup-tests/not-created", new { }, remoteBootstrap.CsrfToken, remoteOrigin, remote);
        Assert.Equal(HttpStatusCode.Forbidden, remoteDelete.StatusCode);

        var missingId = await SendAsync(
            host,
            HttpMethod.Post,
            "/api/v1/setup-tests",
            request with { SetupVersionId = "missing" },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.NotFound, missingId.StatusCode);
        Assert.Equal("SETUP_VERSION_NOT_FOUND", (await HttpTestExtensions.ReadErrorAsync(missingId)).Code);

        foreach (var bad in new[]
        {
            request with { LapTimeMs = 0 },
            request with { Note = new string('x', 1001) },
            request with { AirTemperatureC = 81 },
            request with { FeedbackTraction = 3 },
        })
        {
            var response = await SendAsync(host, HttpMethod.Post, "/api/v1/setup-tests", bad, bootstrap.CsrfToken, origin);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("SETUP_TEST_INVALID", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
        }

        var createdResponse = await SendAsync(host, HttpMethod.Post, "/api/v1/setup-tests", request, bootstrap.CsrfToken, origin);
        var created = await createdResponse.Content.ReadFromJsonAsync<SetupTestRecordDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, createdResponse.StatusCode);

        var remoteList = await remote.GetFromJsonAsync<SetupTestHistoryDto>(
            $"/api/v1/setup-tests?game=F1_25&track={Uri.EscapeDataString("巴林国际赛道")}",
            PitWallJson.Options);
        Assert.Single(remoteList!.Records);
        Assert.Equal(created!.Id, remoteList.Records[0].Id);

        var deleteResponse = await SendAsync(
            host,
            HttpMethod.Delete,
            $"/api/v1/setup-tests/{created.Id}",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);
        var auditPath = Path.Combine(host.DataRoot, "日志和备份", "logs", "setup-test-deletions.jsonl");
        Assert.True(File.Exists(auditPath));
        Assert.Contains(created.Id, await File.ReadAllTextAsync(auditPath), StringComparison.Ordinal);
        Assert.Empty((await host.Client.GetFromJsonAsync<SetupTestHistoryDto>(
            "/api/v1/setup-tests",
            PitWallJson.Options))!.Records);

        var deleteAgain = await SendAsync(
            host,
            HttpMethod.Delete,
            $"/api/v1/setup-tests/{created.Id}",
            new { },
            bootstrap.CsrfToken,
            origin);
        Assert.Equal(HttpStatusCode.NotFound, deleteAgain.StatusCode);
    }

    private static async Task<SetupVersionDto> SaveSetupAsync(
        ServerTestHost host,
        BootstrapResponse bootstrap,
        string origin)
    {
        var response = await SendAsync(
            host,
            HttpMethod.Post,
            "/api/v1/setups",
            Request(SamePerformanceState.Enabled),
            bootstrap.CsrfToken,
            origin);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupVersionDto>(PitWallJson.Options))!;
    }

    private static CreateSetupTestRecordRequest CreateRequest(string setupVersionId) =>
        new(
            setupVersionId,
            GameTitle.F1_25,
            "巴林国际赛道",
            SetupTestWeather.Damp,
            24,
            29,
            91_245,
            1,
            -1,
            0,
            "带交通的测试圈",
            true);

    private static GenerateSetupRequest Request(SamePerformanceState state) =>
        new(
            GameTitle.F1_25,
            "巴林国际赛道",
            "Race",
            "Balanced",
            false,
            state,
            null,
            null,
            null,
            0,
            0,
            0,
            null,
            new Dictionary<string, decimal>(),
            null);

    private static Dictionary<string, decimal> CurrentValues() => new()
    {
        ["FrontWing"] = 25m,
        ["RearWing"] = 25m,
        ["OnThrottleDifferential"] = 55m,
        ["OffThrottleDifferential"] = 55m,
        ["FrontCamber"] = -3.00m,
        ["RearCamber"] = -1.50m,
        ["FrontToe"] = 0.05m,
        ["RearToe"] = 0.25m,
        ["FrontSuspension"] = 40m,
        ["RearSuspension"] = 13m,
        ["FrontAntiRollBar"] = 6m,
        ["RearAntiRollBar"] = 6m,
        ["FrontRideHeight"] = 40m,
        ["RearRideHeight"] = 40m,
        ["BrakePressure"] = 100m,
        ["FrontBrakeDistributionPercent"] = 56m,
        ["FrontRightTyrePressurePsi"] = 22.7m,
        ["FrontLeftTyrePressurePsi"] = 22.7m,
        ["RearRightTyrePressurePsi"] = 20.3m,
        ["RearLeftTyrePressurePsi"] = 20.3m,
        ["FuelLoadKg"] = 20m,
    };

    private static async Task<HttpResponseMessage> SendAsync(
        ServerTestHost host,
        HttpMethod method,
        string path,
        object body,
        string csrfToken,
        string origin,
        HttpClient? client = null)
    {
        using var request = HttpTestExtensions.CreateJsonRequest(method, path, body, csrfToken, origin);
        return await (client ?? host.Client).SendAsync(request);
    }
}
