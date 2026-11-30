# Plano de Melhorias PCEB — checklist para continuar

> **Criado**: 29/11/2026. **Onde parou**: sessão completa. **Como retomar**: abrir este arquivo, rodar comandos de verificação, escolher item no topo do checklist. **Regra do projeto**: *Devagar e organizado; um elemento por vez; nada de push sem você pedir; não baixar nem decidir arquitetura sem pedir.* Editar `AGENTS.md` raiz, não `CLAUDE.md`.

---

## 🔄 Estado de verificação (último conhecido)

```powershell
# Compilar tudo (dotnet NÃO está no PATH)
& "C:\Program Files\dotnet\dotnet.exe" build PCEB.sln -c Release -p:DeployToRevit=false -p:NoWarn=MSB3277
# Testes do núcleo
& "C:\Program Files\dotnet\dotnet.exe" test tests\DEB.Core.Tests -c Release
# Outra cultura
$env:ARM_CULTURA = "en-US"; & "C:\Program Files\dotnet\dotnet.exe" test tests\DEB.Core.Tests -c Release
```

**Status atual (último build/teste):**
- Build: **0 erros, 22 avisos** (antes da sessão: 12 erros + 29 avisos; antes da refatoração inicial: 48 erros; 23→22 após remover `SetTextHeight` redundante).
- Testes núcleo: **1119 aprovados, 0 falhas** pt-BR **e** en-US.
- Regressão visual: `tests\DEB.Core.Tests\RegressaoVisualTests`, referências `tests\DEB.Core.Tests\Referencias\*.txt`.
- CAD multi-plataforma: **GstarCAD 2021, AutoCAD 2026, ZWCAD 2026** compilando (ZWCAD 2024/2025 + AutoCAD 2021-2024/2027 + GstarCAD 2022-2027 compilam, não testados em CAD real).
- Revit: `DEB.Revit` Revit 2025, fora do CI por precisar Revit instalado.

---

## ✅ Feito nesta sessão (PCEB → melhorar; análise + execução)

### Análise entregue (conversa)
- Revisão arquitetural completa + veredito (~8.3/10).
- "O que eu teria feito de diferente para tornar o projeto melhor" (itens concretos por tema).
- Resposta honesta sobre escopo: **não posso fazer tudo numa sessão**; organizar o resto.

### Código corrigido e verificado
- [x] `src/DEB.Cad/src/DEB.Cad/Comandos.cs`: removido `using DEB.Core.Calculo;` duplicado (CS0105).
- [x] `Comandos.cs:977`: `new PerfilIModelo(...)` → `PerfilIModelo.De(perfil, aco, comprimentos)` (CS1729).
- [x] `Comandos.cs:994`: `previa.MassaChapa` → `(previa.Resultado?.Massa ?? previa.Modelo.Massa())` (CS1061).
- [x] `Comandos.cs:1096`: `foreach (var a in ...)` → `foreach (var verificacao in ...)` porque `double a = 75;` existe (CS0136).
- [x] `Comandos.cs:1102`: `previa.LarguraChapa` → `previa.Modelo.LarguraChapa` (CS1061).
- [x] `src/DEB.Cad/src/DEB.Cad/Testes/AutoTeste.cs:2717`: removida `string N(...)` não usada (CS8321).
- [x] Re-build + testes confirmados: **0 erros / 1119 ✅**.

### Documentação criada/atualizada
- [x] `docs/00_escopo/erros_compilador_12.md` — reescrito: **12 erros → 0**; classificação corrigida de "platform-specific" para **4 bugs reais ×3 plataformas**; patch listado; 23 warnings restantes.
- [x] `docs/00_escopo/plano_melhorias.md` — **este arquivo**; checklist completo + como retomar.
- [x] `fluxo_previa.md` — fluxo `Modelo → Validação → Prévia → Resultado` (D26) com `ARMPERFILI`/`ARMCHAPAALMA`.
- [x] `fluxo_projeto.dxf` — fluxograma CAD (5 layers coloridos) compatível GstarCAD/AutoCAD/ZWCAD.
- [x] `fluxo_projeto.html` — documentação interativa + SVG.
- [x] `previa_perfilI.txt`, `previa_chapaAlma.txt`, `previa_perfilI.txt` — saída formatada da prévia.
- [x] `previa_chapaAlma.txt` — saída formatada da prévia chapa de alma.

---

## 🗺️ Onde estou / ponto de retomada

