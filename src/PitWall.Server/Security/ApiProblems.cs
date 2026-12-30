using PitWall.Contracts;

namespace PitWall.Server.Security;

public sealed class ApiProblemException(
    int statusCode,
    string code,
    string message,
    string nextAction) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public string NextAction { get; } = nextAction;
}

public static class RequestCorrelation
{
    public static string Get(HttpContext context) =>
        context.Items.TryGetValue("pitwall.correlationId", out var value) && value is string id
            ? id
            : context.TraceIdentifier;
}

public static class ApiProblems
{
    public static ApiError For(HttpContext context, string code, string message, string nextAction) =>
        new(code, message, nextAction, RequestCorrelation.Get(context));

    public static IResult Result(
        HttpContext context,
        int statusCode,
        string code,
        string message,
        string nextAction) =>
        Results.Json(
            For(context, code, message, nextAction),
            statusCode: statusCode);
}

