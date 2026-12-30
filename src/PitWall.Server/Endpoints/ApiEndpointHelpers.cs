using System.Text.Json;
using PitWall.Core;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

internal static class ApiEndpointHelpers
{
    public static async Task<T> ReadJsonAsync<T>(HttpContext context)
    {
        if (!context.Request.HasJsonContentType())
        {
            throw new ApiProblemException(
                415,
                "JSON_REQUIRED",
                "写操作只接受同源 JSON 请求。",
                "请刷新页面后重试。");
        }

        try
        {
            return await context.Request.ReadFromJsonAsync<T>(PitWallJson.Options)
                ?? throw new ApiProblemException(
                    400,
                    "BAD_REQUEST",
                    "请求内容为空。",
                    "请刷新页面后重试。");
        }
        catch (JsonException)
        {
            throw new ApiProblemException(
                400,
                "BAD_REQUEST",
                "请求 JSON 格式不正确。",
                "请刷新页面后重试。");
        }
    }

    public static string ValidationNextAction(SettingsValidationException exception) =>
        string.Join("；", exception.Errors.Select(error => $"{error.Field}: {error.Message}"));
}