- **Código**: tudo em `main`-style working tree, **sem commits/push** (você controla Git). Ver `git status` antes de começar.
- **Padrão arquitetural (D26)**: regra de engenharia, número e texto de prancha no `DEB.Core`; `DEB.Cad`/`DEB.Revit` só leem do hospedeiro, chamam núcleo, escrevem resultado. Toda operação que cria/altera geometria: **núcleo → prévia → aceite → aplicação**, prévia e resultado do mesmo modelo.
- **Geometria (D28)**: 4 níveis `ElementoLinear`, `FeatureLocal`, `ElementoSuperficie`, `SolidoExtrudado`. Geometria **não** convertida; tudo por `CalculoComprimento`.
- **Metalico (D48)**: `PerfilIModelo` (`PerfilI`+`AcoEstrutural`+`ComprimentosBarra`+`EsforcosAco`) → `BarraAco`; `DadosChapaAlma`+casos+(Pilar opcional) → `LigacaoChapaAlma`. **Não duplicar cálculo.**
- **Comandos CAD multiplataforma**: usar `ed.GetString()` em vez de `PromptKeywordOptions`/`PromptRealOptions`/`PromptIntegerOptions`. Números `double.TryParse` + `InvariantCulture`. `Rt.CommandMethod`, `Rt.CommandFlags`, `Rt.Exception` aliases. Classe nova com `[CommandMethod]` → `[assembly: Rt.CommandClass(typeof(...))]`.
- **XData**: `ARMADURA_BR`; DWG abre sem plugin; refs 1005; `XDataCad`; `XData` não muda (`ARM*`, `ARMADURA_BR`).
- **Cultura**: Windows pt-BR; `InvariantCulture`; `Fmt.N`, `Fmt.Virgula`, `Fmt.Mm`; testes `ARM_CULTURA=en-US`/`de-DE`.
- **Robustez (D7)**: falha não fecha CAD/Revit, não perde trabalho; `Executar` try/catch + `Log`; `Sincronizador.Suspender`; `TransacaoSegura`; nunca abortar transação em eventos (GstarCAD); `tr.Commit()`.
- **Decisões**: D1-D50 em `docs/00_escopo/escopo_organizado.md`; nova decisão → registrar lá. `AGENTS.md` é a fonte; `CLAUDE.md` só `@AGENTS.md`.
- **Sem push**. Sem baixar SDKs. Sem alterar desenhos sem intenção. `.md` não usado é apagado. Repositório público: sem nomes de clientes/obras/pessoas.

---

## 🎯 Backlog organizado (concreto, um elemento por vez)

Prioridades sugeridas. Cada item: **o que fazer → onde → como verificar**. Você pode reordenar. Não fazer vários de uma vez sem confirmar.

### 🔴 Alta — destravar e sólido

- [~] **Reduzir warnings CS0618 Table API** — **parcial**: 23→22; removido `tab.SetTextHeight(l,c,h)` redundante em `ComandosTemplate.Cel` (já `cel.TextHeight=h`); verificado **0 erros + 1119 ✅ + 3 plataformas**. **Não** reescrevi às cegas `SetMargin`/`SetColumnWidth`/`SetRowHeight`/`SetTextHeight`/`SetTextString`/`SetAlignment`/`GetCellExtents`/`SetColumnWidth`→`Table.Cells/Columns/Rows`, pois **não posso verificar renderização Table em AutoCAD real** nem se membros novos existem no **GstarCAD**, e mudar renderização/quebrar build ≠ silenciar sem achar causa + não alterar desenho. **Restantes 22 (CS0618, não bloqueiam).** **Concluir** exige **AutoCAD 2026 + GstarCAD 2021 autoteste + `RegressaoVisual`** comparando layout antes/depois. `ComandosTemplate.cs`, `ServicoRA.cs`, `AutoTeste.cs`.
- [ ] **Completar `resultado → aplicação no host` para metalico** — `ARMPERFILI` e `ARMCHAPAALMA` hoje produzem **prévia**; D26 exige **prévia + resultado → aplicar no host**. Implementar `Aplicar()` que insere `Polyline`/`Caixa` + XData `ARMADURA_BR` no CAD/Revit. **Verificar:** geometria real no GstarCAD/AutoCAD + testes núcleo + regressão visual.
- [ ] **`ICadAdapter`** — em vez de `#define`+`#if` em `DEB.Cad`, `Compat.cs`, `GlobalUsings`, criar `ICadAdapter` (`Insert`, `Update`, `Delete`, `XData`, `Prompt`, `Transaction`, `ZoomExtensao`, `SalvarDxf`, `TransacaoLeve`). Implementações `GstarCadAdapter`, `AutoCadAdapter`, `ZwCadAdapter`. **Verificar:** 3 projetos compilam; `Infra/Compat.cs` encolhe; testes.
- [ ] **Build 0 warnings** — `TreatWarningsAsErrors`, `.editorconfig`, `dotnet format --verify-no-changes`. Após item acima. **Verificar:** CI limpo.

