# Fase 2.0.2 — Autorização no frontend

## Consulta e navegação

O frontend consulta GET /api/me/permissions usando o transporte autenticado existente. Não persiste concessões no navegador. O menu, os controles de itens e as páginas de vendas e relatórios refletem as permissões efetivas. A navegação direta também consulta as permissões e exibe acesso negado quando necessário. A API toma a decisão definitiva.

## Sessão e erros

HTTP 401 indica necessidade de renovar a sessão. HTTP 403 apresenta falta de autorização, sem iniciar login automaticamente. Falhas ao consultar permissões deixam a página restrita indisponível. A troca de identidade usa o isolamento de sessão existente e as permissões são consultadas novamente, sem cache compartilhado.

Uma venda pendente mantém sua chave e conteúdo. Respostas 401 e 403 durante o reenvio mantêm a tentativa para reconciliação após recuperação da sessão ou da concessão. Uma recusa não prova que um envio anterior deixou de ser processado.

## Validação e limites

Os testes verificam as respostas do cliente de permissões, mudanças de identidade e preservação de tentativas. A homologação OIDC verifica menus e navegação com usuários fictícios. As formas de pagamento continuam estáticas. Não há autenticação offline nem isolamento multiempresa nesta fase.
