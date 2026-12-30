using System.Net;

namespace curitibano.blazor.junino.Service;

public sealed class VendaApiException : Exception
{
    public VendaApiException(
        string message,
        HttpStatusCode? statusCode = null,
        bool resultadoIncerto = false,
        Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ResultadoIncerto = resultadoIncerto;
    }

    public HttpStatusCode? StatusCode { get; }
    public bool ResultadoIncerto { get; }
}
