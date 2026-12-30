using Microsoft.AspNetCore.Http;

namespace curitibano.blazor.junino.Security;

public static class BrowserOrigin
{
    public static bool IsSameOrigin(string scheme, HostString host, string origin)
    {
        if (string.IsNullOrWhiteSpace(origin) || !host.HasValue ||
            !Uri.TryCreate(origin, UriKind.Absolute, out var candidate) ||
            !Uri.TryCreate($"{scheme}://{host}", UriKind.Absolute, out var request))
            return false;
        return candidate.Scheme is "https" or "http" &&
            candidate.UserInfo.Length == 0 && candidate.AbsolutePath == "/" &&
            candidate.Query.Length == 0 && candidate.Fragment.Length == 0 &&
            string.Equals(candidate.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(candidate.IdnHost, request.IdnHost, StringComparison.OrdinalIgnoreCase) &&
            candidate.Port == request.Port;
    }
}
