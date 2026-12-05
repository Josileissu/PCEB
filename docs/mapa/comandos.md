# Comandos

`dotnet` não está no PATH: use `& "C:\Program Files\dotnet\dotnet.exe"` (abaixo, `dotnet`). Rode da raiz do PCEB.

## Build e testes do núcleo
```powershell
dotnet build PCEB.sln -c Release -p:DeployToRevit=false -p:NoWarn=MSB3277      # tudo, sem instalar no Revit
dotnet test tests\DEB.Core.Tests -c Release                                     # pt-BR
$env:ARM_CULTURA = "en-US"; dotnet test tests\DEB.Core.Tests -c Release --no-build   # outra cultura
dotnet test tests\DEB.Core.Tests -c Release --filter "FullyQualifiedName~Viga"  # por área (filtros em areas.md)
```

## Regressão visual
`RegressaoVisualTests` compara o desenho dos templates com `tests/DEB.Core.Tests/Referencias/*.txt`. Mudou um template de
propósito: confira a diferença que o teste mostra, regrave e inclua os `.txt` no commit.
```powershell
$env:ARM_ATUALIZAR_REFERENCIAS = "1"; dotnet test tests\DEB.Core.Tests -c Release --filter "FullyQualifiedName~RegressaoVisual"
Remove-Item Env:ARM_ATUALIZAR_REFERENCIAS
```

## Plugins por versão
- CAD: `dotnet build src\DEB.Cad\src\DEB.GstarCAD -c Release -p:GstarVersao=<ano>`, `...\DEB.AutoCAD -p:AutoCadVersao=<ano>`,
  `...\DEB.ZWCAD -p:ZwcadVersao=<ano>` — detalhes em `src/DEB.Cad/AGENTS.md`.
- Revit: `dotnet build src\DEB.Revit\DEB.Revit.csproj -c Release -p:RevitVersion=2025|2026 -p:NoWarn=MSB3277`
  (sem `-p:DeployToRevit=false` ele instala; com o Revit aberto a DLL fica presa) — `src/DEB.Revit/AGENTS.md`.

## Autotestes
- CAD (GstarCAD): passos de `src/DEB.Cad/tools/autoteste.ps1`, rodados inline numa instância nova; AutoCAD:
  `src/DEB.Cad/tools/autoteste_autocad.ps1 -Versao <ano> [-Comando ARMTESTE…]`. Relatório em `%AppData%\PCEB\DEB.Cad\logs\autoteste.txt`.
