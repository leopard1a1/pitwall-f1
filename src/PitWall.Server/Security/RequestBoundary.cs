using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PitWall.Server.Security;

public sealed class RequestBoundary
{
    private readonly HashSet<string> _allowedHostNames;

    public RequestBoundary(PitWallServerOptions options)
    {
        _allowedHostNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "localhost",
            "127.0.0.1",
            "::1",
            Environment.MachineName,
        };

        foreach (var hostName in options.AdditionalAllowedHostNames)
        {
            _allowedHostNames.Add(NormalizeHost(hostName));
        }

        foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up)
            {
                continue;
            }

            foreach (var unicast in networkInterface.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                {
                    _allowedHostNames.Add(NormalizeHost(unicast.Address.ToString()));
                }
            }
        }
    }

    public bool IsValidHost(HttpContext context)
    {
        var request = context.Request;
        var hostName = NormalizeHost(request.Host.Host);
        if (!_allowedHostNames.Contains(hostName))
        {
            return false;
        }

        return request.Host.Port.HasValue && request.Host.Port.Value == context.Connection.LocalPort;
    }

    public bool IsValidOrigin(HttpContext context)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (string.IsNullOrWhiteSpace(origin) ||
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            uri.Scheme != context.Request.Scheme)
        {
            return false;
        }

        var originHost = NormalizeHost(uri.Host);
        var requestHost = NormalizeHost(context.Request.Host.Host);
        return string.Equals(originHost, requestHost, StringComparison.OrdinalIgnoreCase) &&
               uri.Port == context.Connection.LocalPort &&
               _allowedHostNames.Contains(originHost);
    }

    private static string NormalizeHost(string host) =>
        host.Trim().TrimStart('[').TrimEnd(']').TrimEnd('.');
}

