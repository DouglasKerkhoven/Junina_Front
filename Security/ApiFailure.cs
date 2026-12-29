using System.Net;

namespace curitibano.blazor.junino.Security;

public static class ApiFailure
{
    public static string Message(Exception exception) => exception switch
    {
        SessionExpiredException => "Sua sessão expirou. Renove a sessão para continuar.",
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => "Sua sessão expirou. Renove a sessão para continuar.",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => "Você não tem permissão para esta operação.",
        _ => "Não foi possível concluir a operação. Tente novamente."
    };
}
