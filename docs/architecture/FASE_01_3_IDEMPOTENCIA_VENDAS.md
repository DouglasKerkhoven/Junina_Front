# Fase 1.3 — Idempotência de vendas no cliente

## Fluxo

A cesta `/vendas` e a venda individual `/itens/baixa/{id}` usam `VendaAttemptManager`. Antes de enviar, o manager salva em sessionStorage uma tentativa com UUID, corpo de venda imutável e estado. O serviço envia o UUID no header `Idempotency-Key`; o corpo continua contendo somente forma de pagamento e itens/quantidades.

Uma falha de rede, timeout ou resposta HTTP diferente de 400/404/409 mantém a tentativa e habilita reenvio usando o mesmo UUID e corpo. Na revisão final, o botão de reenvio individual foi corrigido para depender apenas de carregamento do storage e estado de envio; a presença da tentativa recuperável não o desabilita. O botão de confirmação de nova venda permanece bloqueado com tentativa pendente, inclusive na cesta. As respostas 400, 404 e 409 são tratadas como definitivas. A cesta só limpa os campos após resposta de sucesso. A venda individual só mostra confirmação após resposta de sucesso. Se a limpeza do storage falhar após sucesso, a interface avisa; reenvio da mesma chave continua seguro no backend.

Ao abrir a página, o cliente recupera a tentativa depois do primeiro render (quando JS interop está disponível). Com tentativa em aberto, uma nova venda fica bloqueada. Tentativa rejeitada definitivamente pode ser descartada pelo operador antes de iniciar outra.

## Persistência e limites

O estado usa `sessionStorage`, por aba/sessão do navegador, sem adicionar pacote. Não é uma fila offline durável e não sincroniza dispositivos. Limpar os dados do navegador pode remover a tentativa. Sem autenticação nesta fase, o estado não é associado a uma identidade autenticada.

## Testes e CI

Os testes de `VendasService` verificam uma única requisição por venda, contrato JSON sem total calculado no cliente, header UUID e mensagens de erro do backend. O projeto de teste existente foi preservado. Frontend CI run 33 aprovou restore, build Release e 8 testes: [workflow 33](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/51386117112). Os testes cobrem 503 seguido de retry com a mesma chave e corpo, falha de conexão seguida de retry, rejeições 400/404/409 e regressão do botão de reenvio individual. Backend CI run 44 aprovou restore, build Release e testes: [workflow 44](https://github.com/DouglasKerkhoven/Junina/actions/runs/51385308295). O build frontend manteve o aviso CS8602 preexistente em `Components/Itens.razor` linha 65.

## Limitações do sessionStorage

O armazenamento é por sessão/aba no navegador. Não sincroniza dispositivos nem oferece fila offline durável; encerrar a sessão ou limpar dados do site pode apagar a tentativa. O backend continua protegendo repetição pelo UUID caso uma tentativa seja reenviada.

## Pendências operacionais

- A migration continua pendente de procedimento operacional: backup verificado, validação em homologação e janela aprovada antes de produção.
- Os pipelines dos commits desta correção final precisam terminar antes de confirmar a validação final.
