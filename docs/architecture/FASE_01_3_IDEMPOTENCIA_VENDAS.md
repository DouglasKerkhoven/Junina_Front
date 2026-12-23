# Fase 1.3 — Idempotência de vendas no cliente

## Fluxo

A cesta `/vendas` e a venda individual `/itens/baixa/{id}` usam `VendaAttemptManager`. Antes de enviar, o manager salva em sessionStorage uma tentativa com UUID, corpo de venda imutável e estado. O serviço envia o UUID no header `Idempotency-Key`; o corpo continua contendo somente forma de pagamento e itens/quantidades.

Uma falha de rede, timeout ou resposta HTTP diferente de 400/404/409 mantém a tentativa e habilita reenvio usando o mesmo UUID e corpo. As respostas 400, 404 e 409 são tratadas como definitivas. A cesta só limpa os campos após resposta de sucesso. A venda individual só mostra confirmação após resposta de sucesso. Se a limpeza do storage falhar após sucesso, a interface avisa; reenvio da mesma chave continua seguro no backend.

Ao abrir a página, o cliente recupera a tentativa depois do primeiro render (quando JS interop está disponível). Com tentativa em aberto, uma nova venda fica bloqueada. Tentativa rejeitada definitivamente pode ser descartada pelo operador antes de iniciar outra.

## Persistência e limites

O estado usa `sessionStorage`, por aba/sessão do navegador, sem adicionar pacote. Não é uma fila offline durável e não sincroniza dispositivos. Limpar os dados do navegador pode remover a tentativa. Sem autenticação nesta fase, o estado não é associado a uma identidade autenticada.

## Testes e CI

Os testes de `VendasService` verificam uma única requisição por venda, contrato JSON sem total calculado no cliente, header UUID e mensagens de erro do backend. O projeto de teste existente foi preservado. O run 32 do GitHub Actions para o commit `286d5043660add7b6e130a7090eb71639c168296` concluiu com sucesso: restore, build Release e 8 testes passaram, incluindo dois testes do ciclo do gerenciador (reenvio com a mesma chave após resultado incerto e limpeza após conflito definitivo). O build manteve o aviso CS8602 preexistente em `Components/Itens.razor` linha 65.

## Pendências operacionais

- Monitorar a conclusão do GitHub Actions para o commit final.
- Repetir o build/teste após qualquer correção apontada pelo pipeline.
- Conferir especialmente persistência/reenvio e as duas telas antes de considerar a fase concluída.
