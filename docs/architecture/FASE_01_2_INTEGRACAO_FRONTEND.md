# Fase 1.2 — Integração do frontend com o serviço de vendas

## Situação inicial

- Branch: `feature/fase-00-baseline`.
- Commit remoto inicial consultado: `7d5f782f52d249c3209dd6386748434d291a616c`.
- Baseline CI do frontend: [run 51356123279](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/51356123279) concluiu restore e build Release com sucesso.
- Não há checkout local disponível nesta sessão; não foi possível verificar `git status` local. Nenhuma alteração existente foi descartada.
- O contrato backend foi conferido na branch `feature/fase-00-baseline`: `POST /api/vendas`, body com `formaId` e `itens[{itemId, quantidade}]`, respostas 200/400/404/409. Nenhum arquivo backend foi alterado nesta fase.

## Serviço e contrato

Criado `RegistrarVendaAsync` em `VendasService`, usando o `HttpClient` registrado e o caminho relativo `api/vendas`.

DTOs próprios:

```json
{
  "formaId": 2,
  "itens": [
    { "itemId": 1, "quantidade": 2 },
    { "itemId": 3, "quantidade": 1 }
  ]
}
```

O cliente não envia preço ou total. O servidor continua responsável por preço, estoque e persistência. `VendasService` verifica status HTTP; lê e preserva o campo `error` retornado pelo backend; mapeia 400, 404 e 409 para mensagens em português quando não há corpo utilizável; converte falha de conexão/timeout em mensagem segura sem stack trace ou detalhe interno.

As consultas e chamadas de `ItemService` também usam caminhos relativos ao `BaseAddress`. A configuração usa `URL_JUNINA_API` canônica, aceita a chave antiga com barra como compatibilidade e garante barra final para resolução de URLs relativas. O padrão local continua `http://localhost:5000/`.

## Tela de cesta — `Components/Vendas.razor`

- Remove chamadas por item a `ItemService.DarBaixa` e o comando local antigo.
- Inclui seleção obrigatória das quatro formas de pagamento e estado inicial sem opção escolhida.
- Constrói uma lista com todos os itens cuja quantidade é maior que zero e envia a cesta toda numa única chamada.
- Rejeita cesta vazia, quantidades negativas e forma não selecionada antes de enviar. Quantidade zero significa item não selecionado.
- Desabilita inputs e botão e exibe indicador durante envio; uma guarda impede reentrada por clique duplicado.
- Só mostra confirmação e limpa cesta/pagamento depois de resposta de sucesso do POST.
- Em falha de venda, exibe a mensagem e mantém quantidades e pagamento para correção/reenvio.
- Após sucesso, consulta os itens novamente. Falha dessa atualização gera aviso separado: a venda continua indicada como registrada e não é apresentada como falha de registro.

## Tela individual — `Components/ItemBaixa.razor`

- Oferece as quatro formas de pagamento sem valor padrão válido.
- Valida quantidade maior que zero e menor ou igual ao estoque exibido.
- Envia uma lista com apenas um item pelo mesmo `VendasService.RegistrarVendaAsync`.
- Não chama mais o endpoint legado `PATCH /api/item/baixa` nem envia `FormaId = 0`.
- Em erro, permanece na tela, mostra mensagem e não confirma/navega.
- Após resposta de sucesso, apresenta confirmação, tenta atualizar o item e disponibiliza navegação para `/itens`. Se o refresh falhar, mostra aviso distinto da confirmação da venda.

## Testes e validação

Foi criado o projeto `Junina_Front.Tests` com seis casos de serviço:

1. contrato da venda individual, método POST e caminho relativo;
2. cesta com várias linhas numa única requisição;
3. preservação da mensagem do backend para HTTP 400, 404 e 409 (três casos);
4. falha de conexão convertida em mensagem segura.

A solução passou restore e build Release, e os **6 testes passaram (0 falhos, 0 ignorados)** no [run 51379654003](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/51379654003), commit `f05c312c048c5dfaf4e7a0eea25eb1a8004e6bec`. O build tem um warning CS8602 em `Components/Itens.razor:65`, arquivo não alterado nesta fase.

Não foram adicionados testes automatizados de componentes. A limitação é a ausência prévia de infraestrutura de teste de componentes; os testes do serviço cobrem o contrato HTTP sem incluir bUnit ou dependências adicionais. Não houve validação manual da aplicação.

## Roteiro manual reproduzível — não executado nesta fase

1. Iniciar uma API de desenvolvimento com dados de teste e iniciar o frontend com `URL_JUNINA_API` apontando para a URL base da API.
2. Em `/vendas`, preencher quantidades de dois itens, selecionar Pix e confirmar. Verificar no backend uma única chamada POST com as duas linhas; após 200, confirmar a mensagem de sucesso e quantidades atualizadas.
3. Tentar confirmar sem pagamento ou sem quantidades: verificar mensagem de validação e ausência de POST.
4. Simular resposta HTTP 409 para o POST: confirmar mensagem de estoque/conflito, permanência das quantidades e do pagamento, ausência de sucesso e possibilidade de nova tentativa.
5. Em `/itens/baixa/{id}`, tentar quantidade 0, quantidade acima do estoque e pagamento não escolhido; confirmar validações locais.
6. Registrar venda individual com forma válida e resposta 200; verificar confirmação, atualização e navegação acionada para `/itens`. Com respostas 400/404/409, verificar permanência na tela e ausência de confirmação/navegação.
7. Simular POST 200 seguido por falha no GET de atualização; verificar que a UI mantém a confirmação da venda e mostra aviso separado de atualização.

O roteiro requer ambiente de desenvolvimento, API acessível e dados de teste; não foi apresentado como execução real.

## Limitações e pendências

- O frontend não implementa idempotência. Em timeout após envio, o resultado remoto pode ser incerto; a mensagem orienta consultar vendas antes de tentar novamente. Idempotência permanece requisito da Fase 1.3.
- O botão de sucesso individual leva a `/itens` por ação explícita do usuário após a confirmação.
- O endpoint legado ainda existe no backend por compatibilidade, mas as telas alteradas não o usam. `ItemService.DarBaixa` foi removido; o build da solução confirma ausência de referências compiláveis ao método.
- A API continua sem autenticação/autorização efetivas, risco já registrado na Fase 0.2. Esta fase não altera rede, autenticação, multiempresa ou deploy.
