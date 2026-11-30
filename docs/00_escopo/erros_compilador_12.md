# Documentação dos 12 Erros de Compilador Restantes — RESOLVIDO

**Status**: ✅ **CORRIGIDOS**. Build atual: `dotnet build PCEB.sln -c Release -p:DeployToRevit=false -p:NoWarn=MSB3277` → **0 erros, 22 avisos**. Testes: **1119/1119 aprovados** pt-BR + en-US.

> ⚠️ **Correção de classificação (29/11/2026).** Versão anterior classificava os 12 erros como "esperados platform-specific". **Isso estava incorreto.** São **4 bugs reais no código compartilhado `src/DEB.Cad/Comandos.cs`**, cada um **3×** porque `DEB.Cad` é compilado por plataforma (`DEB.ZWCAD`, `DEB.GstarCAD`, `DEB.AutoCAD`). Núcleo `DEB.Core` compilava isolado (não contém `Comandos.cs`). **12 ocorrências = 4 erros × 3 plataformas.** Corrigidos + verificados.
>
> **Lição**: se `DEB.Core`+testes buildam e só projetos CAD falham, ainda pode ser bug compartilhado - não assumir plataforma sem inspecionar a API do núcleo.

**Data original**: 29/11/2026 · **Resolução**: 29/11/2026

---

## 📊 Resumo

| Métrica | Antes | Depois |
|---------|-------|--------|
| Erros (ocorrências) | 12 | **0** |
| Tipos únicos | 4 | **0** |
| Plataformas | 3 | n/a |
| Avisos | 29 | **22** (23→22 após remover `SetTextHeight` redundante; restantes `CS0618`, não bloqueiam) |
| Testes núcleo | 1119 ✅ | 1119 ✅ (pt-BR + en-US) |
| Build | FALHA | **OK** |

Antes da refatoração `ARMPERFILI`/`ARMCHAPAALMA`→`ed.GetString()`, build tinha **48 erros**; após refatoração **12**; após correções abaixo **0**.

---

## ⚠️ Erro 1: CS1729 (3×) — CORRIGIDO

- **Local**: `Comandos.cs:977` (`ARMPERFILI`).
- **Era**: `var modelo = new PerfilIModelo(perfil, aco, comprimentos);`
- **Mensagem**: `"PerfilIModelo" não contém um construtor que aceita 3 argumentos`.
- **Causa**: `PerfilIModelo` é `sealed`, **não define construtor** (só implícito sem args). Não há construtor de 3 args.
- **Não é platform-specific**: `DEB.Core` compila; os 3 projetos CAD reportam.
- **Correção**: `var modelo = PerfilIModelo.De(perfil, aco, comprimentos);` — factory `public static PerfilIModelo De(PerfilI, AcoEstrutural, ComprimentosBarra, ...)` (`PerfilIModelo.cs:118`).
- **Padrão**: cálculo continua em `BarraAco`; **não duplicar**. ✅

## ⚠️ Erro 2: CS1061 `MassaChapa` em `PreviaPerfilI` (3×) — CORRIGIDO

- **Local**: `Comandos.cs:994` (`ARMPERFILI`).
- **Era**: `...{previa.MassaChapa:0.0}...`
- **Mensagem**: `'PreviaPerfilI' não contém uma definição para "MassaChapa"...`.
- **Causa**: `MassaChapa` **não existe** em `PreviaPerfilI`. (Existe em `PreviaChapaAlma`/`ChapaAlmaModelo`.) `PreviaPerfilI`→`Resultado.Massa`,`Modelo.Massa()`.
- **Correção**: `...{(previa.Resultado?.Massa ?? previa.Modelo.Massa()):0.0}...` (`ResultadoPerfilI.Massa => Modelo.Massa()`; `PerfilIModelo.Massa()` retorna 0 se Perfil null). ✅

## ⚠️ Erro 3: CS0136 `a` em escopo (3×) — CORRIGIDO

- **Local**: `Comandos.cs:1096` (`ARMCHAPAALMA`).
- **Era**: `foreach (var a in previa.Validar())...{a}`
- **Mensagem**: `Um local ou um parâmetro denominado "a" não pode ser declarado neste escopo...`.
- **Causa**: `ARMCHAPAALMA` já tem `double a = 75;` (excentricidade, `Comandos.cs:1054`). C# não permite `foreach` var `a` colidir com local `a`.
- **Correção**: `foreach (var verificacao in previa.Validar())...{verificacao}`.
- **Nota**: `ARMPERFILI` `foreach (var a in previa.Validar())` sem `double a`, por isso não errava; só `ARMCHAPAALMA`. ✅

## ⚠️ Erro 4: CS1061 `LarguraChapa` em `PreviaChapaAlma` (3×) — CORRIGIDO

