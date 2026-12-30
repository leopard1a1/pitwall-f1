namespace PitWall.Server.Security;

public sealed class CapabilityFilter(Capability capability) : IEndpointFilter
{
    private readonly Capability _capability = capability;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var policy = http.RequestServices.GetRequiredService<IAccessPolicy>();
        if (!policy.IsAllowed(_capability, policy.IsHost(http)))
        {
            return ApiProblems.Result(
                http,
                403,
                "HOST_ONLY",
                $"{CapabilityNames.For(_capability)}只允许在运行 PitWall 的主机上执行。",
                "请在本机浏览器中打开 PitWall 后再试。");
        }

        return await next(context);
    }
}

public sealed record CapabilityMetadata(Capability Capability);

public static class CapabilityEndpointExtensions
{
    public static RouteHandlerBuilder RequireCapability(
        this RouteHandlerBuilder builder,
        Capability capability)
    {
        builder.WithMetadata(new CapabilityMetadata(capability));
        return builder.AddEndpointFilter(new CapabilityFilter(capability));
    }
}
