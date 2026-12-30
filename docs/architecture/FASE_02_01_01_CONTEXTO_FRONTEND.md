# Contexto multiempresa no frontend

**Estado** Proposta para revisão. O frontend atual é Blazor Server e mantém sessão e bearer no servidor. A seleção de tenant ainda não existe.

## Fluxo futuro

1. Após autenticação, consultar vínculos ativos do usuário na API.
2. Solicitar seleção de tenant quando houver mais de um vínculo. A API valida a associação em cada operação.
3. Mostrar tenant, empresa e estabelecimento ativos de forma visível. Selecionar evento e caixa conforme as permissões.
4. Ao trocar de tenant, interromper operações pendentes, invalidar consultas e caches e recarregar permissões. Revalidar requisições em andamento antes de exibir resultados.
5. Manter tentativas de venda pendentes vinculadas ao tenant e à identidade originais. Exigir reconciliação antes de reenviar em outro contexto.

## Segurança

O estado da interface é uma preferência. O servidor decide o acesso a cada recurso. O bearer continua restrito ao destino autorizado. Circuitos e grupos SignalR devem ser segregados por escopo e revalidados após revogação. O logout e a troca de usuário descartam o estado de apresentação anterior.

## Validação futura

Testar dois usuários e dois tenants com IDs coincidentes, troca durante requisição, revogação de vínculo, cache e navegação direta. Confirmar que respostas antigas não aparecem no novo contexto. A implementação depende de aprovação dos ADRs e das fases 2.1.2 a 2.1.5.