- **Local**: `Comandos.cs:1102` (`ARMCHAPAALMA`).
- **Era**: `...{previa.LarguraChapa:0}...`
- **Mensagem**: `'PreviaChapaAlma' não contém uma definição para "LarguraChapa"...`.
- **Causa**: `LarguraChapa` **não existe** em `PreviaChapaAlma`; está em `ChapaAlmaModelo`. (`PreviaChapaAlma.Resumo()` usa `Modelo.LarguraChapa`.)
- **Correção**: `...{previa.Modelo.LarguraChapa:0}...`. ✅

---

## 📋 Avisos restantes (22, não bloqueiam)

Sumário mostra `22 Aviso(s), 0 Erro(s)`. **Não falha.** Principal: **`CS0618` Table obsoleto**:

| CS0618 | Arquivo | Obsoleto → novo |
|--------|---------|-----------------|
| `Table.HorizontalCellMargin` | ComandosTemplate.cs | `Cells[r,c].HorizontalLine.Margin` |
| `Table.VerticalCellMargin` | ComandosTemplate.cs | `Cells[r,c].VerticalLine.Margin` |
| `Table.SetColumnWidth(int,double)` | ComandosTemplate.cs, ServicoRA.cs | `Columns[col].Width` |
| `Table.SetTextHeight` | ComandosTemplate.cs, ServicoRA.cs | `Cells[r,c].TextHeight` (ComandosTemplate já redundante **removido**; `cel.TextHeight=h`) |
| `Table.SetMargin(...)` | ComandosTemplate.cs | `Cells[..].{Top,Bottom,Left,Right}Edge.Margin` |
| `Table.SetRowHeight` | ComandosTemplate.cs, ServicoRA.cs | `Rows[col].Height` |
| `Table.SetAlignment` | ServicoRA.cs | `Cells[r,c].Alignment` |
| `Table.SetTextString` | ServicoRA.cs | `Cells[r,c].TextString` |
| `Table.GetCellExtents(...)` | ServicoRA.cs, AutoTeste.cs | `Cells[r,c].GetExtents` |
| `Table.ColumnWidth(int)` | AutoTeste.cs | `Columns[col].Width` |

**Honesto**: 23→22 apenas removendo `tab.SetTextHeight(l,c,h);` **redundante** (já `cel.TextHeight=h`; `ComandosTemplate.cs`, verificado 0 erros + 1119 + 3 plataformas). **Não** reescrevi resto às cegas: **não posso verificar renderização Table em AutoCAD real** aqui nem se membros novos existem no **GstarCAD**; mudar renderização/quebrar build ≠ silenciar sem achar causa + não alterar desenho. **Concluir** exige AutoCAD 2026 + GstarCAD 2021 **autoteste** + `RegressaoVisual` comparando layout. Ver `docs/00_escopo/plano_melhorias.md`.

### Já corrigido aqui (reduziu 29→23, agora 22)
- `CS0105` using duplicado `DEB.Core.Calculo;` removido. (+3→0)
- `CS8321` `string N(...)` não usada `AutoTeste.cs` removida. (+3→0)
- `CS0618` `SetTextHeight` redundante removido. (23→22)

---

## 🔧 Patch aplicado

1. `Comandos.cs`: remover `using DEB.Core.Calculo;` duplicado.
2. `Comandos.cs:977`: `new PerfilIModelo(...)` → `PerfilIModelo.De(...)`.
3. `Comandos.cs:994`: `previa.MassaChapa` → `(previa.Resultado?.Massa ?? previa.Modelo.Massa())`.
4. `Comandos.cs:1096`: `foreach (var a in ...)` → `foreach (var verificacao in ...){verificacao}`.
5. `Comandos.cs:1102`: `previa.LarguraChapa` → `previa.Modelo.LarguraChapa`.
6. `AutoTeste.cs`: remover `string N(...)` não usada.
7. `ComandosTemplate.cs`: remover `tab.SetTextHeight(l,c,h);` redundante.

Verificação: `dotnet build PCEB.sln ...` → **0 Erro(s), 22 Aviso(s)**; `dotnet test tests\DEB.Core.Tests -c Release` → **1119** pt-BR; `ARM_CULTURA=en-US` → **1119**.

## Status

| Status | Qtd |
|--------|-----|
| Erros críticos | **0** |
| Erros platform-specific restantes | **0** |
| Avisos non-breaking | **22** (CS0618 + ...) |
| Build 0 erros | ✅ |
| Testes 1119/1119 pt-BR + en-US | ✅ |

> **Procedimento PCEB respeitado**: editar fonte com **Python/io UTF-8 ou a ferramenta `edit`**, **não** `Get-Content`/`Set-Content` do PowerShell 5.1 sem `-Encoding` (quebra acentos). Não silenciar sem achar causa. **Sem commit/push**.