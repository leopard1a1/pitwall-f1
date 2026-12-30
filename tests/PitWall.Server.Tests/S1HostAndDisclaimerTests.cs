using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class S1HostAndDisclaimerTests
{
    [Fact]
    public async Task Static_shell_is_available_before_confirmation_and_has_hardening_headers()
    {
        await using var host = await ServerTestHost.StartAsync();

        var root = await host.Client.GetAsync("/");
        var deepLink = await host.Client.GetAsync("/history");
        var asset = await host.Client.GetAsync("/assets/app.js");

        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        Assert.Contains("PITWALL TEST SHELL", await root.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("PITWALL TEST SHELL", await deepLink.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.True(asset.IsSuccessStatusCode);
        Assert.Equal("no-store", root.Headers.CacheControl?.ToString());
        Assert.True(root.Headers.TryGetValues("X-Frame-Options", out var frame));
        Assert.Equal("DENY", Assert.Single(frame));
        Assert.Contains("default-src 'self'", string.Join(" ", root.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        Assert.False(root.Headers.Contains("Server"));
        Assert.Contains("immutable", asset.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    [Fact]
    public async Task Loopback_bootstrap_identifies_host_returns_csrf_and_requires_first_confirmation()
    {
        await using var host = await ServerTestHost.StartAsync();

        var bootstrap = await host.GetBootstrapAsync();

        Assert.True(bootstrap.IsHost);
        Assert.False(string.IsNullOrWhiteSpace(bootstrap.CsrfToken));
        Assert.True(bootstrap.Confirmation.Required);
        Assert.False(bootstrap.Confirmation.Confirmed);
        Assert.Equal("PitWall · F1 工程师台", bootstrap.ProductName);
        Assert.True(bootstrap.HasProductionBrandAssets);
        Assert.Null(bootstrap.Confirmation.AcceptedAt);
    }

    [Fact]
    public async Task Disclaimer_is_readable_before_confirmation_and_contains_complete_text()
    {
        await using var host = await ServerTestHost.StartAsync();

        var response = await host.Client.GetAsync("/api/v1/disclaimer");
        var dto = await response.Content.ReadFromJsonAsync<DisclaimerDto>(PitWallJson.Options);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(dto);
        Assert.Equal(DisclaimerCatalog.Document.Hash, dto.Hash);
        Assert.Equal(4, dto.KeyPoints.Count);
        Assert.Contains("7. 数据与责任", dto.FullText, StringComparison.Ordinal);
        Assert.Contains("PitWall 不会操作游戏", dto.ShortText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Business_api_is_blocked_with_unified_428_envelope_until_host_confirms()
    {
        await using var host = await ServerTestHost.StartAsync();

        var response = await host.Client.GetAsync("/api/v1/host/settings");
        var error = await HttpTestExtensions.ReadErrorAsync(response);

        Assert.Equal((HttpStatusCode)428, response.StatusCode);
        Assert.Equal("DISCLAIMER_NOT_CONFIRMED", error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.NextAction));
        Assert.StartsWith("pw-", error.CorrelationId, StringComparison.Ordinal);
        Assert.Equal(error.CorrelationId, response.Headers.GetValues("X-Correlation-Id").Single());
        Assert.False(File.Exists(new DataDirectoryLayout(host.DataRoot).SettingsFile));
    }

    [Fact]
    public async Task Mutation_requires_origin_and_csrf_before_confirmation_can_succeed()
    {
        await using var host = await ServerTestHost.StartAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var body = new ConfirmDisclaimerRequest(DisclaimerCatalog.Version, DisclaimerCatalog.Document.Hash);

        using var noCsrf = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/disclaimer/confirm",
            body,
            origin: host.BaseUri.GetLeftPart(UriPartial.Authority));
        var noCsrfResponse = await host.Client.SendAsync(noCsrf);
        Assert.Equal(HttpStatusCode.Forbidden, noCsrfResponse.StatusCode);
        Assert.Equal("CSRF_REJECTED", (await HttpTestExtensions.ReadErrorAsync(noCsrfResponse)).Code);

        using var noOrigin = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/disclaimer/confirm",
            body,
            csrf: bootstrap.CsrfToken);
        var noOriginResponse = await host.Client.SendAsync(noOrigin);
        Assert.Equal("ORIGIN_NOT_ALLOWED", (await HttpTestExtensions.ReadErrorAsync(noOriginResponse)).Code);

        await host.ConfirmAsync();

        var confirmed = await host.GetBootstrapAsync();
        Assert.True(confirmed.Confirmation.Confirmed);
        Assert.False(confirmed.Confirmation.Required);
        var settings = await host.Client.GetFromJsonAsync<SettingsDto>("/api/v1/host/settings", PitWallJson.Options);
        Assert.Equal(confirmed.Confirmation.AcceptedAt, settings!.DisclaimerAcceptedAt);
    }

    [Fact]
    public async Task Evil_origin_wrong_token_and_unknown_host_are_rejected()
    {
        await using var host = await ServerTestHost.StartAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var body = new ConfirmDisclaimerRequest(DisclaimerCatalog.Version, DisclaimerCatalog.Document.Hash);

        using var evilOrigin = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/disclaimer/confirm",
            body,
            csrf: bootstrap.CsrfToken,
            origin: "http://evil.example");
        var evilResponse = await host.Client.SendAsync(evilOrigin);
        Assert.Equal("ORIGIN_NOT_ALLOWED", (await HttpTestExtensions.ReadErrorAsync(evilResponse)).Code);

        using var badToken = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/disclaimer/confirm",
            body,
            csrf: "not-the-token",
            origin: host.BaseUri.GetLeftPart(UriPartial.Authority));
        var badTokenResponse = await host.Client.SendAsync(badToken);
        Assert.Equal("CSRF_REJECTED", (await HttpTestExtensions.ReadErrorAsync(badTokenResponse)).Code);

        using var badHost = new HttpRequestMessage(HttpMethod.Get, "/api/v1/bootstrap");
        badHost.Headers.Host = $"evil.example:{host.BaseUri.Port}";
        var badHostResponse = await host.Client.SendAsync(badHost);
        Assert.Equal(HttpStatusCode.BadRequest, badHostResponse.StatusCode);
        Assert.Equal("INVALID_HOST", (await HttpTestExtensions.ReadErrorAsync(badHostResponse)).Code);
    }

    [Fact]
    public async Task Stale_disclaimer_hash_cannot_be_confirmed()
    {
        await using var host = await ServerTestHost.StartAsync();
        var bootstrap = await host.GetBootstrapAsync();
        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/disclaimer/confirm",
            new ConfirmDisclaimerRequest("0.9", new string('0', 64)),
            bootstrap.CsrfToken,
            host.BaseUri.GetLeftPart(UriPartial.Authority));

        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("DISCLAIMER_CHANGED", (await HttpTestExtensions.ReadErrorAsync(response)).Code);
        Assert.False((await host.GetBootstrapAsync()).Confirmation.Confirmed);
    }

    [Fact]
    public async Task Host_settings_support_revision_checked_persistence_validation_and_etag()
    {
        await using var host = await ServerTestHost.StartAsync();
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var initialResponse = await host.Client.GetAsync("/api/v1/host/settings");
        var initial = await initialResponse.Content.ReadFromJsonAsync<SettingsDto>(PitWallJson.Options);
        Assert.Equal($"\"settings-{initial!.Revision}\"", initialResponse.Headers.ETag?.Tag);

        using var update = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/settings",
            new UpdateSettingsRequest(
                initial.Revision,
                GameTitle.F1_24,
                8720,
                20779,
                ListenScope.Lan,
                false,
                true,
                new RacePlanThresholds(4, 2, 1.0m, 4, 1.25m)),
            bootstrap.CsrfToken,
            origin);
        var updatedResponse = await host.Client.SendAsync(update);
        var updated = await updatedResponse.Content.ReadFromJsonAsync<SettingsDto>(PitWallJson.Options);
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        Assert.Equal(initial.Revision + 1, updated!.Revision);
        Assert.Equal(8720, updated.WebPort);
        Assert.Equal(20779, updated.TelemetryPort);
        Assert.Equal(GameTitle.F1_24, updated.DefaultGame);
        Assert.Equal(new RacePlanThresholds(4, 2, 1.0m, 4, 1.25m), updated.RacePlanThresholds);
        var persisted = new SettingsRepository(
            new DataDirectoryLayout(host.DataRoot),
            new JsonFileStore(new AtomicFileWriter())).Load();
        Assert.Equal(updated, SettingsContractMapper.ToDto(persisted));

        using var stale = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/settings",
            new UpdateSettingsRequest(initial.Revision, GameTitle.F1_25, 8710, 20778, ListenScope.Loopback, true, false),
            bootstrap.CsrfToken,
            origin);
        var staleResponse = await host.Client.SendAsync(stale);
        Assert.Equal(HttpStatusCode.Conflict, staleResponse.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT", (await HttpTestExtensions.ReadErrorAsync(staleResponse)).Code);

        using var invalid = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/settings",
            new UpdateSettingsRequest(updated.Revision, GameTitle.F1_25, 80, 20778, ListenScope.Loopback, true, false),
            bootstrap.CsrfToken,
            origin);
        var invalidResponse = await host.Client.SendAsync(invalid);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
        var invalidError = await HttpTestExtensions.ReadErrorAsync(invalidResponse);
        Assert.Equal("SETTINGS_INVALID", invalidError.Code);
        Assert.Contains("80", invalidError.Message, StringComparison.Ordinal);

        using var invalidThresholds = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Put,
            "/api/v1/host/settings",
            new UpdateSettingsRequest(
                updated.Revision,
                GameTitle.F1_25,
                8710,
                20778,
                ListenScope.Loopback,
                true,
                false,
                new RacePlanThresholds(TyreAgeTolerance: 21)),
            bootstrap.CsrfToken,
            origin);
        var invalidThresholdsResponse = await host.Client.SendAsync(invalidThresholds);
        Assert.Equal(HttpStatusCode.BadRequest, invalidThresholdsResponse.StatusCode);
        var invalidThresholdsError = await HttpTestExtensions.ReadErrorAsync(invalidThresholdsResponse);
        Assert.Equal("SETTINGS_INVALID", invalidThresholdsError.Code);
        Assert.Contains("轮胎年龄容差", invalidThresholdsError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_exit_command_is_accepted_and_only_reaches_shutdown_on_loopback()
    {
        var shutdown = new RecordingShutdown();
        await using var host = await ServerTestHost.StartAsync(configure: services =>
            services.AddSingleton<PitWall.Server.Hosting.IAppShutdown>(shutdown));
        var bootstrap = await host.GetBootstrapAsync();
        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/system/exit",
            body: new { },
            bootstrap.CsrfToken,
            host.BaseUri.GetLeftPart(UriPartial.Authority));

        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(1, shutdown.Requests);
    }
}