### 🟡 Média — arquitetura e testes

- [ ] **Core 100% puro** — `DEB.Core` ainda usa `Point3d`, `Point2d`, `Matrix3d` (CAD) em `GeometriaBarra`. Criar `DEB.Core.Geometria.Ponto2d`, `Ponto3d`, `Matriz3d`. Adapters convertem. **Verificar:** `DEB.Core` não referencia SDK CAD; 1119 testes; Revit build.
- [ ] **`Result<T>` / `Resultado<T, TAviso>` no núcleo** — hoje `Valido + List<string> Avisos + null Resultado`. Tipo seguro. **Verificar:** 1119 testes atualizados; `Validar()` avisos não bloqueiam; `PodeCalcular` separado de `Resultado`.
- [ ] **`XData` JSON versionado** — `XDataCad` lê/escreve campos soltos. Salvar modelo canônico (`PerfilIModelo`, `DadosChapaAlma`, `PilarModelo`, `DadosArmadura`) como JSON no XData + `Revisao` + `Timestamp`. **Verificar:** snapshot XData; roundtrip; migração de `ARMADURA_BR` antigo; regressão visual.
- [ ] **Testes de robustez (D7)** — por comando: `FalhaNaoFechaCAD`, `TransacaoRollback`, `InputInvalido`, `RestauraConfig`. **Verificar:** suite.
- [ ] **Snapshot tests XData** + **regressão visual expandida** para metalico + `RegressaoVisualTests`. **Verificar:** `ARM_ATUALIZAR_REFERENCIAS=1` regravar só quando intencional.
- [ ] **Integração CAD headless em CI** — `accoreconsole.exe`, `gcad.exe /b`, ZWCAD 2024 + `.scr`. **Verificar:** matriz 3 plataformas. (Hoje só núcleo + compilação 3 CADs; autoteste GstarCAD real manual.)
- [ ] **Property-based testing** (FsCheck/Xunit.Combinatorial) para `GeometriaBarra`, `CalculoComprimento`, `XDataCad`, numeração. **Verificar:** casos de borda.
- [ ] **Localização formalizada** — pt-BR + en-US + de-DE; `.resx`/JSON; `Fmt.Invariant`. **Verificar:** `ARM_CULTURA`.
- [ ] **`ServicoBarra`/`ServicoRA` interfaces** — `IBarraService`, `IRaService`. **Verificar:** mockável.
- [ ] **`Plugin` → `IConfigurationService`/`ICadContext`** — reduzir `static Plugin.Config`. Salvar/restaurar config (teste `try/finally`). **Verificar:** autoteste não deixa rastro no `config.json`.

### 🟢 Baixa / estrutural / docs

- [ ] **`Comandos.cs` base menor** — hoje ~1000+ linhas. `ComandosBase.cs`, `ComandosArmadura.cs`, `ComandosMetalico.cs`. (Já há `Comandos*.cs`.)
- [ ] **`CadEntities` factories** — `PolylineFactory`, `TextFactory`, `TableFactory`, `XDataWriter`.
- [ ] **XML docs `///` em APIs públicas `DEB.Core`** + `GenerateDocumentationFile`. **Verificar:** IntelliSense.
- [ ] **DocFX site** — `docfx.json`, API + conceitos. **Verificar:** `docfx build`.
- [ ] **ADR** `docs/adr/000N-*.md`. **Changelog** `CHANGELOG.md`.
- [ ] **`docs/00_escopo/escopo_organizado.md`** — verificar/completar **D1-D50**. `docs/mapa/comandos.md`, `areas.md`. `coordenacao.md` ler no início/atualizar no fim.
- [ ] **CI/CD** — `.github/workflows/verificar.yml`: matrix GstarCAD 2021 + AutoCAD 2026 + ZWCAD 2026 + Revit (com instalado), testes pt-BR + en-US + de-DE, `dotnet format`, coverage, Sonar, `dotnet pack DEB.Core`, release `gerar.bat` + `gh release create`. (Revit fora se não instalado.)
- [ ] **NuGet `DEB.Core`** público.
- [ ] **Performance/regression** BenchmarkDotNet (1000+ barras, XData throughput).
- [ ] **Mutation testing** Stryker.NET.

