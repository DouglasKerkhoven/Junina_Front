# Fase 2.0.1-H — Homologação do frontend

## Configuração e ambiente

O ambiente reproduzível reside em homologation/ no repositório backend. Usa Keycloak exclusivamente para homologação, sem decisão de fornecedor comercial. Consultar o procedimento e os resultados no documento FASE_02_01_H_HOMOLOGACAO_OIDC.md do backend.

O frontend usa Authentication:Authority, ClientId, ClientSecret, ApiScope e URL_JUNINA_API. O cliente OIDC é confidencial, usa authorization code com PKCE e retorna por /signin-oidc. As credenciais são geradas em arquivo local ignorado pelo Git.

## Sessão e proteção de tokens

O cookie contém identidade e identificador de sessão protegido. Access e refresh tokens são retirados das propriedades antes de emitir o cookie. O access token fica em memória no servidor até sua expiração, com margem de 30 segundos. O frontend não grava tokens em localStorage ou sessionStorage. O logout remove a sessão local, inclusive para outros circuitos que consultem o mesmo cache. O SSO do provedor permanece ativo. Um pedido já enviado pode terminar após o logout.

O CircuitBearerHandler compara protocolo, host, porta e segmentos do caminho autorizado. Recusa credenciais na URI, fragmentos, caminhos ambíguos e codificações de caminho. O transporte não segue redirecionamentos. A sessão expirada exige nova autenticação. Reiniciar o processo elimina o cache e exige novo login. Múltiplas instâncias precisam de armazenamento e proteção de chaves compartilhados, ainda fora do escopo.

## Vendas pendentes

A tentativa é identificada por emissor e sujeito autenticados. O armazenamento de sessão usa uma chave derivada da identidade e a tentativa contém a mesma identidade. O reenvio exige correspondência e preserva a chave de idempotência e o corpo original. Outro usuário não reenvia a tentativa. Uma tentativa antiga sem identidade exige reconciliação manual antes da remoção do registro legado. Fechar a aba pode eliminar o sessionStorage, que não é armazenamento durável.

## Validação

Os testes de destino, isolamento de identidade e reenvio são executados pelo CI do frontend. Os testes reais de navegador e OIDC são executados no workflow de homologação do backend. Consultar as evidências sanitizadas da execução correspondente ao commit, inclusive os cenários não executados. A autorização comercial por empresa permanece fora deste escopo.

## Evidências e limitações

O [CI do frontend](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/52380993485) aprovou 39 testes no commit a5623aa20a2580083d4ecf9a531df06f123275d0. A [homologação real](https://github.com/DouglasKerkhoven/Junina/actions/runs/52386891553) aprovou 14 cenários agrupados de navegador e 15 de integração OIDC.

A troca de operador no teste usa logins reais em contextos novos e instala somente o cookie local obtido no contexto da aba sob teste. Isso verifica o isolamento da tentativa pendente no mesmo sessionStorage. O encerramento global de SSO não foi homologado. A renovação explícita solicita prompt=login. O indicador data-interactive do layout permite aguardar o circuito Blazor nos testes.

A dependência transitiva Microsoft.Bcl.Cryptography foi fixada em 10.0.16 conforme o [advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg). O CI posterior deve ser consultado para o commit documental atual.
