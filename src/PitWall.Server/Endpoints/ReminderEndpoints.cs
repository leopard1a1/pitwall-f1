using PitWall.Engine;
using PitWall.Server.Security;

namespace PitWall.Server.Endpoints;

public static class ReminderEndpoints
{
    public static void MapReminderEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/reminders", (ReminderEngine engine) => Results.Ok(engine.Snapshot()))
            .RequireCapability(Capability.ViewData);

        app.MapPost("/api/v1/reminders/{id}/ack", (string id, ReminderEngine engine) =>
        {
            var reminder = engine.Acknowledge(id);
            if (reminder is null)
            {
                throw new ApiProblemException(404, "REMINDER_NOT_FOUND", "未找到该提醒。", "请刷新提醒后重试。");
            }

            return Results.Ok(reminder);
        }).RequireCapability(Capability.WriteNonDestructive);
    }
}