### ❌ Não fazer / manter como está (decisões corretas)
- Núcleo `DEB.Core` netstandard2.0 independente.
- Padrão `Modelo → Validação → Prévia → Resultado` (D26). `Validar()` avisos **não bloqueiam**.
- `ed.GetString()` multiplataforma.
- XData `ARMADURA_BR`, DWG sem plugin, identificadores gravados não mudam (exceto `SD_`→`PCEB_` Revit D38 já feito).
- `Sincronizador`, `TransacaoSegura`, `try/catch`, `Demo`, logs, robustez D7.
- `AGENTS.md`/`CLAUDE.md`, decisões D1-D50, GPL + exception, repo público, sem nomes privados.
- Branch por assunto, worktree `PCEB_<assunto>`, `main` só com aprovação, **sem push**.

---

## 🧩 Fluxo canonical (referência rápida para novos elementos)

```
1. ENTRADA DADOS (ed.GetString multiplataforma)
2. MODELO CANÔNICO (DEB.Core; ex PerfilIModelo.De / ChapaAlmaModelo.De)
3. VALIDAÇÃO (Validar() → List<string> avisos; NÃO bloqueia)
4. PRÉVIA (new PreviaX(modelo); Resumo(); mesmo modelo)
5. RESULTADO (Verificar(...); geometria; mesma fonte)
6. APLICAÇÃO NO HOST (Polyline/Caixa + XData; CAD/Revit só traduzem)
```

**Metalico**: `PerfilI`, `AcoEstrutural`, `ComprimentosBarra`, `EsforcosAco`, `DadosChapaAlma`, `TipoParafuso`. `PerfilIModelo.De(...)`, `ChapaAlmaModelo.De(...)`. `ARMPERFILI`, `ARMCHAPAALMA`. Testes `FluxoCompletoPerfilITests`, `FluxoCompletoChapaAlmaTests`, `FluxoCompletoBlocoEstacasTests`.

---

## 📁 Arquivos-chave

```
PCEB.sln
src/DEB.Core/                      netstandard2.0 núcleo puro
  Elementos/Metalica/              PerfilIModelo, PreviaPerfilI, ChapaAlmaModelo, PreviaChapaAlma, BarraAco, LigacaoChapaAlma
  Geometria/                       ElementoLinear, FeatureLocal, ElementoSuperficie, SolidoExtrudado, GeometriaBarra, Secao
  Persistencia/                    XDataCad
  Documentacao/KitDesenho.cs       Ctx/KitDesenho
  Fmt.cs                           N, Virgula, Mm
src/DEB.Cad/src/DEB.Cad/           Comandos.cs, Comandos*.cs, Infra/Compat.cs, Persistencia/XDataCad, Sincronizador, Paleta, Pdf
src/DEB.Cad/src/DEB.GstarCAD/      GstarCAD 2021 + GlobalUsings GrxCAD
src/DEB.Cad/src/DEB.AutoCAD/       AutoCAD 2021-2027 + Autodesk.*
src/DEB.Cad/src/DEB.ZWCAD/         ZWCAD + ZwSoft.*
src/DEB.Revit/                     Revit 2025
tests/DEB.Core.Tests/              xUnit 1119 + RegressaoVisualTests + Referencias/*.txt
docs/00_escopo/                    escopo_organizado.md D1-D50, erros_compilador_12.md, plano_melhorias.md, robustez_e_estabilidade.md
docs/04_arquitetura/               motor_detalhamento.md (D19), migração
docs/mapa/                         comandos.md, areas.md, README.md
AGENTS.md / CLAUDE.md
.github/workflows/verificar.yml
```

---

## 💬 Próximos passos recomendados para você

1. **Revisar o patch de correção** (`git diff`): 5 fixes em `Comandos.cs` + 1 em `AutoTeste.cs`; confirmar que quer manter. **Não há commit/push feito.**
2. **Re-rodar** build + `tests\DEB.Core.Tests` (e `ARM_CULTURA=en-US`) no seu ambiente + **autoteste GstarCAD** (`ARMTESTE`) para confirmar CAD real.
3. **Escolher 1 item** do backlog. Sugestão imediata: **reduzir 23 CS0618** OU **completar aplicação metalico no host**. Trabalhar **um elemento por vez**.
4. **Atualizar `docs/00_escopo/coordenacao.md`** no fim. **Registrar nova decisão** em `escopo_organizado.md` se mudar arquitetura. **Não push.**

---

## 🧾 Onde parei (resumo de handoff)

- **Correções de build** já aplicadas e verificadas (`0 erros`, `1119 ✅`).
- **Doc de erros** corrigida: `erros_compilador_12.md`.
- **Este plano** criado para retomar: `plano_melhorias.md`.
- **Sem commits/push**; working tree contém mudanças. **Não alterar desenhos sem intenção.**
- **Nada da lista 🟡/🟢 foi executado**; são recomendações organizadas. A sessão não pretendia reescrever arquitetura sem você pedir.

---
*Arquivo vivo. Atualizar conforme progredir. `.md` não usado é `.md` apagado.*