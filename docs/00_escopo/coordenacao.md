# Quadro de coordenação

Uma linha por tarefa **em aberto**. Leia no início da sessão e atualize no fim (situação, branch, data).
O que ainda serve de cada tarefa (pendências, achados, como testar) fica em `tarefas/<#>.md`; tarefa feita sai do
quadro (o Git guarda o histórico). Regras no `AGENTS.md` da raiz.

Situação: a fazer · em andamento · pausado · aguardando usuário · pronto p/ revisão · pronto p/ merge

| # | Tarefa | Situação | Branch | Atualizado em |
|---|---|---|---|---|
| D56 | Janela de análise de viga comum (D54/D56): página do núcleo em WebView2 no CAD (`ARMVIGAJANELA`, "Colocar no CAD" = `ARMVIGAJANELAAPLICAR`) e no Revit (botão "Análise de viga", sem aplicar), contrato de mensagens `ServicoJanelaViga`, folha 2D = desenho do template em SVG, relatório da protensão por abas | pronto p/ revisão (GstarCAD 2021: autoteste da janela 14 ok, capturas; Revit só compilado; páginas no Edge sem cabeça pela demonstração) | `feat/viga-protensao-janela` | 26/11 |
| D57 | Seção de viga pré-moldada como polígono: geradores (retangular, T, L, I com mísulas, calha U, terça T, com aba, poligonal digitada) e propriedades pelo contorno; concreto armado pela integração em faixas b(z); padrões de armadura por família (T, I com par de C, calha U, terça T com perna única); template e janela (SVG, 3D, "Colocar no CAD") pelo polígono; opções de flexão oblíqua, torção da seção e estágios | pronto p/ revisão (núcleo: 1150 testes em pt-BR e en-US; regressão visual + I, U, terça; capturas da janela no Edge sem cabeça; CAD e Revit só compilados) | `feat/viga-secao-poligonal` (de `feat/viga-protensao-janela`) | 27/11 |
| D58 | Seções de armadura pela face da barra (não pelo eixo) e U horizontal (costura do dente) com as duas pernas, no template da viga, nos padrões por família e nas seções da janela/relatório; relação do aço pelas medidas externas; aba de um lado na janela; estribo do pilar pela face | pronto p/ revisão (núcleo: testes em pt-BR e en-US; regressão visual regravada; capturas no Edge sem cabeça; CAD e Revit só compilados) | `fix/secao-armadura-face` (de `feat/viga-secao-poligonal`) | 27/11 |
| D59 | Decisões do engenheiro (27/11): `ARMRAATUALIZAR` e as demais atualizações da RA com a regra do REGEN no bloco em edição; cobrimento abaixo do mínimo como alternativa projetual (marca por viga, CONFERIR); peso próprio por trecho de seção na análise; fundo da I com as barras entre as cordoalhas da 1ª fiada | pronto p/ revisão (núcleo: testes em pt-BR e en-US; GstarCAD 2021: autoteste do bloco em edição no -BEDIT e no -REFEDIT; capturas no Edge sem cabeça; a referência da regressão `viga_secao_I` espera a conferência do fundo da I) | `feat/viga-secao-poligonal` (item 1) e `fix/secao-armadura-face` (itens 2 a 4 e a documentação) | 27/11 |
| D51-RA | Viga armada no CAD (`ARMVIGAANALISE`): relação e resumo do aço no detalhamento, produção e notas empilhadas abaixo, detalhes típicos à direita; textos da armadura em elevação e chamadas dos cortes sem sobreposição | na main (30/11; autoteste ARMTESTEANALISEVIGA 36 ok no AutoCAD 2026; núcleo 1068 ok pt-BR/en-US). Falta: chamadas N7/N6 da aba nos cortes se cruzam | `feat/viga-detalhamento-completo` | 30/11 |
| P1-14 | Análise estrutural (D44–D46): consolos com as cargas das vigas; configuração do projeto (D45, tela WebView2); suíte de análise por objetos (solver próprio, laje em grelha, dimensionamento por peça, janela 3D/2D com isovalores) lida do Revit — [tarefa](tarefas/P1-14.md) | pronto p/ revisão (testado no Revit 2025: Teste_PM com e sem laje, modelo real moldado no local); falta ver as janelas com o usuário | `feat/pilar-calculo` | 24/11 |
| P1-16 | Estruturas de aço (D48) e biblioteca de ligações (D49): perfis I/H, NBR 8800:2024, peças de aço na análise, ligações (chapa de alma, cantoneira dupla, chapa de topo, placa de base) da biblioteca PCEB/escritório, famílias PCEB e "Modelar ligações" | pronto p/ revisão (testado no Revit 2025, SD_ACO=1); próximos: lado do pilar na chapa de topo, ligações do projeto no modelo, CAD | `feat/estrutura-metalica` (de `feat/pilar-calculo`) | 24/11 |
| P1-15 | Contenções (D47): muro de arrimo em balanço — empuxo, estabilidade, armaduras, janela WebView2 e Revit (parede + sapata de arrimo) | pronto p/ revisão (testado no Revit 2025, AutoRun muro); próximos: estabilidade global, wk, desenho da armadura, cortinas | `feat/contencoes` (de `feat/pilar-calculo`) | 24/11 |
| O-2 | Organização do núcleo: etapas 3 a 6 (D26–D32) — [tarefa](tarefas/O-2.md). Etapas 3 a 6 feitas; arranjo das barras nas seções não retangulares feito no núcleo (D31, branch `feat/arranjo-por-familia`; regra provisória do cobrimento interno a confirmar); armadura por linha como forma única das longitudinais do pilar no CAD e no Revit (D32, branch `feat/armadura-por-linha`); falta decidir a fonte das DLLs de referência dos CADs | aguardando usuário | — | 17/11 |
| P1-13 | Escadas de concreto armado (D42/D43): longitudinal, transversal, balanço; pré-moldada (lance, patamar, escadas em L/U por peças com viga do patamar) com cálculo, MEF, otimizador, janela e Revit — [tarefa](tarefas/P1-13.md) | pronto p/ revisão | `feat/escadas` | 24/11 |
| P1-12 | Janelas de prévia no padrão visual do PCEB (D41): kit `UI/Estilo`, vigas (abas, Md decalado × MRd, Vd × VRd3), pilares, Conferir peças, laje alveolar e caixas de ferramenta | pronto p/ revisão (imagens pelo autoteste: `vigas`, `precast`, `conferir`, `janelas`) | `feat/janelas-previa-pceb` (sobre a `feat/viga-revit-armacao-calculo`) | 23/11 |
| P1-11 | Vigas pré-moldadas no Revit com cálculo (D40): cargas digitadas, cálculo de concreto armado, proposta da armadura, barras, montagem, vistas, tabelas e relatório — [tarefa](tarefas/P1-11.md) | pronto p/ revisão (testado no Revit 2025 com o modelo de teste; a janela WPF falta ver com o usuário) | `feat/viga-revit-armacao-calculo` | 22/11 |
| P1-10 | Verificações normativas do detalhamento, sem cálculo (D36–D38): fichas, Etapa 1 (pilar e cobrimento), suspensão do dente, parâmetros PCEB_; famílias (apoio e furo) feitas no PC2 — [tarefa](tarefas/P1-10.md) | exportação e relatórios testados no Revit 2025 e no GstarCAD (18/11) e levados à `main`; na branch `feat/verificacoes-normativas` (18/11, aguardando a conferência do usuário para ir à `main`): regras de viga, dente e consolo (C12, C14, C16, C17), tela do aceite (`ARMACEITES`), quadro-resumo (`ARMQUADROVERIF`) e campos + painel na janela do Revit, testados no GstarCAD 2021 e no Revit 2025; 3 variantes de família com furo à mão | `feat/verificacoes-normativas` | 18/11 |
| P1-9 | Pranchas de formas no Revit (D25) — [tarefa](tarefas/P1-9.md) | em andamento | — | 14/11 |
| P1-8 | Paginar laje alveolar no Revit (D24) — [tarefa](tarefas/P1-8.md) | pronto p/ revisão | — | 12/11 |
| P1-1 | Pilar pré-moldado no Revit igual à PP127 — [tarefa](tarefas/P1-1.md) | em andamento | — | 06/11 |
| P1-2 | Lógica do pilar no `DEB.Core` (motor de lineares + perfil JSON), depois do P1-1 | a fazer | — | 05/11 |
| P2-10 | Motor de detalhamento: contratos + bloco como piloto — [tarefa](tarefas/P2-10.md) | em andamento | — | 08/11 |
| P2-9 | Template de blocos sobre estacas — [tarefa](tarefas/P2-9.md) | pronto p/ revisão | — | 06/11 |
| P2-8 | Template de viga pré-moldada — [tarefa](tarefas/P2-8.md) | em andamento (aguardando o padrão) | — | 06/11 |
| P2-7 | Template de reservatório com reconhecimento — [tarefa](tarefas/P2-7.md) | pausado (decisão do usuário) | — | 05/11 |
| P2-6 | Testar o DEB.Revit no Revit do PC2 com o AutoRun — [tarefa](tarefas/P2-6.md) | em andamento | — | 05/11 |
| P2-5 | Matriz de detalhamento: Tekla, CYPE, Eberick e IDEA nos 15 elementos da D19 (`01_catalogo/matriz_detalhamento.md`) | a fazer | — | 05/11 |
| P2-4 | IDEA StatiCa conferido no programa: Detail (consolos, dentes Gerber), normas, IOM (`01_catalogo/programas.md`) | a fazer | — | 05/11 |
| P2-3 | Tekla conferido no programa — [tarefa](tarefas/P2-3.md) | em andamento | — | 05/11 |
| P2-2 | Inventário do PC2 e raio-X dos programas de lá — [tarefa](tarefas/P2-2.md) | pronto p/ merge | — | 07/11 |

