using curitibano.blazor.junino.Security;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class BrowserOriginTests
{
    [Theory]
    [InlineData("https://app.test:7443", true)]
    [InlineData("https://APP.test:7443", true)]
    [InlineData("https://other.test:7443", false)]
    [InlineData("http://app.test:7443", false)]
    [InlineData("https://app.test:7444", false)]
    [InlineData("https://user@app.test:7443", false)]
    [InlineData("https://app.test:7443/path", false)]
    [InlineData("https://app.test:7443?x=1", false)]
    [InlineData("", false)]
    [InlineData("null", false)]
    public void WebSocketOriginMustMatchTheRequest(string origin, bool allowed)
        => Assert.Equal(allowed, BrowserOrigin.IsSameOrigin("https", new HostString("app.test", 7443), origin));
}
