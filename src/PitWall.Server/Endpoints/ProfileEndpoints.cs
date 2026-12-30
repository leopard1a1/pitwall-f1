using PitWall.Contracts;
using PitWall.Engine;
using PitWall.Server.Profiles;
using PitWall.Server.Security;
using PitWall.Storage;

namespace PitWall.Server.Endpoints;

public static class ProfileEndpoints
{
    public static void MapProfileEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/profile", (GameTitle game, string? wet, PlayerProfileService profiles) =>
        {
            bool? filter = null;
            if (!string.IsNullOrWhiteSpace(wet) && !string.Equals(wet, "all", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(wet, "wet", StringComparison.OrdinalIgnoreCase))
                {
                    filter = true;
                }
                else if (string.Equals(wet, "dry", StringComparison.OrdinalIgnoreCase))
                {
                    filter = false;
                }
                else if (bool.TryParse(wet, out var parsed))
                {
                    filter = parsed;
                }
                else
                {
                    throw new ApiProblemException(400, "PROFILE_FILTER_INVALID", "干湿筛选只能使用 dry、wet 或 all。", "请重新选择筛选条件。");
                }
            }

            return Results.Ok(profiles.Get(game, filter));
        });

        app.MapPost("/api/v1/profile/clear", async (
            HttpContext context,
            PlayerProfileService profiles) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<ClearDriverProfileRequest>(context);
            if (!request.Confirmed)
            {
                throw new ApiProblemException(400, "CONFIRMATION_REQUIRED", "清空画像需要明确确认。", "请确认只清除计算画像，历史比赛与偏好保留。");
            }

            return Results.Ok(profiles.Clear(request.Game));
        }).RequireCapability(Capability.ClearDriverProfile);

        app.MapGet("/api/v1/profile/preferences", (GameTitle game, PlayerProfileService profiles) =>
            Results.Ok(profiles.GetPreference(game)));

        app.MapPut("/api/v1/profile/preferences", async (
            HttpContext context,
            PlayerProfileService profiles) =>
        {
            var request = await ApiEndpointHelpers.ReadJsonAsync<UpdateDriverPreferenceRequest>(context);
            try
            {
                return Results.Ok(profiles.SavePreference(request.Game, request.Revision, request.RiskAppetite, request.Priority));
            }
            catch (ArgumentOutOfRangeException exception)
            {
                throw new ApiProblemException(400, "PREFERENCE_INVALID", exception.Message, "请选择页面提供的偏好选项。");
            }
            catch (PreferenceConflictException exception)
            {
                throw new ApiProblemException(409, "PREFERENCE_CONFLICT", exception.Message, "请刷新偏好后重新提交。");
            }
        }).RequireCapability(Capability.WriteNonDestructive);
    }
}