## Pendências sem tarefa
- GN Corbel: avaliar depois (decisão do usuário, 05/11).
- Pasta privada no Drive para os arquivos do escritório: ainda não é necessária (decisão do usuário, 05/11).
- Consolo inclinado na lateral da viga: adiado pelo usuário (11/11); proposta: consolo local da viga com o motor do consolo do pilar.
- Consolos digitados nas faces 1/3 em modelos salvos antes da 0.1.37 trocam de lado (a face 1 passou a ser oeste).
- D51 (25/11/2026): análise e detalhamento da viga no CAD (`ARMVIGAANALISE`) na main, releases v0.1.49 e revit-v0.4.1. Pendências: ressalto com ligação à capa da laje (b e barras da interface), estribos extras do consolo com alojamento a conferir.
- D51 (25/11/2026): 0.1.50 na main e release v0.1.50 — análise a partir do detalhamento (valores guardados no bloco), paleta Armadura aba "Viga" (ARMVIGAATUALIZAR), memória abaixo da viga armada.
- D53 (26/11/2026): aparência das armaduras em elevação da viga pré-moldada e solicitações nas verificações — aprovada e na main (sem release).
- D54 (26/11/2026): branch `feat/viga-protensao-janela` (worktree `PCEB_viga-janela`), em andamento — protótipo em HTML da janela de análise de viga e protensão no cálculo das vigas; a D19 caiu.
- D55 (26/11/2026): protensão por pré-tração no núcleo, por grupo de cordoalhas (`Calculo/Protensao/`, verificações KP), ligada ao `CalculoViga` quando "Protendida" = Sim — branch `feat/viga-protensao-janela`, aguardando a conferência do usuário.
- D56 (26/11/2026): janela de análise de viga comum (ver a linha D56 do quadro). Pendências para o engenheiro na D56 (coeficientes e parâmetros da protensão no desenho, cargas de detalhamento sem análise, aplicação no Revit, arranjo na seção poligonal).
- 27/11/2026: branch `fix/regen-bloco` (pronta p/ revisão, levada à `feat/viga-secao-poligonal`): REGEN/QSAVE dentro do editor de
  bloco ou do REFEDIT atualizam só o bloco em edição; linhas de chamada editadas à mão não voltam mais ao lugar calculado.
  Testado no GstarCAD 2021 (`ARMTESTERB*`). Pendências: não testado no AutoCAD/ZWCAD (no AutoCAD o editor de bloco usa a
  própria definição como espaço atual — caminho previsto, não conferido); barras NOVAS desenhadas dentro do REFEDIT não são
  reconhecidas como do bloco até o REFCLOSE (sem GUID da definição); tabela desenhada dentro do bloco, no REFEDIT, não é
  atualizada na edição; o ARMRAATUALIZAR digitado no editor de bloco continua tratando o desenho inteiro (decidir se segue a
  mesma regra).
- Modelos canônicos (29–30/11/2026): PilarPreMoldadoModelo, VigaPreMoldadaModelo, PerfilIModelo, ChapaAlmaModelo, MuroArrimoModelo, SapataModelo, ElementoLinear/ElementoSuperficie e prévias, com testes de fluxo; ARMPERFILI e ARMCHAPAALMA (números lidos pelo CAD, aço/parafuso/esforços perguntados); viga sem negativa nova quando a superior resiste (decisão do usuário). Na main em 30/11. Falta: os modelos ainda leem os valores pelo template (migração da D26 incompleta).
- D63 (01/12/2026): branch `feat/viga-nivel-protensao` (worktree `PCEB_nivel-protensao`), pronta p/ revisão — nível de protensão como parâmetro da viga. Fila de 11 pedidos da janela de viga registrada na D63.
