# Quadro de coordenação

Uma linha por tarefa **em aberto**. Leia no início da sessão e atualize no fim (situação, branch, data).
O que ainda serve de cada tarefa (pendências, achados, como testar) fica em `tarefas/<#>.md`; tarefa feita sai do
quadro (o Git guarda o histórico). Regras no `AGENTS.md` da raiz.

Situação: a fazer · em andamento · pausado · aguardando usuário · pronto p/ revisão · pronto p/ merge

| # | Tarefa | Situação | Branch | Atualizado em |
|---|---|---|---|---|
| D78 | Ribbon do PCEB no CAD: AutoCAD na `main`; GstarCAD na `main` (menu CUIX gerado pelo plugin, testado no 2021; release v0.1.63); `ARMRIBBON` retira/recoloca a aba e o desinstalador apaga o menu (na `main`, v0.1.64); falta ZWCAD (não instalado aqui) | a fazer (ZWCAD) | — | 07/12 |
| D81 | Armadura pela linha de comando: `-ARMESTRIBO`, opção `eScala` no `ARMBARRA`, chamada sem "c/15" (testado em roteiro no GstarCAD 2021); faltam templates, consolos, dentes e insertos por linha de comando. Achado: o autoteste (`ARMTESTE`) tem 7 falhas já na `main` com a configuração deste computador (escala 25, numeração) e deixa `TipoNumeracao` trocado no config do usuário | na `main`, release v0.1.65 | `feat/cad-entradas-roteiro` | 14/12 |
| D83 | Viga protendida: Md,mín e taxa mínima em todas as seções do vão (KP21, KP22, KP33) e armadura de compressão quando o x/d passa do limite (KP25, KP34 novo). Falta: o engenheiro conferir; comparação com um exemplo de outro programa (ele monta depois); armadura de compressão no momento negativo | pronto p/ revisão | `feat/viga-protendida-asmin-compressao` | 17/12 |
| D84 | Viga: verificar com a armadura longitudinal informada (parâmetro `LongInformada`, padrão Não). 1ª de nove melhorias do cálculo da viga protendida (`tarefas/D84.md`); as outras oito a fazer, uma de cada vez. Em cima da D83 | pronto p/ revisão | `feat/viga-armadura-informada` | 17/12 |
| D85 | Viga protendida: opção `TracaoTopoAto` (pode fissurar, o padrão / limitar a 1,2·fctm,j) na KP3 e na K49, com aviso. 2ª das nove melhorias (a superior nas vigas com capa ficou na D86). Em cima da D84 | pronto p/ revisão | `feat/viga-topo-fissurado-ato` | 17/12 |
| D86 | Viga com 2º estágio: opção `SupNaPeca` (superior no topo da peça, abaixo da capa); a protendida liga sozinha e dimensiona as barras do ato/içamento. Fecha a 2ª das nove melhorias. Em cima da D85 | pronto p/ revisão | `feat/viga-superior-na-peca` | 17/12 |
| JAN | Janelas na `main` que o engenheiro ainda não viu: vigas pré-moldadas no Revit (D40, [P1-11](tarefas/P1-11.md)), prévias no padrão PCEB (D41), escadas (D42, [P1-13](tarefas/P1-13.md)), análise e consolos (D44–D46, [P1-14](tarefas/P1-14.md)), contenções (D47), aço e ligações (D48/D49) | aguardando usuário (ver as janelas); próximos já levantados: lado do pilar na chapa de topo, ligações do projeto no modelo, aço no CAD; estabilidade global e wk do muro, desenho da armadura, cortinas | — | 05/12 |
| O-2 | Organização do núcleo (D26–D32) — [tarefa](tarefas/O-2.md): etapas feitas e na `main`; falta a regra do cobrimento interno nas seções não retangulares (D31, provisória) e a fonte das DLLs de referência dos CADs | aguardando usuário | — | 05/12 |

## Paradas desde o início de novembro — continuam ou saem?
Sem movimento há quase um mês; boa parte pode ter sido coberta pelas D40–D75. Decidir com o engenheiro.

| # | Tarefa | Situação anterior | Atualizado em |
|---|---|---|---|
| P1-9 | Pranchas de formas no Revit (D25) — [tarefa](tarefas/P1-9.md) | em andamento | 14/11 |
| P1-8 | Paginar laje alveolar no Revit (D24) — [tarefa](tarefas/P1-8.md) | pronto p/ revisão | 12/11 |
| P1-1 | Pilar pré-moldado no Revit igual à PP127 — [tarefa](tarefas/P1-1.md) | em andamento | 06/11 |
| P1-2 | Lógica do pilar no `DEB.Core` (motor de lineares + perfil JSON), depois do P1-1 | a fazer | 05/11 |
| P2-10 | Motor de detalhamento: contratos + bloco como piloto — [tarefa](tarefas/P2-10.md) | em andamento | 08/11 |
| P2-9 | Template de blocos sobre estacas — [tarefa](tarefas/P2-9.md) | pronto p/ revisão | 06/11 |
| P2-8 | Template de viga pré-moldada — [tarefa](tarefas/P2-8.md) | em andamento (aguardando o padrão) | 06/11 |
| P2-7 | Template de reservatório com reconhecimento — [tarefa](tarefas/P2-7.md) | pausado (decisão do usuário) | 05/11 |
| P2-6 | Testar o DEB.Revit no Revit do PC2 com o AutoRun — [tarefa](tarefas/P2-6.md) | em andamento | 05/11 |
| P2-5 | Matriz de detalhamento: Tekla, CYPE, Eberick e IDEA nos 15 elementos da D19 (`01_catalogo/matriz_detalhamento.md`) | a fazer | 05/11 |
| P2-4 | IDEA StatiCa conferido no programa: Detail (consolos, dentes Gerber), normas, IOM (`01_catalogo/programas.md`) | a fazer | 05/11 |
| P2-3 | Tekla conferido no programa — [tarefa](tarefas/P2-3.md) | em andamento | 05/11 |
| P2-2 | Inventário do PC2 e raio-X dos programas de lá — [tarefa](tarefas/P2-2.md) | pronto p/ merge | 07/11 |

## Pendências sem tarefa
- GN Corbel: avaliar depois (decisão do usuário, 05/11).
- Pasta privada no Drive para os arquivos do escritório: ainda não é necessária (decisão do usuário, 05/11).
- Consolo inclinado na lateral da viga: adiado pelo usuário (11/11); proposta: consolo local da viga com o motor do consolo do pilar.
- Consolos digitados nas faces 1/3 em modelos salvos antes da 0.1.37 trocam de lado (a face 1 passou a ser oeste).
- Viga no CAD (D51): ressalto com ligação à capa da laje (b e barras da interface); estribos extras do consolo com alojamento a conferir.
- Janela de viga (D56): coeficientes e parâmetros da protensão no desenho, cargas de detalhamento sem análise, aplicação no Revit.
- Bloco em edição (`fix/regen-bloco`, na `main`): não testado no AutoCAD/ZWCAD; barras novas desenhadas no REFEDIT só viram do bloco
  no REFCLOSE; tabela dentro do bloco não atualiza no REFEDIT; decidir se o ARMRAATUALIZAR no editor de bloco segue a mesma regra.
- Modelos canônicos (29–30/11): ainda leem os valores pelo template (migração da D26 incompleta).
- Pendências registradas nas próprias decisões: D63 (fila de 11 pedidos da janela de viga), D65, D67, D69 (sequência de construção na
  viga armada, redistribuição por fluência), D70, D71.
