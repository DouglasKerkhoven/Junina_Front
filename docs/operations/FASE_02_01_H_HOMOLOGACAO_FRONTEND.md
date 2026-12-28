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

Os testes de destino, isolamento de identidade e reenvio são executados pelo CI do frontend. Os testes reais de navegador e OIDC são executados no workflow de homologação do backend. Consultar as evidências sanitizadas da execução correspondente ao commit, inclusive os cenários não executados. A aprovação de autenticação por escopo permanece para a Fase 2.0.2.
