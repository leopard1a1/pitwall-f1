using System.Net;
using System.Net.Http.Json;
using PitWall.Contracts;
using PitWall.Core;
using PitWall.Server.Hosting;
using PitWall.Storage;

namespace PitWall.Server.Tests;

public sealed class HostDataDirectoryApiTests
{
    [Fact]
    public async Task Host_data_directory_info_reports_real_usage_and_open_uses_only_server_owned_root()
    {
        var opener = new RecordingOpener();
        await using var host = await ServerTestHost.StartAsync(
            configure: services => services.AddSingleton<IDataDirectoryOpener>(opener));
        await host.ConfirmAsync();
        var bootstrap = await host.GetBootstrapAsync();
        var origin = host.BaseUri.GetLeftPart(UriPartial.Authority);
        var setupDirectory = Path.Combine(host.DataRoot, "调教方案", "测试链");
        Directory.CreateDirectory(setupDirectory);
        var payload = new byte[512];
        Array.Fill(payload, (byte)7);
        await File.WriteAllBytesAsync(Path.Combine(setupDirectory, "v0001.json"), payload);

        var info = await host.Client.GetFromJsonAsync<DataDirectoryInfoDto>(
            "/api/v1/host/data-directory",
            PitWallJson.Options);
        Assert.NotNull(info);
        Assert.Equal(Path.GetFullPath(host.DataRoot), info!.DataRoot);
        Assert.True(info.TotalFiles >= 1);
        Assert.True(info.TotalBytes >= payload.Length);
        Assert.Empty(info.Diagnostics);
        var setupUsage = Assert.Single(info.Directories, item => item.Name == "调教方案");
        Assert.True(setupUsage.Files >= 1);
        Assert.True(setupUsage.Bytes >= payload.Length);
        Assert.Contains(info.Directories, item => item.Name == "（根目录文件）");

        using var request = HttpTestExtensions.CreateJsonRequest(
            HttpMethod.Post,
            "/api/v1/host/data-directory/open",
            new { },
            bootstrap.CsrfToken,
            origin);
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var opened = await response.Content.ReadFromJsonAsync<OpenDataDirectoryResultDto>(PitWallJson.Options);
        Assert.True(opened!.Accepted);
        Assert.Equal(Path.GetFullPath(host.DataRoot), opened.DataRoot);
        Assert.Equal(Path.GetFullPath(host.DataRoot), opener.OpenedDirectory);
    }

    private sealed class RecordingOpener : IDataDirectoryOpener
    {
        public string? OpenedDirectory { get; private set; }

        public void Open(string directory) => OpenedDirectory = Path.GetFullPath(directory);
    }
}
