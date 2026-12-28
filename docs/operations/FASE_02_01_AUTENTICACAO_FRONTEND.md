# Fase 2.0.1 — Autenticação do frontend

O Blazor Interactive Server usa OIDC com authorization code e PKCE. O servidor encaminha o access token da sessão apenas à API configurada. Tokens permanecem no cache do servidor e não são incluídos no cookie de autenticação. O logout remove a sessão local. O logout no provedor de identidade depende da política de SSO.

## Configuração

Fornecer Authentication:Authority, Authentication:ClientId, Authentication:ClientSecret e Authentication:ApiScope por configuração segura. Configurar URL_JUNINA_API com a URL HTTPS da API. Registrar /signin-oidc como retorno no provedor. HTTP de loopback exige Development e, para metadados OIDC, Authentication:AllowHttpMetadata explícito. Não versionar credenciais.

A sessão expira quando o token expira ou o cache é removido. Usar Renovar sessão para autenticar novamente. O cache é local ao processo. Instalações com múltiplas instâncias exigem desenho de armazenamento compartilhado e proteção de chaves.

## Homologação

Os testes automatizados verificam o encaminhamento do token da sessão correta, o bloqueio de destinos externos e a recusa de sessões removidas ou expiradas. Em ambiente isolado, validar login OIDC, acesso às telas de itens e vendas, relatórios, logout e expiração. Os testes locais não substituem a homologação com o provedor.

A API exige token válido. A autorização por tenant e função continua dependente de fases posteriores. Manter o ambiente restrito durante a transição e coordenar rollback dos dois aplicativos.
