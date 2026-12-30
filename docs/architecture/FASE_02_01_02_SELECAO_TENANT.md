# Seleção experimental de tenant

O Blazor Server habilita o seletor apenas em Homologation com TenantContext:Enabled. O circuito consulta GET /api/tenants/me e confirma cada seleção em GET /api/tenants/context com X-Tenant-Id. Um vínculo é selecionado automaticamente após confirmação. Vários vínculos exigem escolha explícita. Sem vínculo, o acesso fica indisponível.

```mermaid
stateDiagram-v2
    [*] --> Consultando
    Consultando --> Seletor: vários vínculos
    Consultando --> Validando: vínculo único
    Seletor --> Validando: escolha
    Validando --> Ativo: API confirma
    Validando --> Indisponivel: falha ou negação
    Ativo --> Validando: troca
```

TenantSelectionState é scoped por circuito. A troca limpa o contexto anterior, cancela consultas e incrementa uma geração para ignorar respostas atrasadas. Logout e troca de identidade invalidam a seleção. A navegação revalida vínculos. O bearer permanece no servidor e nenhum vínculo é salvo no navegador.

O seletor não altera permissões comerciais nem transfere vendas pendentes. As rotas comerciais existentes continuam globais e a interface informa essa limitação. A autorização de recursos por tenant depende de fases futuras.

## Evidências

TenantSelectionTests cobre seleção única e múltipla, negação, troca, resposta atrasada, revogação, falha, logout e circuitos independentes. O laboratório integrado verifica a interface com OIDC real. A revisão independente e o CI final são necessários para aceite.

