using curitibano.blazor.junino.Security;
using Xunit;

namespace curitibano.blazor.junino.Tests;

public sealed class CircuitBearerDestinationTests
{
    [Theory]
    [InlineData("https://api.test/base/api/item", true)]
    [InlineData("https://api.test/base", true)]
    [InlineData("https://api.test/base/api/item?x=1", true)]
    [InlineData("https://other.test/base/api/item", false)]
    [InlineData("https://api.test:444/base/api/item", false)]
    [InlineData("http://api.test/base/api/item", false)]
    [InlineData("https://api.test/other", false)]
    [InlineData("https://api.test/base-other/api/item", false)]
    [InlineData("https://user:pass@api.test/base/api/item", false)]
    [InlineData("https://@api.test/base/api/item", false)]
    [InlineData("https://api.test/base/../other", false)]
    [InlineData("https://api.test/base/a/../api/item", false)]
    [InlineData("https://api.test/base/%2e%2e/other", false)]
    [InlineData("https://api.test/base/%252e%252e/other", false)]
    [InlineData("https://api.test/base/a%2fb", false)]
    [InlineData("https://api.test/base/a%5cb", false)]
    [InlineData("https://api.test/base//api/item", false)]
    [InlineData("https://api.test/base/api/item#fragment", false)]
    public void OnlyExplicitBasePathIsAuthorized(string target, bool expected)
    {
        Assert.Equal(expected, CircuitBearerHandler.IsAuthorizedTarget(
            new Uri("https://api.test/base/"), new Uri(target)));
    }

    [Fact]
    public async Task RelativeTraversalCannotSendTokenOutsideBase()
    {
        using var transport = CircuitBearerHandler.CreateTransport();
        Assert.False(transport.AllowAutoRedirect);
        using var client = new HttpClient(new RejectBeforeSendHandler())
        {
            BaseAddress = new Uri("https://api.test/base/")
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("../outside"));
    }

    private sealed class RejectBeforeSendHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!CircuitBearerHandler.IsAuthorizedTarget(new Uri("https://api.test/base/"), request.RequestUri))
                throw new InvalidOperationException("Rejected");
            throw new Exception("The request must not be forwarded.");
        }
    }
}
