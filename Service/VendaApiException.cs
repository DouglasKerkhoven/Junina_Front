using System.Net;

namespace curitibano.blazor.junino.Service;

public sealed class VendaApiException : Exception
{
    public VendaApiException(string message, HttpStatusCode? statusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    public HttpStatusCode? StatusCode { get; }
}
