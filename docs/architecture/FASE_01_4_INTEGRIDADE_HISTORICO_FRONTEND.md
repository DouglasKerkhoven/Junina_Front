# Fase 1.4 — Desativação lógica de itens no frontend

## Implementação

A tela de estoque apresenta a ação **Desativar**. A ação abre confirmação com a descrição do item e informa que o histórico de vendas permanece preservado. Durante a chamada, os botões ficam desabilitados e o modal mostra estado de processamento.

A confirmação usa `ItemService.Desativar(id)`, que envia `DELETE api/item/id/{id}`. HTTP 200 confirma a desativação; só então a tela atualiza a listagem via `GET api/item`. HTTP 404 é apresentado como item ausente. Falha de comunicação e demais erros exibem mensagens distintas. Em falha, o modal e o item permanecem disponíveis para nova tentativa; não há remoção otimista.

## Testes

O projeto `Junina_Front.Tests` testa método, rota DELETE, sucesso HTTP 200, propagação de HTTP 404 e erro HTTP inesperado. Um teste de regressão verifica que a tela chama `Desativar` antes de recarregar a listagem e contém o tratamento de 404.

A validação automatizada do estado visual no navegador não usa bUnit nem dependências extras; a cobertura da tela é uma verificação estática do fluxo. Roteiro manual recomendado: abrir Estoque, iniciar desativação, cancelar e confirmar; conferir descrição, estado “Desativando…”, mensagem de sucesso e desaparecimento somente após resposta da API; repetir com API indisponível e ID inexistente para confirmar que o item permanece e a mensagem apropriada aparece.

## Limitações

A tela não implementa gerenciamento de itens já desativados ou reativação. Não altera o estado `Ativo` diretamente nem toca em vendas históricas. Nenhuma mudança foi feita no backend nesta etapa.