- Revit: AutoRun (`SD_AUTORUN`, `SD_AUTOEXIT`, `SD_SAVEAS`) numa instância nova — tarefas em `src/DEB.Revit/AGENTS.md`.
  Resultados em `%AppData%\PCEB\DEB.Revit\logs\`.
- Nunca use mouse/teclado reais nos testes: o usuário usa o computador ao mesmo tempo.

## Janela de análise de viga (D56)
- CAD: `ARMVIGAJANELA` (paleta "DEB - Comandos", grupo Vigas → "Janela de viga") abre a janela; "COLOCAR NO CAD" roda o
  `ARMVIGAJANELAAPLICAR`. Revit: botão "Análise de viga" (painel dos pré-moldados), sem aplicar no modelo.
- CAD: `ARMVIGACOPIAR` (grupo Vigas → "Copiar viga") copia uma análise de viga (ou um detalhamento solto) com outro nome, no ponto
  escolhido: a cópia é uma análise nova com os mesmos valores e as cargas das tabelas. `ARMVIGAANALISE` a partir de um detalhamento
  não pede ponto: a viga armada fica no lugar dele e a análise e a memória vão abaixo.
- Página e serviço no núcleo: `src/DEB.Core/Elementos/Viga/PreMoldada/Janela/` (`TelaJanelaViga.html`, `janela_viga.js`,
  `janela_viga_3d.js` incorporados; `ServicoJanelaViga`, `ContratoJanelaViga`, `RespostaJanelaViga`, `RelatorioJanelaViga`,
  `SecoesJanelaViga`, `PaginaJanelaViga`); conversão do desenho do template em SVG: `src/DEB.Core/Documentacao/DesenhoSvg.cs`.
- Mensagens (página → hospedeiro → `ServicoJanelaViga.Receber`): `{"id", "pedido", "unidades": "tf"|"kN", ...}` →
  `{"id", "pedido", "ok", "erro"?, ...}`. Pedidos: `inicio` (hospedeiro, opções, unidades, vigas), `listar`, `unidades`,
  `ler` (`idViga`), `padrao`, `calcular` (`viga` → `resultado`: resumo, avisos, folha.svg, diagramas, protensao, secoes, fretagem,
  modelo3d, relatorio.abas, proposta, cargas), `exportar` (`viga`, `formato`: html → diálogo do hospedeiro; pdf → `corpo` para a
  página imprimir), `corrigir` (`viga`, `codigo`, `descricao` → `propostas` com a viga alterada, D66),
  `dentes` (`viga` → catálogo desenhado, calculados, consolo/aba e verificações, D67), `desenharDente` (`viga`, `tipo`),
  `gravarDentes` (`catalogo`), `mapa` (`viga`, `modelo`, `situacao`, `grandeza` → `html` de uma variante do mapa de cores da aba
  Por seção; D71, 04/12/2026),
  `aplicar` (`viga`), `salvarProjeto` (`vigas`), `abrirProjeto`. Mensagens do hospedeiro sem pedido: `aviso`, `recarregar`.
- Testes: `dotnet test tests\DEB.Core.Tests -c Release --filter "FullyQualifiedName~JanelaViga"`. Página de demonstração (sem
  hospedeiro, respostas do núcleo gravadas) para abrir no navegador ou capturar no Edge sem cabeça (`--headless=new --screenshot`,
  `--use-angle=swiftshader --enable-unsafe-swiftshader`, perfil próprio; parâmetros `?viga=N&aba=id&tema=claro&un=kN&modo=3d&rolar=0.6`):
  `$env:PCEB_JANELA_DEMO = "<arquivo.html>"; dotnet test tests\DEB.Core.Tests -c Release --filter "FullyQualifiedName~PaginaDeDemonstracao"`.
- Autoteste no CAD (instância nova): `.scr` com `NETLOAD` + `ARMTESTEJANELAVIGA`, variáveis `ARM_AUTOTESTE_SAIDA`,
  `ARM_JANELA_CAPTURA` (pasta das imagens) e `ARM_JANELA_ACOES` (ex.: `cap=inicio;viga=1;aba=verif;aplicar;cap=aplicada;3d;cap=3d;fim`);
  relatório em `%AppData%\PCEB\DEB.Cad\logs\autoteste_janela.txt`. Ver `src/DEB.Cad/AGENTS.md` (config.json e carga dupla).

## Janela de análise de pilar (D75)
- Revit: botão "Análise de pilar" (`JanelaAnalisePilarCommand`, `src/DEB.Revit/src/Pilares/JanelaAnalisePilar.cs`): a mesma janela, com os pilares do modelo; AutoRun `janelapilar`.
- CAD: `ARMPILARJANELA` abre a janela (botão "Janela de pilar", grupo "Pilares" da paleta); botão "molas pelo pórtico" nos níveis (`PorticoPilarJanela`); a lista traz também os PP-1 detalhados no desenho que não estão nela (`HospedeiroCadPilar.DoDesenho` → `FolhaPilarJanela.DeValores`); os pilares ficam guardados no desenho (dicionário
  `PCEB_JANELA_PILAR`, Xrecord `lista`, JSON). "COLOCAR NO CAD" roda o `ARMPILARJANELAAPLICAR`, que pede o ponto e desenha a folha do template PP-1 com os dados da janela
  (`FolhaPilarJanela`; a mesma do botão "Folha PP-1" da página). Revit: ainda não.
- Núcleo: `src/DEB.Core/Elementos/Pilar/Janela/` (`TelaJanelaPilar.html`, `janela_pilar.js`, `janela_pilar_3d.js` incorporados;
  `DadosPilarJanela` + `ContratoJanelaPilar`, `CalculoJanelaPilar` (combinações, método geral por combinação, seções críticas,
  verificações), `ServicoJanelaPilar` + `RespostaJanelaPilar`, `PaginaJanelaPilar`, `ExemplosJanelaPilar`); motor em
  `src/DEB.Core/Elementos/Pilar/Calculo/MetodoGeral.cs`.
- Mensagens: `inicio` (hospedeiro, pilares, padrão; cada pilar com `supCorrente`, `zonas` [nome, ref = pe/topo/nível, de, ate, phiT, s, sup] e `consolos` [tipo, faces, cota, desl], mais os campos das fases: fcjSaque, fcjMontagem, alcaFace, alcaPct, montagem, furoPct, furoDir, coef*, gamaFases, ventoMontagem*, e os da ponte rolante: ponte (Nenhuma/Calculada/Fabricante), ponteCota, ponteFace, ponteExc, ponteCapacidade, pontePeso, ponteCarro, ponteVao, ponteAprox, ponteRodas, ponteDistRodas, ponteVaoViga, ponteImpacto, ponteLongitudinal, ponteRMax, ponteRMin, ponteHT, ponteHL, psi0P, psi1P, psi2P, e os do incêndio: trrf, facesFogo, gamaGFogo, gamaQFogo, e os da emenda: emenda (Nenhuma/Bainhas/Chapas), emendaCota, emendaNx, emendaNy, emendaPhi, emendaA, emendaAncoragem, emendaFckGraute, emendaMu, emendaChapaEsp, emendaChapaLarg, emendaChapaFy, emendaSoldaBarra, emendaSoldaChapas, emendaFilete, interface (do cálice), níveis com ligacao [Nenhuma/Chumbador/Cantoneira/BarraPassante], ligInterface, ligAs, ligFyk, e os da protensão: protensao (Nenhuma/Cordoalhas), protPhi, protNx, protNy, protA, protSigmaPi, protUmidade, protLiberacaoGradual; `consolos` = catálogo), `padrao`, `sugerir` (`pilar` → `pilar` com a armadura sugerida, `resultado`, `mensagem`), `calcular` (`pilar` → `resultado`: resumo, barras, estribos [trechos com amarras e desprotegidas], x, combinacoes com
  as séries n/mx/my/mx1/my1/vx/vy/dx/dy/aprov, as reações e `ponte` [cargas da ponte já com o fator], `ponte` [características: cota, n, ex, ey, hx, hy, rMax, rMin, ht, hl, dirT], `cordoalhas` [posições y, z da seção], `incendio` [trrf, thetaG, ny × nz temperaturas t, reduzida (isoterma de 500 °C), area, barras com theta e ks, a500, trf ou analiticoFora, memoria] e as combinações de incêndio com `fogo` = true, secoes com a curva de interação, verificacoes, avisos), `guardar`
  (`pilares`), `exportar` (`nome`, `formato`, `conteudo`), `aplicar`, `salvarProjeto` (`pilares`), `abrirProjeto`. Unidades no JSON:
  kN, kN·cm, cm.
- Testes: `dotnet test tests\DEB.Core.Tests -c Release --filter "FullyQualifiedName~JanelaPilar|FullyQualifiedName~MetodoGeral"`.
  Demonstração: `$env:ARM_DEMO_PILAR = "<arquivo.html>"` com o mesmo filtro; parâmetros da página `?pilar=1&modo=3d&aba=verif&comb=2&vista=xz`.
- Autoteste no AutoCAD (instância nova): `$env:ARM_JANELA_CAPTURA = "<pasta>"`,
  `$env:ARM_JANELA_PILAR_ACOES = "cap=inicio;sugerir;cap=sugerida;folha;cap=folha;aba=verif;cap=verif;pilar=2;3d;cap=3d;fim"` e
  `src/DEB.Cad/tools/autoteste_autocad.ps1 -Comando ARMTESTEJANELAPILAR -SemBuild -Saida <pasta>` (relatório no `autoteste.txt`).
