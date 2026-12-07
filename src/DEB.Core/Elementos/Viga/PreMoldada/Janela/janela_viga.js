/* =====================================================================================
   PCEB — Janela de análise de viga · INTERFACE (D56)
   A página não calcula engenharia: listas, cálculo, folha 2D (o desenho do template que vai para o CAD), seções, fretagem,
   modelo 3D e relatório vêm do núcleo (DEB.Core, ServicoJanelaViga) pelas mensagens JSON. Aqui: formulário, lista, zoom da
   folha, gráficos das séries que o núcleo manda (tensões e força de protensão), abas, tema, divisórias e exportação.
   Hospedeiro: window.chrome.webview (CAD e Revit) ou, sem ele, a demonstração (respostas do núcleo gravadas em window.PCEB_DEMO).
   ===================================================================================== */
(function () {
  'use strict';
  const $ = id => document.getElementById(id);
  const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
  const fmt = (v, d = 2) => (v === null || v === undefined || !isFinite(v)) ? '—' : (+v).toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
  const num = s => { if (typeof s === 'number') return s; const f = parseFloat(String(s ?? '').trim().replace(/\s/g, '').replace(',', '.')); return isFinite(f) ? f : NaN; };
  const vir = s => String(s ?? '').replace('.', ',');
  const Q = new URLSearchParams(location.search);

  // ================================================================== PONTE COM O HOSPEDEIRO
  const host = window.chrome && window.chrome.webview;
  const DEMO = window.PCEB_DEMO || null;
  let seq = 0;
  const pend = new Map();
  function pedir(pedido, dados) {
    const id = ++seq, msg = Object.assign({ id, pedido, unidades: est.un }, dados || {});
    return new Promise((ok, falha) => {
      pend.set(id, { ok, falha });
      if (host) host.postMessage(JSON.stringify(msg));
      else setTimeout(() => receber(demoReceber(msg)), 15);
    });
  }
  function receber(r) {
    if (typeof r === 'string') { try { r = JSON.parse(r); } catch (e) { return; } }
    if (!r) return;
    if (r.id && pend.has(r.id)) { const p = pend.get(r.id); pend.delete(r.id); if (r.ok === false) p.falha(new Error(r.erro || 'erro')); else p.ok(r); return; }
    // mensagens do hospedeiro sem pedido: aviso (depois de aplicar no desenho) e recarregar a lista
    if (r.pedido === 'aviso') toast(r.texto || '', !!r.ruim);
    else if (r.pedido === 'recarregar') recarregar();
  }
  if (host) host.addEventListener('message', e => receber(e.data));

  // demonstração: as respostas do núcleo gravadas no arquivo; o cálculo de uma viga editada precisa do CAD ou do Revit
  function demoReceber(m) {
    const r = { id: m.id, pedido: m.pedido, ok: true };
    const erro = t => Object.assign(r, { ok: false, erro: t });
    if (!DEMO) return erro('Sem hospedeiro: abra a janela pelo CAD (ARMVIGAJANELA) ou pelo Revit.');
    const ini = DEMO.inicio[m.unidades] || DEMO.inicio.tf;
    switch (m.pedido) {
      case 'inicio': return Object.assign(r, JSON.parse(JSON.stringify(ini)));
      case 'listar': return Object.assign(r, { vigas: JSON.parse(JSON.stringify(ini.vigas)) });
      case 'unidades': return Object.assign(r, { unidades: ini.unidades });
      case 'padrao': return Object.assign(r, { viga: JSON.parse(JSON.stringify(DEMO.padrao)) });
      case 'calcular': {
        const it = est.vigas.find(v => v.viga === m.viga) || {};
        const tab = DEMO.resultados[m.unidades] || DEMO.resultados.tf;
        if (it.sujo || !tab[m.viga.id]) return erro('Demonstração (sem o núcleo): só as vigas de exemplo, como vieram, estão calculadas. Para calcular uma viga editada, abra a janela no CAD (ARMVIGAJANELA) ou no Revit.');
        return Object.assign(r, { resultado: tab[m.viga.id] });
      }
      case 'exportar': return m.formato === 'pdf' ? Object.assign(r, { corpo: corpoDemo(), nome: 'relatorio.pdf' }) : Object.assign(r, { html: documentoDemo(), nome: nomeArq() + '_relatorio.html', semHospedeiro: true });
      case 'aplicar': return erro('Demonstração: não há desenho para aplicar.');
      case 'dentes': return DEMO.dentes && DEMO.dentes[m.viga.id] ? Object.assign(r, JSON.parse(JSON.stringify(DEMO.dentes[m.viga.id])), { id: m.id }) : erro('Demonstração: sem os dentes desta viga.');
      case 'desenharDente': return erro('Demonstração (sem o núcleo): o desenho não acompanha a edição — abra a janela pelo CAD ou pelo Revit.');
      case 'gravarDentes': return erro('Demonstração: o catálogo de dentes só é gravado pelo CAD ou pelo Revit.');
      case 'mapa': return erro('Demonstração (sem o núcleo): só a variante padrão do mapa vem gravada; as outras situações e grandezas o núcleo desenha — abra a janela pelo CAD ou pelo Revit.');
      case 'corrigir': return erro('Demonstração: a correção recalcula a viga — abra a janela pelo CAD ou pelo Revit.');
      default: return erro('Demonstração: pedido "' + m.pedido + '" não disponível.');
    }
  }

  // ================================================================== ESTADO
  const CHAVE = 'pceb.janela-viga.v2';
  const pref = (() => { try { return JSON.parse(localStorage.getItem(CHAVE) || '{}'); } catch (e) { return {}; } })();
  const est = Object.assign({ un: 'tf', tema: 'escuro', aba: null, hInf: 270, inf: true, cols: { vigas: true, dados: true, secoes: true }, larg: {}, fechados: [], colunas: {} }, pref);
  est.vigas = []; est.sel = -1; est.res = {}; est.opcoes = null; est.unidades = null; est.hospedeiro = null; est.modo = '2d';
  if (Q.has('tema')) est.tema = Q.get('tema') === 'claro' ? 'claro' : 'escuro';
  if (Q.has('un')) est.un = Q.get('un') === 'kN' ? 'kN' : 'tf';
  if (Q.has('inf')) est.hInf = clamp(parseInt(Q.get('inf'), 10) || 270, 120, 900);
  // parâmetros de teste na URL (tema, unidades…) valem só nesta abertura: não vão para as preferências gravadas
  const SEM_GRAVAR = ['tema', 'un', 'inf', 'ocultar', 'aba', 'dlg'].some(k => Q.has(k));
  function gravarPref() { if (SEM_GRAVAR) return; try { localStorage.setItem(CHAVE, JSON.stringify({ un: est.un, tema: est.tema, aba: est.aba, hInf: est.hInf, inf: est.inf, cols: est.cols, larg: est.larg, fechados: est.fechados, colunas: est.colunas })); } catch (e) { } }
  const item = () => est.vigas[est.sel];
  const viga = () => item() ? item().viga : null;
  const U = k => (est.unidades && est.unidades[k]) || { s: '', f: 1 };

  // ================================================================== FORMULÁRIO
  const get = (o, path) => path.split('.').reduce((a, k) => (a == null ? a : a[k]), o);
  const set = (o, path, val) => { const ks = path.split('.'); let a = o; for (let i = 0; i < ks.length - 1; i++) { if (a[ks[i]] == null) a[ks[i]] = {}; a = a[ks[i]]; } a[ks[ks.length - 1]] = val; };
  // campo numérico: valores do template são texto com ponto; entrada/coef/protensão são números; data-u converte só para mostrar
  function valorTela(path, u) {
    const v = get(viga(), path);
    if (v === undefined || v === null || v === '') return '';
    if (u) { const f = U(u).f; const x = num(v) * f; return isFinite(x) ? vir(+x.toFixed(est.un === 'kN' ? 4 : 2)) : ''; }
    return vir(v);
  }
  const attrs = o => `${o.iff ? ` data-if="${o.iff}"` : ''}${o.tip ? ` title="${esc(o.tip)}"` : ''}`;
  const F = (path, label, un, o = {}) => `<label class="f${o.wide ? ' wide' : ''}"${attrs(o)}><span>${label}</span><div class="iu"><input type="text" inputmode="decimal" data-p="${path}"${o.u ? ` data-u="${o.u}"` : ''}${o.txt ? ' data-txt="1"' : ''}${o.vazio ? ` data-vazio="1" placeholder="${esc(o.vazio)}"` : ''} value="${esc(valorTela(path, o.u))}"${o.ro ? ' readonly' : ''}><i>${o.u ? U(o.u).s : (un || '')}</i></div></label>`;
  const T = (path, label, o = {}) => `<label class="f${o.wide ? ' wide' : ''}"${attrs(o)}><span>${label}</span><div class="iu"><input type="text" class="txt" data-p="${path}" data-t="s" value="${esc(get(viga(), path) ?? '')}"><i></i></div></label>`;
  const S = (path, label, opts, o = {}) => `<label class="f${o.wide ? ' wide' : ''}"${attrs(o)}><span>${label}</span><div class="iu"><select data-p="${path}" data-t="s">${opts.map(([k, t]) => `<option value="${esc(k)}"${String(get(viga(), path)) === String(k) ? ' selected' : ''}>${esc(t)}</option>`).join('')}</select><i>${o.un || ''}</i></div></label>`;
  const C = (path, label, o = {}) => `<label class="ck${o.wide ? ' wide' : ''}"${attrs(o)}><input type="checkbox" data-p="${path}" data-t="${o.simnao ? 'sn' : 'b'}"${(o.simnao ? get(viga(), path) === 'Sim' : get(viga(), path)) ? ' checked' : ''}><span>${label}</span></label>`;
  const card = (id, titulo, corpo, o = {}) => `<details class="card" data-card="${id}"${o.iff ? ` data-if="${o.iff}"` : ''}${(est.fechados || []).includes(id) ? '' : ' open'}><summary>${titulo}</summary><div class="cbody">${corpo}</div></details>`;
  const ops = l => (l || []).map(s => [s, s]);
  const RAMOS = [['2', '2 ramos'], ['4', '4 ramos'], ['6', '6 ramos']];   // estribos da alma por zona (D63, item 5)
  // tabelas editáveis dos cartões com colunas de largura ajustável (arrastando a divisa do cabeçalho, como as divisórias da janela;
  // duplo clique volta ao padrão). As larguras iniciais (px) mostram o conteúdo inteiro — bitola "12,7" no seletor, "kgf/m²" — e a
  // tabela rola na horizontal dentro do cartão quando a coluna de dados é estreita. Ficam gravadas nas preferências (localStorage).
  const COLS = {
    // somas ≤ 260 px: cabem na coluna de dados estreita (1366×768); os títulos quebram em duas linhas
    laje: [42, 48, 42, 34, 22, 62], viga: [50, 70, 42], pont: [16, 50, 56, 56, 18],
    cord: [14, 35, 28, 51, 35, 35, 32, 18], vert: [16, 56, 56, 18],
  };
  const largCols = id => { const s = (est.colunas || {})[id], d = COLS[id]; return Array.isArray(s) && s.length === d.length && s.every(x => isFinite(x) && x >= 14) ? s.slice() : d.slice(); };
  function tabela(id, cab, corpo) {
    const w = largCols(id), tot = w.reduce((a, b) => a + b, 0);
    return `<div class="tbw"><table class="tb tbr" data-tab="${id}" style="width:${tot}px"><colgroup>${w.map(x => `<col style="width:${x}px">`).join('')}</colgroup>`
      + `<thead><tr>${cab.map((c, i) => { const [h, tip] = Array.isArray(c) ? c : [c, '']; return `<th${tip ? ` title="${esc(tip)}"` : ''}>${h}<span class="rz" data-tab="${id}" data-col="${i}" title="Arraste para ajustar a largura (duplo clique: padrão)"></span></th>`; }).join('')}</tr></thead>`
      + `<tbody>${corpo}</tbody></table></div>`;
  }
  function gravarLarguras(tab) {
    est.colunas = Object.assign({}, est.colunas || {});
    est.colunas[tab.dataset.tab] = [...tab.querySelectorAll('col')].map(c => Math.round(parseFloat(c.style.width) || 0));
    gravarPref();
  }
  document.addEventListener('pointerdown', e => {
    const rz = e.target.closest && e.target.closest('.rz'); if (!rz) return;
    e.preventDefault(); e.stopPropagation();
    const tab = rz.closest('table'), cols = [...tab.querySelectorAll('col')], col = cols[+rz.dataset.col];
    const x0 = e.clientX, w0 = parseFloat(col.style.width) || col.getBoundingClientRect().width, t0 = parseFloat(tab.style.width) || tab.getBoundingClientRect().width;
    rz.classList.add('ativo'); try { rz.setPointerCapture(e.pointerId); } catch (er) { }
    const mover = ev => { const w = Math.max(14, w0 + ev.clientX - x0); col.style.width = w + 'px'; tab.style.width = (t0 - w0 + w) + 'px'; };
    const soltar = () => { rz.classList.remove('ativo'); rz.removeEventListener('pointermove', mover); rz.removeEventListener('pointerup', soltar); rz.removeEventListener('pointercancel', soltar); gravarLarguras(tab); };
    rz.addEventListener('pointermove', mover); rz.addEventListener('pointerup', soltar); rz.addEventListener('pointercancel', soltar);
  }, true);
  document.addEventListener('dblclick', e => {
    const rz = e.target.closest && e.target.closest('.rz'); if (!rz) return;
    const tab = rz.closest('table'), cols = [...tab.querySelectorAll('col')], i = +rz.dataset.col, d = COLS[tab.dataset.tab];
    if (!d) return;
    cols[i].style.width = d[i] + 'px';
    tab.style.width = cols.reduce((a, c) => a + (parseFloat(c.style.width) || 0), 0) + 'px';
    gravarLarguras(tab);
  });
  // tabela "Cordoalhas" do template: linhas por ";", células por "|" (fiada|qtd|bitola|isolE|isolD|força)
  const lerTab = s => String(s || '').split(';').map(l => l.trim()).filter(Boolean).map(l => l.split('|').map(c => c.trim()));
  const gravarTab = rows => rows.map(r => r.map(c => String(c ?? '').replace(/[|;]/g, '')).join('|')).join(';');
  function formHTML() {
    const v = viga(), o = est.opcoes || {};
    const info = `<div class="grid2">
      ${T('valores.Nome', 'Nome')}
      ${S('valores.Protendida', 'Tipo', [['Não', 'Armada (CA)'], ['Sim', 'Protendida (pré-tração)']])}
      ${S('forma', 'Seção', (o.formas || []).map(f => [f.id, f.rotulo]), { wide: true })}
      ${F('valores.B', 'b (alma)', 'cm', { ro: poli(v), tip: poli(v) ? 'Pelo polígono: a menor largura (alma)' : '' })}${F('valores.H', 'h', 'cm', { ro: poli(v), tip: poli(v) ? 'Pelo polígono' : '' })}
      ${parSecaoHTML(v, o)}
      <div class="wide" data-if="forma:P">${vertHTML(v)}</div>
      ${S('valores.Aba', 'Lado da aba', ops((o.opAba || []).filter(a => !/^Sem/.test(a))), { iff: 'forma:L,aba', wide: true })}
      ${F('valores.AbaLargura', 'aba: balanço', 'cm', { iff: 'forma:T,Ti,L,aba' })}${F('valores.AbaAltura', 'aba: altura', 'cm', { iff: 'forma:T,Ti,L,aba' })}
      ${F('valores.AbaAlturaPonta', 'aba: altura na ponta', 'cm', { iff: 'forma:aba', tip: '0 = igual à altura (retangular)' })}${F('valores.AbaBase', 'aba: fundo acima do fundo', 'cm', { iff: 'forma:aba' })}
      ${F('valores.L', 'Comprimento', 'cm', { tip: 'Comprimento total da peça' })}${S('valores.ClasseAgressividade', 'Agressividade', ops(o.opClasseAgressividade).map(([k]) => [k, 'CAA ' + k]))}
      ${F('valores.Fck', 'fck', 'MPa')}${F('valores.FcjSaque', 'fcj (saque/liberação)', 'MPa', { tip: 'Resistência na liberação da protensão e no saque' })}
      ${F('valores.CobFundo', 'cobr. fundo', 'cm')}${F('valores.CobTopo', 'cobr. topo', 'cm')}
      ${F('valores.CobLateral', 'cobr. laterais', 'cm')}${F('valores.CobPontas', 'cobr. pontas', 'cm')}
      ${C('valores.CobAlternativa', 'Cobrimento como alternativa projetual', { wide: true, simnao: true, tip: 'D59: cobrimento abaixo do mínimo normativo (NBR 6118 Tab. 7.2 com as reduções da NBR 9062) adotado pelo engenheiro, sob responsabilidade dele: a verificação sai CONFERIR (alternativa projetual), não NÃO ATENDE' })}
      ${S('valores.ExtE', 'Ponta esquerda', ops(o.opExtE))}${S('valores.ExtD', 'Ponta direita', ops(o.opExtE))}
      <button type="button" class="mini wide" data-dlg="dentes" title="Catálogo de dentes Gerber (forma e armadura), dentes calculados e consolo/aba desta viga">Dentes e consolos…</button>
      ${C('valores.SegEstagio', 'Capa de 2º estágio', { wide: true, simnao: true })}
      ${F('valores.SegEstagioCapa', 'e,laje (espessura da capa)', 'cm', { iff: 'capa', tip: 'Espessura da capa acima da laje (a mesa colaborante); sem laje, a altura do 2º estágio sobre a peça' })}${F('entrada.fckCapa', 'fck da capa', 'MPa', { iff: 'capa' })}
      ${S('valores.SegEstagioA', 'Capa: a (momentos nulos)', ops(o.opSegEstagioA), { iff: 'capa', wide: true, tip: 'NBR 6118, 14.6.2.2: distância entre os pontos de momento nulo da mesa colaborante (ℓ = vão de cálculo)' })}
      ${F('valores.SegEstagioB2E', 'b2 esquerda', 'cm', { iff: 'capa', tip: 'Distância livre até a viga vizinha à esquerda (0 = sem limite: viga de borda ou central); b1 ≤ 0,5·b2' })}${F('valores.SegEstagioB2D', 'b2 direita', 'cm', { iff: 'capa', tip: 'Distância livre até a viga vizinha à direita (0 = sem limite)' })}
      ${F('valores.SegEstagioHLaje', 'h,laje (altura da laje)', 'cm', { iff: 'capa', tip: 'D70: altura da laje sobre a peça = altura da nervura do 2º estágio entre as pontas das lajes (0 = a capa assenta na peça)' })}${F('valores.SegEstagioBNervura', 'b,2ºestágio (nervura)', 'cm', { iff: 'capa', vazio: 'topo da peça', tip: 'D70: largura da nervura sobre a peça, centrada no topo (vazio = o topo da peça); só com h,laje > 0' })}
      ${F('valores.SegEstagioMesaE', 'b1 (mesa à esquerda)', 'cm', { iff: 'capa', vazio: 'pela norma', tip: 'D70: largura da capa à esquerda da nervura (vazio = automático pela NBR 6118, 14.6.2.2; 0 = sem mesa); acima do limite da norma, conferir' })}${F('valores.SegEstagioMesaD', 'b2 (mesa à direita)', 'cm', { iff: 'capa', vazio: 'pela norma', tip: 'D70: largura da capa à direita da nervura (vazio = automático pela norma; 0 = sem mesa). Não é a distância à viga vizinha' })}
    </div>`;
    const lj = (k, n, d) => `<tr><td${d ? ` title="${esc(d)}"` : ''}>${n}</td><td><input type="text" inputmode="decimal" data-p="entrada.${k}.valor" data-u="superficie" value="${esc(valorTela('entrada.' + k + '.valor', 'superficie'))}"></td><td>${U('superficie').s}</td><td><input type="text" inputmode="decimal" data-p="entrada.${k}.vao" value="${esc(valorTela('entrada.' + k + '.vao'))}"></td><td>m</td><td class="n calc" data-out="lin-${k}"></td></tr>`;
    const vg = (k, n) => `<tr><td>${n}</td><td><input type="text" inputmode="decimal" data-p="entrada.${k}" data-u="linear" value="${esc(valorTela('entrada.' + k, 'linear'))}"></td><td>${U('linear').s}</td></tr>`;
    const pont = (v.entrada.pontuais || []).map((q, k) => `<tr><td class="idx">${k + 1}</td><td><input type="text" inputmode="decimal" data-p="entrada.pontuais.${k}.x" value="${esc(valorTela('entrada.pontuais.' + k + '.x'))}"></td><td><input type="text" inputmode="decimal" data-p="entrada.pontuais.${k}.g" data-u="forca" value="${esc(valorTela('entrada.pontuais.' + k + '.g', 'forca'))}"></td><td><input type="text" inputmode="decimal" data-p="entrada.pontuais.${k}.q" data-u="forca" value="${esc(valorTela('entrada.pontuais.' + k + '.q', 'forca'))}"></td><td><button type="button" class="del" data-del="pont" data-k="${k}" title="Remover carga">×</button></td></tr>`).join('');
    const cargas = `
      <div class="tt">CARGA DA LAJE</div>
      ${tabela('laje', ['TIPO', 'VALOR', 'UN.', 'VÃO INF.', 'UN.', `LINEAR (${U('linear').s})`], lj('lajePP', 'PP,laje', 'Peso próprio da laje: chega à peça antes da capa (sequência de construção) e entra na peça isolada.') + lj('lajeCP', 'CP,laje', 'Permanentes depois da capa (revestimento, forro, alvenaria). Se incluir o peso da laje, ponha esse peso em PP,laje.') + lj('lajeSC', 'SC,laje'))}
      <div class="tt">CARGA DA VIGA</div>
      ${tabela('viga', ['TIPO', 'VALOR', 'UN.'], `
        <tr><td data-out="ppvrot">PP,viga</td><td class="n calc" data-out="ppv"></td><td>${U('linear').s}</td></tr>
        <tr data-if="capa"><td>PP,capa</td><td class="n calc" data-out="ppc"></td><td>${U('linear').s}</td></tr>
        ${vg('vigaCP', 'CP,viga')}${vg('vigaSC', 'SC,viga')}`)}
      <div class="tt">CARGAS PONTUAIS</div>
      ${tabela('pont', ['#', 'X (cm)', `G (${U('forca').s})`, `Q (${U('forca').s})`, ''], pont || '<tr><td colspan="5" class="vazio">sem cargas pontuais</td></tr>')}
      <button type="button" class="mini" data-add="pont">+ carga pontual</button>
      <p class="nota">Valores característicos. O peso próprio da viga e da capa é calculado pelo núcleo.</p>`;
    const par = `<div class="grid2">
      ${F('entrada.apoioE', 'Apoio esq. (da ponta)', 'cm', { tip: '0 = na ponta da viga (a favor da segurança)' })}${F('entrada.apoioD', 'Apoio dir. (da ponta)', 'cm')}
      ${F('valores.ApoioComp', 'Comprimento do apoio (neoprene)', 'cm', { wide: true, tip: 'Na direção da viga: área do nó do apoio no modelo de bielas e tirantes do dente Gerber (D61)' })}
      ${C('entrada.rotulado', 'Modelo rotulado')}${C('entrada.semirrigido', 'Modelo semirrígido')}
      ${F('entrada.alfaRE', 'αR esquerdo', '', { iff: 'semi', tip: 'Fator de restrição à rotação (NBR 9062 5.1.2.3); 1 = engaste' })}${F('entrada.alfaRD', 'αR direito', '', { iff: 'semi' })}
      ${F('entrada.rigidezSecante', 'Rigidez secante', '× Eci·Ic', { iff: 'semi', wide: true, tip: 'NBR 6118 15.7.3: 0,4 (As′ ≠ As) ou 0,5 (As′ = As)' })}
      ${S('entrada.ligTipologia', 'Conferir αR pela ligação', [['', 'Não conferir'], ...(o.tipologiasLigacao || []).map(t => [t.id, t.rotulo])], { iff: 'semi', wide: true, tip: 'NBR 9062 5.1.2.10 e Tabela 1 (D76): com o 2º estágio, o αR que a negativa proposta na capa dá × o αR adotado (K52)' })}
      ${F('entrada.ligLa', 'La', 'cm', { iff: 'semi', tip: 'Da face do pilar ao centro de giro no apoio da viga (região da ligação, 5.1.2.10)' })}${F('entrada.ligPhi', 'ϕ da continuidade', 'mm', { iff: 'semi', tip: 'Diâmetro equivalente: média ponderada das barras da negativa dentro e fora do pilar. Também a bitola da negativa na capa (K53: barras e comprimento; K54: My,lim)' })}${S('entrada.ligContinuidade', 'Negativa na ligação', [['continua', 'Contínua sobre o apoio'], ['traspasse', 'Emenda por traspasse (ℓ0t)'], ['luva', 'Emenda por luva']], { iff: 'semi', wide: true, tip: 'Como a negativa da capa passa pela ligação (K53): contínua = só o comprimento de cada lado; traspasse = a barra avança ℓ0t além da ponta (NBR 6118 9.5.2.2, 100% emendadas); luva = sem traspasse' })}
      ${C('entrada.torcao', 'Torção (laje na aba)', { wide: true })}
      ${C('entrada.obliqua', 'Flexão oblíqua (linha neutra inclinada)', { wide: true, tip: 'D57: integração biaxial do polígono (NBR 6118, 17.2); seções assimétricas e cargas laterais' })}
      ${F('entrada.lateralG', 'Lateral G', '', { u: 'linear', iff: 'obliqua', tip: 'Carga horizontal característica no plano da seção (permanente)' })}${F('entrada.lateralQ', 'Lateral Q', '', { u: 'linear', iff: 'obliqua', tip: 'Carga horizontal característica (variável: vento, telhado)' })}
      ${C('entrada.torcaoSecao', 'Torção da seção (CG fora do centro de torção)', { wide: true, tip: 'D57: as cargas verticais pelo CG; o centro de torção sai do polígono' })}
      ${C('entrada.estagios', 'Estágios de construção (peça sozinha → composta)', { wide: true, tip: 'D57: PP + capa + laje na peça sem solidarização; CP e SC na seção composta' })}
      ${F('coef.gamaG', 'γg', '')}${F('coef.gamaQ', 'γq', '')}
      ${F('coef.psi1', 'ψ1', '')}${F('coef.psi2', 'ψ2', '')}
    </div><p class="nota">O dimensionamento usa a envoltória dos modelos ligados (D51).</p>`;
    const grupos = lerTab(v.valores.Cordoalhas);
    const bits = (o.bitolasCordoalha || ['9.5', '12.7', '15.2']);
    const gr = grupos.map((g, k) => `<tr><td class="idx">${k + 1}</td>${[0, 1].map(c => `<td><input type="text" inputmode="numeric" data-g="${k}" data-c="${c}" value="${esc(vir(g[c] ?? ''))}"></td>`).join('')}<td><select data-g="${k}" data-c="2">${bits.map(b => `<option value="${b}"${String(g[2]) === b ? ' selected' : ''}>${vir(b)}</option>`).join('')}</select></td>${[3, 4, 5].map(c => `<td><input type="text" inputmode="decimal" data-g="${k}" data-c="${c}" value="${esc(vir(g[c] ?? ''))}"></td>`).join('')}<td><button type="button" class="del" data-del="grupo" data-k="${k}" title="Remover grupo">×</button></td></tr>`).join('');
    const prot = `
      ${tabela('cord', ['#', ['FIADA', '1 = 5 cm do fundo; grade de 5 cm'], 'QTD', ['Ø (mm)', 'Bitola da cordoalha'], ['ISO E (cm)', 'Isolamento na ponta esquerda (0 = aderente)'],
        ['ISO D (cm)', 'Isolamento na ponta direita (0 = aderente)'], ['F (tf)', 'Força por cordoalha'], ''], gr || '<tr><td colspan="8" class="vazio">sem cordoalhas</td></tr>')}
      <button type="button" class="mini" data-add="grupo">+ grupo de cordoalhas</button>
      <p class="nota" data-out="protinfo"></p>
      <div class="grid2">
        ${F('protensao.idade', 'Idade na liberação', 'dias')}${F('protensao.umidade', 'Umidade', '%')}
        ${F('protensao.pista', 'Compr. da pista', 'm')}${F('protensao.acomodacao', 'Acomodação anc.', 'mm')}
        ${S('valores.NivelProtensao', 'Nível de protensão', [['Pela CAA', 'pela CAA (pré-tração)'], ['1 - parcial', '1 — parcial'], ['2 - limitada', '2 — limitada'], ['3 - completa', '3 — completa']], { wide: true, tip: 'NBR 6118, Tabela 13.4; o nível é da viga (vale também no CAD)' })}
        ${F('protensao.cargaConstrucao', 'Carga de construção', '', { u: 'superficie', iff: 'capa', tip: 'Na concretagem da capa (sobre a largura de influência)' })}${C('protensao.escorado', 'Capa com a viga escorada', { iff: 'capa' })}
        ${C('valores.LiberacaoGradual', 'Liberação gradual', { wide: true, simnao: true })}
      </div><p class="nota">Aço CP-190 RB, Ep = 200 GPa; σpi = F/Ap,1 ≤ 0,77·fptk (9.6.1.2.1). Cada grupo com bitola, força e isolamento próprios (D55).</p>`;
    const det = `<div class="grid2">
      ${S('valores.EstBitola', 'Estribo: bitola', ops(o.bitolasEstribo), { un: 'mm' })}${F('valores.EstEspVao', 'Estribo no vão', 'cm')}
      ${F('valores.EstZonaPonta', 'Zona das pontas', 'cm')}${F('valores.EstEspPonta', 'Estribo nas pontas', 'cm')}
      ${S('valores.EstRamosPonta', 'Ramos nas pontas', RAMOS, { tip: '4 ramos = 2 estribos iguais sobrepostos; 6 ramos = 3 (D63, item 5)' })}${S('valores.EstRamosVao', 'Ramos no vão', RAMOS, { tip: '4 ramos = 2 estribos iguais sobrepostos; 6 ramos = 3 (D63, item 5)' })}
      ${F('valores.Quantidade', 'Quantidade de peças', '')}${C('valores.Alcas', 'Alças de içamento', { simnao: true })}
    </div><p class="nota">Partida do padrão do escritório: o cálculo só reforça (D40).</p>
      <button type="button" class="mini" data-act="armaba" title="Longitudinais, estribos, pele, aba, ressalto, aberturas, alças, cobrimentos…">todas as armaduras: aba ARMADURAS ▸</button>`;
    const rad = (path, lista, cur) => (lista || []).map(q => `<label class="rd${q.ativo ? '' : ' dis'}"><input type="radio" name="${path}" data-p="${path}" data-t="s" value="${q.id}"${cur === q.id ? ' checked' : ''}${q.ativo ? '' : ' disabled'}><span>${esc(q.rotulo)}${q.ativo ? '' : ' — em breve'}</span></label>`).join('');
    const solver = `<div class="radios">${rad('solver', o.solvers, v.solver)}</div><p class="nota">O cálculo roda no núcleo do PCEB (C#, SolverBarras).</p>`;
    const tipoA = `<div class="radios">${rad('tipoAnalise', o.tiposAnalise, v.tipoAnalise)}</div>`;
    return card('info', 'INFORMAÇÕES DA VIGA', info) + card('cargas', 'CARREGAMENTOS', cargas) + card('param', 'PARÂMETROS DA ANÁLISE', par)
      + card('prot', 'PROTENSÃO', prot, { iff: 'prot' }) + card('det', 'DETALHAMENTO', det) + card('solver', 'ESCOLHA DO SOLVER', solver) + card('tipoA', 'TIPO DE ANÁLISE', tipoA);
  }
  // seção poligonal (D57): digitada (P) ou pelos geradores I, calha U e terça T com parâmetros
  const GERADORES = ['I', 'U', 'terca'];
  const poli = v => v.forma === 'P' || GERADORES.includes(v.forma);
  function parSecaoHTML(v, o) {
    const ps = o.parametrosSecao || {};
    return GERADORES.map(g => (ps[g] || []).map(p => {
      const val = v.secao && v.secao[p.nome] !== undefined ? vir(v.secao[p.nome]) : '';
      return `<label class="f" data-if="forma:${g}" title="${esc(p.rotulo)}"><span>${esc(p.rotulo)}</span><div class="iu"><input type="text" inputmode="decimal" data-p="secao.${p.nome}" placeholder="${esc(vir(p.padrao))}" value="${esc(val)}"><i>cm</i></div></label>`;
    }).join('')).join('') + `<p class="nota wide" data-if="forma:I,U,terca">Gerador de seção (D57): o polígono, as propriedades e o padrão de armadura saem dos parâmetros; vazio = o padrão.</p>`;
  }
  function vertHTML(v) {
    const vt = v.poligono || [];
    return `<div class="tt">VÉRTICES DA SEÇÃO DO VÃO (cm) — contorno em ordem, sem repetir o 1º</div>
      <div class="polyed"><div class="polytab">${tabela('vert', ['#', 'x', 'y', ''], vt.map((q, k) => `<tr><td class="idx">${k + 1}</td><td><input type="text" inputmode="decimal" data-p="poligono.${k}.0" value="${esc(vir(q[0]))}"></td><td><input type="text" inputmode="decimal" data-p="poligono.${k}.1" value="${esc(vir(q[1]))}"></td><td><button type="button" class="del" data-del="vert" data-k="${k}" title="Remover vértice">×</button></td></tr>`).join(''))}
      <button type="button" class="mini" data-add="vert">+ vértice</button></div>
      <div class="polyprev"><div data-out="polysvg"></div><div class="nota" data-out="polyprop"></div></div></div>
      <details class="cola"><summary>colar vértices como texto ("x;y" por linha)</summary><textarea id="polyTxt" spellcheck="false" placeholder="-20;0&#10;20;0&#10;20;15&#10;...">${esc(vt.map(q => vir(q[0]) + ';' + vir(q[1])).join('\n'))}</textarea><button type="button" class="mini" data-act="colar">aplicar texto</button></details>`;
  }
  function condicao(c) {
    const v = viga(); if (!v) return false;
    if (c === 'prot') return v.valores.Protendida === 'Sim';
    if (c === 'capa') return v.valores.SegEstagio === 'Sim';
    if (c === 'semi') return !!v.entrada.semirrigido;
    if (c === 'obliqua') return !!v.entrada.obliqua;
    if (c.startsWith('forma:')) return c.slice(6).split(',').includes(v.forma);
    return true;
  }
  function visibilidade() { document.querySelectorAll('#form [data-if]').forEach(el => { el.hidden = !condicao(el.dataset.if); }); }
  // saídas do formulário que vêm do núcleo (último cálculo desta viga) e a prévia do contorno digitado
  function saidasForm() {
    const v = viga(); if (!v) return;
    const r = est.res[item().id], cg = r && r.cargas || {}, L = U('linear');
    const put = (k, x) => { const el = document.querySelector(`[data-out="${k}"]`); if (el) el.textContent = x === undefined ? '—' : fmt(x * L.f, est.un === 'kN' ? 2 : 0); };
    put('lin-lajePP', cg.lajePP); put('lin-lajeCP', cg.lajeCP); put('lin-lajeSC', cg.lajeSC); put('ppv', cg.ppViga); put('ppc', cg.ppCapa);
    // D59: peso próprio por trecho de seção — a linha mostra a média e o rótulo diz que é por trecho (os valores no título)
    const ppr = document.querySelector('[data-out="ppvrot"]'); if (ppr) { ppr.textContent = cg.ppPorTrecho ? 'PP,viga (média; por trecho)' : 'PP,viga'; ppr.title = cg.ppTrechos || ''; }
    const pi = document.querySelector('[data-out="protinfo"]'); if (pi) pi.textContent = r && r.protInfo ? r.protInfo : '';
    const ps = document.querySelector('[data-out="polysvg"]'), pr = document.querySelector('[data-out="polyprop"]');
    if (ps && v.forma === 'P') {
      const pts = (v.poligono || []).map(q => [num(q[0]), -num(q[1])]).filter(q => isFinite(q[0]) && isFinite(q[1]));
      if (pts.length >= 3) {
        const xs = pts.map(q => q[0]), ys = pts.map(q => q[1]), x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = Math.min(...ys), y1 = Math.max(...ys), pd = Math.max(x1 - x0, y1 - y0, 1) * 0.08;
        ps.innerHTML = `<svg viewBox="${x0 - pd} ${y0 - pd} ${x1 - x0 + 2 * pd} ${y1 - y0 + 2 * pd}"><polygon points="${pts.map(q => q.join(',')).join(' ')}" class="pp"/>${pts.map((q, k) => `<circle cx="${q[0]}" cy="${q[1]}" r="${pd * 0.18}" class="pv"/><text x="${q[0] + pd * 0.25}" y="${q[1] - pd * 0.2}" font-size="${pd * 0.6}">${k + 1}</text>`).join('')}</svg>`;
      } else ps.innerHTML = '';
      const p = r && r.poligono;
      if (pr) pr.innerHTML = p ? `A = ${fmt(p.A, 1)} cm²<br>I = ${fmt(p.I, 0)} cm⁴<br>yg = ${fmt(p.yc, 2)} cm (da base)<br>h = ${fmt(p.h, 1)} cm · bw,mín = ${fmt(p.bwMin, 1)} cm<br><small>(núcleo)</small>` : 'propriedades: calcule';
    }
  }
  function montarForm() { if (!viga()) { $('form').innerHTML = '<p class="vazio">Nenhuma viga.</p>'; return; } $('form').innerHTML = formHTML(); visibilidade(); saidasForm(); armAtualizar(); }
  function aplicarCampo(el) {
    const path = el.dataset.p; if (!path) return false;
    const v = viga();
    if (el.dataset.t === 'b') { set(v, path, el.checked); return true; }
    if (el.dataset.t === 'sn') { set(v, path, el.checked ? 'Sim' : 'Não'); return true; }
    if (el.dataset.t === 's') { set(v, path, el.value); return true; }
    const txt = el.value.trim(), x = num(txt);
    el.classList.toggle('ruim', txt !== '' && !isFinite(x));
    if (txt !== '' && !isFinite(x)) return false;
    // campo que aceita vazio (D70: b,2ºestágio e as mesas b1/b2; vazio = automático)
    if (path.startsWith('valores.')) { set(v, path, txt === '' ? (el.dataset.vazio ? '' : '0') : String(x)); return true; }
    if (path.startsWith('poligono.')) { const [, k, c] = path.split('.'); v.poligono[+k][+c] = isFinite(x) ? x : 0; return true; }
    if (path.startsWith('secao.')) { v.secao = v.secao || {}; const k = path.slice(6); if (txt === '') delete v.secao[k]; else v.secao[k] = x; return true; }
    const f = el.dataset.u ? U(el.dataset.u).f : 1;
    set(v, path, isFinite(x) ? x / f : 0);
    return true;
  }
  function sujar() { const it = item(); if (!it) return; it.sujo = true; it.nome = it.viga.valores.Nome || it.nome; it.tipo = it.viga.valores.Protendida === 'Sim' ? 'CP' : 'CA'; it.secao = rotSecao(it.viga); }
  const rotSecao = v => v.forma === 'P' ? 'poligonal' : v.forma === 'I' ? `I ${vir(v.valores.H)}` : v.forma === 'U' ? 'calha U' : v.forma === 'terca' ? 'terça T' : `${vir(v.valores.B)}×${vir(v.valores.H)}`;
  $('form').addEventListener('input', e => {
    const el = e.target;
    if (el.dataset.g !== undefined) {
      const rows = lerTab(viga().valores.Cordoalhas), k = +el.dataset.g, c = +el.dataset.c;
      const x = num(el.value); el.classList.toggle('ruim', el.value.trim() !== '' && !isFinite(x) && el.tagName !== 'SELECT');
      while (rows[k].length < 6) rows[k].push('0');
      rows[k][c] = el.tagName === 'SELECT' ? el.value : (isFinite(x) ? String(x) : rows[k][c]);
      viga().valores.Cordoalhas = gravarTab(rows); sujar(); armAtualizar(); agendar(); return;
    }
    if (el.type === 'radio' || el.tagName === 'SELECT' || el.type === 'checkbox') return;   // tratados no "change"
    if (!aplicarCampo(el)) return;
    sujar(); sincronizar('#conteudoInf', el.dataset.p);
    if (el.dataset.p === 'valores.Nome') listaVigas();
    if (el.dataset.p && el.dataset.p.startsWith('poligono.')) saidasForm();
    agendar();
  });
  // nome alterado: reordena ao sair do campo (durante a digitação a lista não pula)
  $('form').addEventListener('change', e => { if (e.target.dataset.p === 'valores.Nome') { ordenar(); listaVigas(); } });
  $('form').addEventListener('change', e => {
    const el = e.target;
    if (el.dataset.g !== undefined) return;
    if (!(el.type === 'radio' || el.tagName === 'SELECT' || el.type === 'checkbox')) return;
    aplicarCampo(el); sujar();
    const v = viga();
    if (el.dataset.p === 'valores.Protendida' && v.valores.Protendida === 'Sim' && !lerTab(v.valores.Cordoalhas).length) v.valores.Cordoalhas = '1|4|12.7|0|0|14';
    if (el.dataset.p === 'forma' && v.forma === 'P' && !(v.poligono || []).length) v.poligono = [[-20, 0], [20, 0], [20, 15], [8, 25], [8, 63], [25, 68], [25, 80], [-25, 80], [-25, 68], [-8, 63], [-8, 25], [-20, 15]];
    if (['forma', 'valores.Protendida'].includes(el.dataset.p)) montarForm(); else { visibilidade(); armAtualizar(); }
    listaVigas(); agendar();
  });
  $('form').addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b) return;
    const v = viga();
    if (b.dataset.add === 'pont') v.entrada.pontuais.push({ x: Math.round(num(v.valores.L) / 2) || 300, g: 0, q: 0 });
    else if (b.dataset.add === 'grupo') { const rows = lerTab(v.valores.Cordoalhas), last = rows[rows.length - 1]; rows.push([last ? String(num(last[0]) + 1) : '1', '2', last ? last[2] : '12.7', '0', '0', last ? last[5] : '14']); v.valores.Cordoalhas = gravarTab(rows); }
    else if (b.dataset.del === 'pont') v.entrada.pontuais.splice(+b.dataset.k, 1);
    else if (b.dataset.del === 'grupo') { const rows = lerTab(v.valores.Cordoalhas); rows.splice(+b.dataset.k, 1); v.valores.Cordoalhas = gravarTab(rows); }
    else if (b.dataset.add === 'vert') { const vt = v.poligono, a = vt[vt.length - 1] || [0, 0]; vt.push([a[0], a[1]]); }
    else if (b.dataset.del === 'vert') { if (v.poligono.length <= 3) { toast('O contorno precisa de pelo menos 3 vértices.', true); return; } v.poligono.splice(+b.dataset.k, 1); }
    else if (b.dataset.act === 'colar') {
      const vt = []; String($('polyTxt').value).split(/\r?\n/).map(l => l.trim()).filter(l => l && !l.startsWith('#')).forEach(l => { const p = l.includes(';') ? l.split(';') : l.split(/[\s\t]+/); const x = num(p[0]), y = num(p[1]); if (isFinite(x) && isFinite(y)) vt.push([x, y]); });
      if (vt.length < 3) { toast('Texto sem 3 vértices válidos. Use uma linha por vértice: x;y (cm).', true); return; }
      v.poligono = vt; toast(`${vt.length} vértices aplicados.`);
    } else if (b.dataset.act === 'armaba') { est.aba = ABA_ARM.id; if (!est.inf) { est.inf = true; layoutInf(); } abasInf(); gravarPref(); return; }
    else return;
    sujar(); montarForm(); agendar();
  });
  $('form').addEventListener('toggle', e => { const d = e.target; if (!d.dataset || !d.dataset.card) return; const f = new Set(est.fechados || []), antes = f.size; if (d.open) f.delete(d.dataset.card); else f.add(d.dataset.card); if (f.size === antes) return; est.fechados = [...f]; gravarPref(); }, true);

  // ================================================================== LISTA DE VIGAS
  // lista sempre em ordem de nome, com os números em ordem natural (V2 antes de V10; pedido do usuário, 30/11/2026); a viga
  // selecionada continua selecionada depois de ordenar
  const ordemNome = new Intl.Collator('pt-BR', { numeric: true, sensitivity: 'base' });
  function ordenar(sel) {
    const atual = sel !== undefined ? sel : item();
    const nome = v => String((v.viga && v.viga.valores && v.viga.valores.Nome) || v.nome || '');
    est.vigas.sort((a, b) => ordemNome.compare(nome(a), nome(b)));
    est.sel = atual ? est.vigas.indexOf(atual) : (est.vigas.length ? 0 : -1);
  }
  function listaVigas() {
    $('listaVigas').innerHTML = est.vigas.map((v, k) => `<li class="${k === est.sel ? 'sel' : ''}" data-k="${k}" title="${esc(v.nome)} — ${esc(v.origem || '')}"><b>${esc(v.nome)}</b><small>${esc(v.tipo)} · ${esc(v.secao)}</small><small>${esc(v.origem || '')}${v.sujo ? ' · editada' : ''}</small><i class="dot ${v.sit || ''}"></i></li>`).join('');
    const it = item();
    $('hdrViga').textContent = it ? (est.res[it.id] && !it.sujo ? est.res[it.id].resumo.titulo : `${it.nome} (${it.secao})`) : '';
    $('origem').textContent = it ? 'origem: ' + (it.origem || '') : '';
  }
  $('listaVigas').addEventListener('click', e => { const li = e.target.closest('li'); if (!li) return; est.sel = +li.dataset.k; trocouViga(); });
  $('btNova').onclick = async () => { try { const r = await pedir('padrao'); const v = r.viga; v.id = 'nova' + Date.now(); v.valores.Nome = 'V' + (est.vigas.length + 1); const it = itemDe(v); est.vigas.push(it); ordenar(it); trocouViga(); } catch (e) { toast(e.message, true); } };
  $('btDup').onclick = () => { const it = item(); if (!it) return; const v = JSON.parse(JSON.stringify(it.viga)); v.id = 'copia' + Date.now(); v.origem = 'janela'; v.valores.Nome = (v.valores.Nome || 'V') + ' (cópia)'; const nv = Object.assign(itemDe(v), { sujo: true }); est.vigas.push(nv); ordenar(nv); trocouViga(); };
  $('btDel').onclick = () => { if (!item()) return; est.vigas.splice(est.sel, 1); est.sel = Math.min(est.sel, est.vigas.length - 1); trocouViga(); };
  $('btRecarregar').onclick = () => recarregar();
  function itemDe(v) { return { id: v.id, nome: v.valores.Nome || v.nome || 'VIGA', origem: v.origem || 'janela', tipo: v.valores.Protendida === 'Sim' ? 'CP' : 'CA', secao: rotSecao(v), viga: v, sujo: false, sit: '' }; }
  async function recarregar() {
    try {
      const r = await pedir('listar');
      const novas = r.vigas.map(q => itemDe(q.viga));
      const locais = est.vigas.filter(v => v.origem === 'janela' || v.origem === 'projeto');
      est.vigas = novas.concat(locais); ordenar(null);
      if (r.avisosLista) r.avisosLista.forEach(t => toast(t, true));
      trocouViga();
    } catch (e) { toast(e.message, true); }
  }
  function trocouViga() { montarForm(); listaVigas(); vista = null; if (item()) calcularAgora(); else limparResultado(); }

  // ================================================================== CÁLCULO (no núcleo, com atraso)
  let calcT = null, calcN = 0;
  function agendar() { clearTimeout(calcT); status('calculando', 'calculando…'); calcT = setTimeout(calcularAgora, 450); }
  async function calcularAgora() {
    clearTimeout(calcT);
    const it = item(); if (!it) return;
    if (document.querySelector('#form input.ruim, #conteudoInf input.ruim')) { status('erro', 'número inválido'); return; }
    const n = ++calcN;
    status('calculando', 'calculando…');
    try {
      const r = await pedir('calcular', { viga: it.viga });
      if (n !== calcN || it !== item()) return;
      const res = r.resultado;
      est.res[it.id] = res;
      if (res.unidades) est.unidades = res.unidades;
      it.sit = res.resumo.situacao === 'OK' ? 'ok' : res.resumo.situacao === 'NÃO ATENDE' ? 'nao' : 'conf';
      // o núcleo devolve a viga normalizada (b e h da seção poligonal, aba pela forma): o formulário acompanha
      const vn = res.viga; ['B', 'H', 'Aba', 'AbaBase', 'AbaAlturaPonta'].forEach(k => { it.viga.valores[k] = vn.valores[k]; });
      ['valores.B', 'valores.H', 'valores.AbaBase', 'valores.AbaAlturaPonta'].forEach(p => { const el = document.querySelector(`#form [data-p="${p}"]`); if (el && document.activeElement !== el) el.value = valorTela(p); });
      $('erroFolha').hidden = true; $('folhaWrap').classList.remove('stale');
      mostrarResultado(res);
    } catch (e) {
      if (n !== calcN) return;
      status('erro', 'erro'); it.sit = 'erro'; $('tempo').textContent = '';
      $('erroFolha').hidden = false; $('erroFolha').innerHTML = `<b>Não foi possível calcular:</b> ${esc(e.message)}<br><small>A folha mostra o último cálculo válido desta viga.</small>`;
      $('folhaWrap').classList.add('stale'); listaVigas();
    }
  }
  function status(cls, txt) { const el = $('status'); el.className = 'pill ' + cls; el.textContent = txt; }
  function limparResultado() { $('folha').innerHTML = ''; $('secoes').innerHTML = ''; $('fretagem').innerHTML = ''; $('abas').innerHTML = ''; $('conteudoInf').innerHTML = ''; $('cabInf').innerHTML = ''; $('vazioFolha').hidden = false; status('calculando', '—'); }

  let avisoFechado = false;
  $('avisoFolha').addEventListener('click', e => { if (e.target.id === 'btFecharAviso') { avisoFechado = true; $('avisoFolha').hidden = true; } });
  function statusResumo(rs) {
    status(rs.situacao === 'OK' ? 'ok' : rs.situacao === 'NÃO ATENDE' ? 'nao' : 'conf', rs.situacao === 'OK' ? (rs.nConf ? `OK · ${rs.nConf} a conferir` : 'OK') : rs.situacao === 'NÃO ATENDE' ? `NÃO ATENDE (${rs.nNao})` : `CONFERIR (${rs.nConf})`);
  }
  function mostrarResultado(res) {
    const rs = res.resumo;
    statusResumo(rs);
    $('tempo').textContent = `${rs.ms} ms · ${rs.modelos}`;
    $('vazioFolha').hidden = true;
    const pol = viga().forma === 'P';
    $('avisoFolha').hidden = !pol || avisoFechado; if (pol) $('avisoFolha').innerHTML = '<button type="button" class="del" id="btFecharAviso" title="Fechar" style="float:right">×</button>Seção poligonal: a análise e a protensão usam o contorno digitado; o detalhamento da folha (template) e o 3D usam a alma b × h — o template não tem seção poligonal (D31). "Colocar no desenho" fica desabilitado.';
    desenharFolha(res);
    $('secoes').innerHTML = res.secoes.map(s => `<div class="sec"><div class="sect">${esc(s.titulo)} <small>x = ${fmt(s.x, 1)} cm</small></div>${s.svg}<div class="secleg">${s.legenda.map(esc).join('<br>')}</div></div>`).join('')
      + (res.protensao ? '<div class="leg"><span class="lg1"></span> cordoalha aderente <span class="lg2"></span> cordoalha isolada na seção · números = ordem das cordoalhas · à esquerda, a fiada (×5 cm)</div>' : '');
    $('fretagem').innerHTML = res.fretagem.svg + `<ul>${res.fretagem.textos.map(t => `<li>${esc(t)}</li>`).join('')}</ul>`;
    if (window.PCEB3D) PCEB3D.definir(res.modelo3d);
    abasInf();
    listaVigas(); saidasForm(); botoes();
  }

  // ================================================================== FOLHA 2D (SVG do núcleo) + gráficos da protensão
  let vista = null, bbFolha = null;
  function desenharFolha(res) {
    const box = $('folha');
    box.innerHTML = res.folha.svg;
    const svg = box.querySelector('svg');
    if (!svg) return;
    svg.removeAttribute('preserveAspectRatio'); svg.setAttribute('preserveAspectRatio', 'xMidYMin meet');
    const vb = svg.getAttribute('viewBox').split(/\s+/).map(Number);
    let yFim = res.folha.yFim;
    if (res.protensao) yFim = graficosProtensao(svg, res, yFim + 80);
    const h = Math.max(vb[3], yFim + 30 - vb[1]);
    svg.setAttribute('viewBox', `${vb[0]} ${vb[1]} ${vb[2]} ${h}`);
    bbFolha = { x: vb[0], y: vb[1], w: vb[2], h };
    if (!vista) enquadrarLargura(); else aplicarVista();
  }
  // tensões normais e força de protensão (séries do núcleo; x em cm alinhado com a viga da folha)
  function graficosProtensao(svg, res, y0) {
    const P = res.protensao, L = res.folha.L, T = clamp(L / 85, 8, 18), xs = P.x, out = [];
    const n = v => Math.round(v * 100) / 100;
    const tx = (x, y, s, h, o = {}) => out.push(`<text class="${o.c || ''}" x="${n(x)}" y="${n(y)}" font-size="${n(h * 1.3)}" text-anchor="${o.a || 'start'}">${esc(s)}</text>`);
    const ln = (x1, y1, x2, y2, c) => out.push(`<line class="${c}" x1="${n(x1)}" y1="${n(y1)}" x2="${n(x2)}" y2="${n(y2)}"/>`);
    const pl = (pts, c, fechado) => out.push(`<${fechado ? 'polygon' : 'polyline'} class="${c}" points="${pts.map(p => n(p[0]) + ',' + n(p[1])).join(' ')}"/>`);
    let y = y0;
    const diag = (tit, series, op) => {
      tx(L / 2, y, tit, T * 1.1, { a: 'middle' });
      const Hd = (op.alto || 1) * clamp(L * 0.09, 35, 130), yb = y + T * 1.2 + Hd * (op.cima ?? 0.5) + T * 0.5;
      let mx = 0; series.forEach(s => s.v.forEach(q => { if (isFinite(q)) mx = Math.max(mx, Math.abs(q)); })); (op.lins || []).forEach(l => { mx = Math.max(mx, Math.abs(l.v)); });
      const k = mx > 0 ? Hd * 0.5 / mx : 0, Y = v => yb - v * k;
      ln(0, yb, L, yb, 'eixoG');
      series.forEach(s => {
        const pts = []; for (let i = 0; i < xs.length; i++) if (s.v[i] !== null && isFinite(s.v[i])) pts.push([xs[i], Y(s.v[i])]);
        if (!pts.length) return;
        if (s.area) pl([[pts[0][0], yb], ...pts, [pts[pts.length - 1][0], yb]], s.area, true);
        pl(pts, s.c);
      });
      let yU = -Infinity; (op.lins || []).map(l => Object.assign({ yy: Y(l.v) }, l)).sort((a, b) => a.yy - b.yy).forEach(l => { ln(0, l.yy, L, l.yy, 'lim'); const yt = Math.max(l.yy + T * 0.3, yU + T * 0.85); tx(L + T * 0.5, yt, l.t, T * 0.65, { c: 'tx2' }); yU = yt; });
      (op.notas || []).forEach(q => tx(clamp(q.x, T * 2, L - T * 2), Y(q.v) + (q.v >= 0 ? -T * 0.45 : T * 1.15), q.t, T * 0.8, { a: 'middle' }));
      (op.leg || []).forEach((g, j) => { const yy = y + T * 0.2 + j * T; ln(L + T * 0.6, yy - T * 0.3, L + T * 2.4, yy - T * 0.3, g.c); tx(L + T * 2.8, yy, g.t, T * 0.6, { c: 'tx2' }); });
      y = yb + Hd * (1 - (op.cima ?? 0.5)) + T * 2.6;
    };
    const t = P.tensoes, ext = (a, mx) => a.reduce((b, v, i) => (v !== null && (b < 0 || (mx ? v > a[b] : v < a[b]))) ? i : b, -1);
    const series = [];
    if (t.ato) series.push({ v: t.ato.topo, c: 'st1' }, { v: t.ato.base, c: 'st2' });
    if (t.frequente) series.push({ v: t.frequente.topo, c: 'st3' }, { v: t.frequente.base, c: 'st4' });
    const notas = [];
    if (t.ato) { const i = ext(t.ato.topo, true), j = ext(t.ato.base, false); if (i >= 0) notas.push({ x: xs[i], v: t.ato.topo[i], t: fmt(t.ato.topo[i], 2) }); if (j >= 0) notas.push({ x: xs[j], v: t.ato.base[j], t: fmt(t.ato.base[j], 2) }); }
    diag(`TENSÕES NORMAIS (MPa, tração +) — ${P.modelo}`, series, {
      alto: 1.7, notas,
      lins: [{ v: P.limites.atoT, t: `1,2·fctm,j = ${fmt(P.limites.atoT, 2)}` }, { v: P.limites.fctf, t: `α·fctk,inf = ${fmt(P.limites.fctf, 2)}` }, { v: P.limites.atoC, t: `0,7·fckj = ${fmt(P.limites.atoC, 1)}` }],
      leg: [{ t: 'ato — topo', c: 'st1' }, { t: 'ato — base', c: 'st2' }, { t: 'serviço freq. — topo', c: 'st3' }, { t: 'serviço freq. — base', c: 'st4' }]
    });
    const f = U('forca'), P0 = P.p0.map(q => q * f.f), Pi = P.pinf.map(q => q * f.f), im = P.iMeio;
    diag(`FORÇA DE PROTENSÃO (${f.s})`, [{ v: P0, c: 'pp0', area: 'ap0' }, { v: Pi, c: 'ppi' }], {
      cima: 0.95, notas: [{ x: L / 2, v: P0[im], t: `P0 = ${fmt(P0[im], est.un === 'kN' ? 1 : 2)}` }, { x: L / 2 + T * 8, v: Pi[im] * 0.82, t: `P∞ = ${fmt(Pi[im], est.un === 'kN' ? 1 : 2)}` }],
      leg: [{ t: 'P0 (depois das perdas imediatas)', c: 'pp0' }, { t: 'P∞ (depois das perdas progressivas)', c: 'ppi' }]
    });
    const g = document.createElementNS('http://www.w3.org/2000/svg', 'g');
    g.setAttribute('data-parte', 'graficos'); g.innerHTML = out.join('');
    svg.appendChild(g);
    return y;
  }
  function svgF() { return $('folha').querySelector('svg'); }
  function aplicarVista() { const s = svgF(); if (vista && s) s.setAttribute('viewBox', `${vista.x} ${vista.y} ${vista.w} ${vista.h}`); }
  function razao() { const r = $('folha').getBoundingClientRect(); return r.width > 0 ? r.height / r.width : 1; }
  function enquadrar() { if (!bbFolha) return; const k = razao(), p = bbFolha.w * 0.03; let w = bbFolha.w + 2 * p, h = w * k; if (h < bbFolha.h + 2 * p) { h = bbFolha.h + 2 * p; w = h / k; } vista = { x: bbFolha.x + bbFolha.w / 2 - w / 2, y: bbFolha.y - p, w, h }; aplicarVista(); }
  function enquadrarLargura() { if (!bbFolha) return; const k = razao(), p = bbFolha.w * 0.02, w = bbFolha.w + 2 * p; vista = { x: bbFolha.x - p, y: bbFolha.y - p, w, h: w * k }; aplicarVista(); }
  function zoom(f, cx, cy) { if (!vista) return; const nx = cx ?? vista.x + vista.w / 2, ny = cy ?? vista.y + vista.h / 2; vista = { x: nx - (nx - vista.x) * f, y: ny - (ny - vista.y) * f, w: vista.w * f, h: vista.h * f }; aplicarVista(); }
  const ptMundo = e => { const r = $('folha').getBoundingClientRect(); return [vista.x + (e.clientX - r.left) / r.width * vista.w, vista.y + (e.clientY - r.top) / r.height * vista.h]; };
  const box = $('folha');
  box.addEventListener('wheel', e => { if (!vista) return; e.preventDefault(); const [x, y] = ptMundo(e); zoom(e.deltaY > 0 ? 1.15 : 1 / 1.15, x, y); }, { passive: false });
  let arr = null;
  box.addEventListener('pointerdown', e => { if (!vista) return; arr = { x: e.clientX, y: e.clientY, v: Object.assign({}, vista) }; box.setPointerCapture(e.pointerId); box.classList.add('arrastando'); });
  box.addEventListener('pointermove', e => {
    if (vista) { const [x] = ptMundo(e); $('coord').textContent = `x = ${fmt(x, 1)} cm`; }
    if (!arr) return; const r = box.getBoundingClientRect(); vista = Object.assign({}, arr.v, { x: arr.v.x - (e.clientX - arr.x) / r.width * arr.v.w, y: arr.v.y - (e.clientY - arr.y) / r.height * arr.v.h }); aplicarVista();
  });
  const solta = () => { arr = null; box.classList.remove('arrastando'); };
  box.addEventListener('pointerup', solta); box.addEventListener('pointercancel', solta);
  box.addEventListener('dblclick', enquadrarLargura);
  $('btFit').onclick = enquadrar; $('btLarg').onclick = enquadrarLargura; $('btZin').onclick = () => zoom(1 / 1.3); $('btZout').onclick = () => zoom(1.3);
  new ResizeObserver(() => { if (vista && bbFolha) { vista.h = vista.w * razao(); aplicarVista(); } }).observe(box);

  // ================================================================== ABAS DE BAIXO (HTML do núcleo)
  function abasInf() {
    const r = item() && est.res[item().id];
    if (!item()) { $('abas').innerHTML = ''; $('conteudoInf').innerHTML = '<p class="vazio">Sem cálculo válido.</p>'; $('cabInf').innerHTML = ''; return; }
    // as abas do núcleo (relatório, memorial, verificações…) e a ARMADURAS (da página; funciona também sem cálculo válido)
    const abas = (r ? r.relatorio.abas : []).slice(), iv = abas.findIndex(a => a.id === 'verif');
    abas.splice(iv >= 0 ? iv + 1 : abas.length, 0, ABA_ARM);   // logo depois de VERIFICAÇÕES
    if (r && (!est.aba || !abas.some(a => a.id === est.aba))) est.aba = abas[0].id;
    if (Q.has('aba') && !abasInf.feito) { const q = Q.get('aba'); const a = abas.find(x => x.id === q || x.titulo.toLowerCase().startsWith(q.toLowerCase())); if (a) est.aba = a.id; abasInf.feito = true; }
    const atual = abas.some(a => a.id === est.aba) ? est.aba : ABA_ARM.id;
    $('abas').innerHTML = abas.map(a => `<button type="button" class="${atual === a.id ? 'on' : ''}" data-aba="${a.id}">${esc(a.titulo)}${a.marca ? ` <span class="cnt ${a.marca.includes('✗') ? 'nao' : 'ok'}">${esc(a.marca)}</span>` : ''}</button>`).join('');
    const a = abas.find(x => x.id === atual);
    $('cabInf').innerHTML = r && r.protensao && atual !== ABA_ARM.id ? r.relatorio.cabecalho : '';
    if (atual === ABA_ARM.id) {
      // não remonta a cada cálculo: o campo que está sendo digitado continua com o foco
      const box = $('conteudoInf').querySelector('.armaba');
      if (!box || box.dataset.armviga !== String(item().id)) armMostrar();
    } else $('conteudoInf').innerHTML = a ? a.html : '';
  }
  $('abas').addEventListener('click', e => { const b = e.target.closest('button'); if (!b) return; est.aba = b.dataset.aba; if (!est.inf) { est.inf = true; layoutInf(); } abasInf(); gravarPref(); });
  $('conteudoInf').addEventListener('click', e => {
    const bc = e.target.closest('[data-corr]'); if (bc) { corrigir(bc); return; }
    const b = e.target.closest('[data-f]'); if (!b) return;
    const box_ = b.closest('.filtros'), tab = box_ && box_.nextElementSibling;
    box_.querySelectorAll('button').forEach(x => x.classList.toggle('on', x === b));
    if (tab) tab.querySelectorAll('tbody tr').forEach(tr => { tr.hidden = b.dataset.f !== 'todas' && tr.dataset.sit !== b.dataset.f; });
  });
  // mapa de cores da aba POR SEÇÃO (D71): a aba traz a variante padrão em SVG; outra (modelo, situação, grandeza) o núcleo desenha sob
  // pedido ("mapa", 04/12/2026) e aqui só troca o bloco; a seção x é escolhida entre as que vieram no bloco
  function mapaSecao(box) {
    const q = box.querySelector('select[data-mapa="x"]'), xi = q ? q.value : '';
    box.querySelectorAll('.mapavar').forEach(d => {
      d.querySelectorAll('.mapasec').forEach(s => { s.hidden = s.dataset.x !== xi; });
      d.querySelectorAll('[data-xm]').forEach(s => { if (s.getAttribute('data-xm') === xi) s.removeAttribute('hidden'); else s.setAttribute('hidden', ''); });
    });
  }
  $('conteudoInf').addEventListener('change', async e => {
    // campos de tensões (D74): todos os modelos vieram na aba; aqui só se mostra o escolhido
    const sc = e.target.closest('select[data-campos]');
    if (sc) { const bx = sc.closest('.campos'); if (bx) bx.querySelectorAll('.campovar').forEach(d => { d.hidden = d.dataset.k !== sc.value; }); return; }
    const s = e.target.closest('select[data-mapa]'); if (!s) return;
    const box = s.closest('.mapa'); if (!box) return;
    if (s.dataset.mapa === 'x') { mapaSecao(box); return; }
    const v = k => { const q = box.querySelector(`select[data-mapa="${k}"]`); return q ? q.value : ''; };
    const chave = `${v('m')}|${v('c')}|${v('g')}`, atual = box.querySelector('.mapavar');
    if (atual && atual.dataset.var === chave) { mapaSecao(box); return; }
    const it = item(); if (!it) return;
    box.classList.add('carregando');
    try {
      const r = await pedir('mapa', { viga: it.viga, modelo: +v('m'), situacao: +v('c'), grandeza: v('g') });
      if (it !== item()) return;
      const novo = box.querySelector('.mapavar');
      if (novo) novo.outerHTML = r.html; else box.insertAdjacentHTML('beforeend', r.html);
      mapaSecao(box);
    } catch (err) {
      const d = box.querySelector('.mapavar');
      if (d) { d.dataset.var = ''; d.innerHTML = `<p class="mapacap">${esc('Mapa de cores: ' + err.message)}</p><!--fimvar-->`; }
    } finally { box.classList.remove('carregando'); }
  });

  // ================================================================== BOTÃO CORRIGIR (D66)
  // O núcleo devolve as estratégias que resolvem a verificação, cada uma com a viga já alterada: uma só é aplicada direto; com
  // várias, o engenheiro escolhe.
  async function corrigir(bt) {
    const it = item(); if (!it || bt.disabled) return;
    const codigo = bt.dataset.corr, descricao = bt.dataset.desc || '';
    bt.disabled = true; status('calculando', 'procurando correção…');
    let aplicou = false;
    try {
      const r = await pedir('corrigir', { viga: it.viga, codigo, descricao });
      if (it !== item()) return;
      const ps = r.propostas || [];
      if (!ps.length) toast(r.mensagem || 'Nenhuma correção automática resolve esta verificação.', true);
      else if (ps.length === 1) { aplicou = true; aplicarCorrecao(it, ps[0]); }
      else escolherCorrecao(it, codigo + ' — ' + descricao, ps);
    } catch (e) { toast('Corrigir: ' + e.message, true); }
    finally { bt.disabled = false; const s = est.res[it.id]; if (!aplicou && s && it === item()) statusResumo(s.resumo); }
  }
  function aplicarCorrecao(it, p) {
    if (it !== item()) return;
    it.viga = p.viga; sujar(); montarForm(); calcularAgora();
    toast(p.titulo + ' — ' + p.mudanca);
  }
  function escolherCorrecao(it, oque, ps) {
    $('corrOq').textContent = oque;
    $('corrOps').innerHTML = ps.map((p, i) => `<button type="button" class="op" data-i="${i}"><b>${esc(p.titulo)}</b><span>${esc(p.mudanca)}</span><small>${esc(p.efeito)}</small></button>`).join('');
    $('corrOps').onclick = e => { const b = e.target.closest('.op'); if (!b) return; $('corr').hidden = true; aplicarCorrecao(it, ps[+b.dataset.i]); };
    $('corr').hidden = false;
  }
  $('corrFechar').addEventListener('click', () => { $('corr').hidden = true; });
  $('corr').addEventListener('click', e => { if (e.target === $('corr')) $('corr').hidden = true; });

  // ================================================================== DENTES GERBER E CONSOLOS (D63, item 3; D67)
  // Janela própria: o catálogo de dentes (forma e armadura de cada tipo, desenhado pelo núcleo na ponta desta viga), os dentes que a
  // análise calculou e a aba/consolo lateral. Dente com "armadura fixa" não é recalculado: a análise confere o que está aqui.
  const RETA = 'Reta';
  let dg = null, dgT = 0, dgN = 0;
  const dgTipo = () => dg && (dg.calc ? (dg.dados.calculados || [])[dg.sel] : dg.cat[dg.sel]);
  const dgLimpo = t => { const o = {}; ['Nome', 'Descricao', 'ArmaduraFixa'].concat(dg.dados.campos.map(c => c.nome)).forEach(k => { o[k] = t[k]; }); return o; };
  const dgNomeLivre = base => { let n = base, k = 2; while (dg.cat.some(t => String(t.Nome).toLowerCase() === n.toLowerCase())) n = `${base} ${k++}`; return n; };
  async function abrirDentes(aba, nomeSel) {
    const it = item(); if (!it) return;
    try {
      const r = await pedir('dentes', { viga: it.viga });
      dg = { it, dados: r, aba: aba === 'consolo' ? 'consolo' : 'dentes', cat: r.catalogo.map(t => Object.assign({}, t, { _orig: t.Nome })), sel: 0, calc: false, sujo: false };
      const acha = n => dg.cat.find(t => t.Nome === n) || null;
      dg.pontas = { e: acha(r.pontas.e), d: acha(r.pontas.d) };
      const i = dg.cat.indexOf(acha(nomeSel) || dg.pontas.e || dg.pontas.d); if (i >= 0) dg.sel = i;
      $('dgViga').textContent = '— ' + (it.viga.valores.Nome || 'viga');
      $('dg').hidden = false; dgMostrar();
    } catch (e) { toast('Dentes: ' + e.message, true); }
  }
  function dgFechar() { clearTimeout(dgT); dg = null; $('dg').hidden = true; $('dgCorpo').innerHTML = ''; }
  function dgRodape() {
    $('dgGravar').disabled = !dg.sujo; $('dgFechar').textContent = dg.sujo ? 'Descartar e fechar' : 'Fechar';
    $('dgNota').textContent = dg.dados.erroCalculo ? 'A viga não calcula: ' + dg.dados.erroCalculo
      : dg.aba === 'dentes' ? dg.dados.notaGravar || '' : 'Os campos da aba valem na hora, como na aba ARMADURAS; a seção e as verificações acompanham o recálculo.';
  }
  function dgMostrar() {
    if (!dgTipo()) { dg.calc = false; dg.sel = 0; }
    document.querySelectorAll('[data-dgaba]').forEach(b => b.classList.toggle('on', b.dataset.dgaba === dg.aba));
    const c = $('dgCorpo'); c.classList.toggle('cons', dg.aba === 'consolo');
    c.innerHTML = dg.aba === 'consolo' ? dgConsoloHTML() : `<div id="dgLista">${dgListaHTML()}</div><div>${dgCamposHTML()}</div><div>${dgDesenhoHTML()}</div>`;
    dgRodape();
  }
  const dgVerHTML = (l, vazio) => (l || []).length ? `<table class="dgver">${l.map(x => `<tr><td><b>${esc(x.codigo)}</b></td><td>${esc(x.descricao)}${x.dica && x.sit !== 'ok' ? `<small>${esc(x.dica)}</small>` : ''}</td><td>${esc(x.valor)}</td><td>${esc(x.limite)}</td><td><span class="pill ${x.sit}">${esc(x.situacao)}</span></td></tr>`).join('')}</table>` : `<p class="nota">${vazio}</p>`;
  function dgListaHTML() {
    const lado = p => p === 'e' ? 'ponta esq.' : 'ponta dir.';
    const li = (t, k, calc) => {
      const uso = calc ? (t.pontas || []).map(lado) : ['e', 'd'].filter(p => dg.pontas[p] === t).map(lado);
      return `<li class="${!!dg.calc === calc && dg.sel === k ? 'sel' : ''}" data-dgsel="${k}" data-dgcalc="${calc ? 1 : ''}"><b>${esc(t.Nome || '(sem nome)')}</b><small>${esc(vir(t.Altura))} × ${esc(vir(t.Comprimento))} cm</small>`
        + `${uso.map(u => `<span class="dgtag p">${u}</span>`).join('')}${t.ArmaduraFixa ? '<span class="dgtag">armadura fixa</span>' : ''}</li>`;
    };
    const ponta = (p, rot) => `<label class="f"><span>${rot}</span><div class="iu"><select data-dgponta="${p}"><option value="-1">${RETA}</option>${dg.cat.map((t, k) => `<option value="${k}"${dg.pontas[p] === t ? ' selected' : ''}>${esc(t.Nome)}</option>`).join('')}</select></div></label>`;
    const calc = dg.dados.calculados || [];
    return `<div class="tt">PONTAS DESTA VIGA</div>${ponta('e', 'Ponta esquerda')}${ponta('d', 'Ponta direita')}`
      + `<div class="tt">CATÁLOGO DE DENTES</div><ul class="dglista">${dg.cat.map((t, k) => li(t, k, false)).join('') || '<li class="vazio">sem tipos</li>'}</ul>`
      + '<div class="dgbts"><button type="button" class="mini" data-dgac="novo">+ novo</button><button type="button" class="mini" data-dgac="dup">duplicar</button><button type="button" class="mini" data-dgac="del">excluir</button></div>'
      + (calc.length ? `<div class="tt">CALCULADOS PARA ESTA VIGA</div><ul class="dglista">${calc.map((t, k) => li(t, k, true)).join('')}</ul><p class="nota">Armadura que a análise propõe para as pontas (tipo sem armadura fixa). Só leitura: para alterar à mão, guarde no catálogo.</p>` : '');
  }
  function dgCamposHTML() {
    const t = dgTipo(); if (!t) return '<p class="vazio">Nenhum tipo de dente: crie um com "+ novo".</p>';
    const ro = !!dg.calc, grupos = [];
    dg.dados.campos.forEach(c => { let g = grupos.find(x => x.n === c.grupo); if (!g) grupos.push(g = { n: c.grupo, l: [] }); g.l.push(c); });
    const campo = c => {
      const off = ro || (c.armadura && !t.ArmaduraFixa) ? ' disabled' : '', a = `data-dc="${c.nome}"${off}`;
      const ctl = c.tipo === 'bitola' ? `<select ${a}>${opcoesArm(c.opcoes, t[c.nome])}</select>` : `<input type="text" inputmode="decimal" ${a} value="${esc(vir(t[c.nome]))}">`;
      return `<label class="f" title="mín. ${esc(vir(c.min))} · máx. ${esc(vir(c.max))}"><span>${esc(c.rotulo)}</span><div class="iu">${ctl}<i>${esc(c.unidade)}</i></div></label>`;
    };
    const cab = `<div class="dggrid"><label class="f wide"><span>Nome do tipo</span><div class="iu"><input type="text" class="txt" data-dc="Nome"${ro ? ' disabled' : ''} value="${esc(t.Nome)}"></div></label>`
      + `<label class="f wide"><span>Descrição</span><div class="iu"><input type="text" class="txt" data-dc="Descricao"${ro ? ' disabled' : ''} value="${esc(t.Descricao)}"></div></label></div>`;
    const fixa = ro ? '<button type="button" class="mini" data-dgac="guardar" title="Copia este dente para o catálogo com a armadura fixa e aponta a ponta da viga para ele">Guardar no catálogo e fixar</button>'
      : `<label class="ck" title="Marcado: a análise não recalcula a armadura deste dente — confere a que está aqui. Desmarcado: o tipo dá a forma e a análise propõe a armadura de cada viga."><input type="checkbox" data-dc="ArmaduraFixa"${t.ArmaduraFixa ? ' checked' : ''}><span>Armadura fixa (não recalcular)</span></label>`
        + (t.ArmaduraFixa ? '' : '<p class="nota" style="margin:0 0 4px">A armadura abaixo é o ponto de partida: a análise calcula a de cada viga. Marque "armadura fixa" para editar.</p>');
    return cab + grupos.map((g, k) => `${k === 1 ? fixa : ''}<div class="tt">${esc(g.n.toUpperCase())}</div><div class="dggrid">${g.l.map(campo).join('')}</div>`).join('');
  }
  function dgSvgHTML(t, erro) {
    return `<div class="dgdes">${t.svg || ''}</div><ul class="dgleg">${(t.legenda || []).map(l => `<li><i class="${esc(l.cls)}"></i>${esc(l.texto)}</li>`).join('')}</ul>`
      + (t.avisos || []).concat(erro ? [erro] : []).map(a => `<p class="dgav">${esc(a)}</p>`).join('');
  }
  function dgDesenhoHTML() {
    const t = dgTipo(); if (!t) return '';
    return `<div id="dgSvg">${dgSvgHTML(t)}</div><div class="tt">VERIFICAÇÕES DOS DENTES DESTA VIGA${dg.sujo ? ' (do último cálculo)' : ''}</div>`
      + dgVerHTML(dg.dados.verificacoes, dg.dados.erroCalculo ? 'A viga não calcula.' : 'Pontas retas: sem verificação de dente.');
  }
  // o desenho é do núcleo: a cada mudança de medida o tipo em edição vai e volta desenhado
  function dgDesenhar() {
    clearTimeout(dgT);
    dgT = setTimeout(async () => {
      if (!dg) return;
      const t = dgTipo(), n = ++dgN; if (!t) return;
      let erro = '';
      try { const r = await pedir('desenharDente', { viga: dg.it.viga, tipo: dgLimpo(t) }); if (n !== dgN || !dg) return; t.svg = r.svg; t.legenda = r.legenda; t.avisos = r.avisos; }
      catch (e) { if (n !== dgN || !dg) return; erro = e.message; }
      const el = $('dgSvg'); if (el && dgTipo() === t) el.innerHTML = dgSvgHTML(t, erro);
    }, 250);
  }
  function dgMudou() { dg.sujo = true; dgRodape(); const l = $('dgLista'); if (l && !l.contains(document.activeElement)) l.innerHTML = dgListaHTML(); }
  function dgEditou(el) {
    const t = dgTipo(), k = el.dataset.dc; if (!t || dg.calc) return;
    if (k === 'ArmaduraFixa') { t.ArmaduraFixa = el.checked; dg.sujo = true; dgMostrar(); return; }
    if (k === 'Nome' || k === 'Descricao') t[k] = el.value;
    else { const x = num(el.value); el.classList.toggle('ruim', !isFinite(x)); if (!isFinite(x)) return; t[k] = x; dgDesenhar(); }
    dgMudou();
  }
  function dgAcao(ac) {
    const t = dgTipo(), copia = (o, nome) => Object.assign({}, o, { Nome: dgNomeLivre(nome), _orig: undefined, pontas: undefined });
    if (ac === 'novo') {
      const base = dg.cat[0] || Object.assign({ Descricao: '' }, ...dg.dados.campos.map(c => ({ [c.nome]: c.min })));
      dg.cat.push(Object.assign(copia(base, 'Dente novo'), { Descricao: '', ArmaduraFixa: false }));
    } else if (ac === 'dup') { if (!t) return; dg.cat.push(copia(t, (t.Nome || 'Dente') + ' (cópia)')); }
    else if (ac === 'guardar') {
      if (!t || !dg.calc) return;
      const n = Object.assign(copia(t, t.Nome), { ArmaduraFixa: true });
      dg.cat.push(n); (t.pontas || []).forEach(p => { dg.pontas[p] = n; });
    } else if (ac === 'del') {
      if (!t || dg.calc) return;
      const outras = est.vigas.filter(v => v !== dg.it && t._orig && (v.viga.valores.ExtE === t._orig || v.viga.valores.ExtD === t._orig)).map(v => v.nome);
      if (dg.pontas.e === t || dg.pontas.d === t) { toast('Este dente está numa ponta desta viga: troque a ponta antes de excluir.', true); return; }
      if (outras.length) { toast('Dente em uso: ' + outras.slice(0, 6).join(', ') + '.', true); return; }
      dg.cat.splice(dg.sel, 1); dg.sel = Math.max(0, dg.sel - 1); dg.sujo = true; dgMostrar(); return;
    } else return;
    dg.calc = false; dg.sel = dg.cat.length - 1; dg.sujo = true; dgMostrar();
  }
  async function dgGravar() {
    if (!dg || !dg.sujo) return;
    if (document.querySelector('#dgCorpo input.ruim')) { toast('Há número inválido no dente.', true); return; }
    const d = dg, it = d.it, bt = $('dgGravar'); bt.disabled = true;
    try {
      const r = await pedir('gravarDentes', { catalogo: d.cat.map(dgLimpo) });
      est.opcoes = r.opcoes;
      // tipo renomeado: as vigas da lista que o usavam acompanham
      const ren = new Map(d.cat.filter(t => t._orig && t._orig !== t.Nome).map(t => [t._orig, t.Nome]));
      est.vigas.forEach(v => ['ExtE', 'ExtD'].forEach(k => { const x = v.viga.valores[k]; if (ren.has(x)) v.viga.valores[k] = ren.get(x); }));
      it.viga.valores.ExtE = d.pontas.e ? d.pontas.e.Nome : RETA; it.viga.valores.ExtD = d.pontas.d ? d.pontas.d.Nome : RETA;
      est.res = { [it.id]: est.res[it.id] };   // o catálogo mudou: o que estava calculado das outras vigas não vale mais
      const sel = dgTipo();
      if (it === item()) { sujar(); montarForm(); listaVigas(); await calcularAgora(); armAtualizar(); await abrirDentes(d.aba, sel && sel.Nome); }
      toast(r.mensagem || 'Catálogo de dentes gravado.');
    } catch (e) { toast('Dentes: ' + e.message, true); bt.disabled = false; }
  }
  // consolo / aba: os parâmetros do grupo 10 da viga, editados como na aba ARMADURAS; a seção e as verificações voltam do núcleo
  function dgConsResHTML() {
    const c = dg.dados.consolo;
    return (c.svg ? `<div class="dgdes">${c.svg}</div><div class="secleg">${(c.legenda || []).map(esc).join('<br>')}</div>` : '')
      + '<div class="tt">VERIFICAÇÕES DA ABA / CONSOLO</div>' + dgVerHTML(c.verificacoes, c.existe ? 'Sem verificações (a viga não calcula ou a aba não tem carga).' : 'Sem aba nem consolo.');
  }
  function dgConsoloHTML() {
    const c = dg.dados.consolo;
    return `<div><p class="nota" id="dgConsRes" style="margin:0 0 8px">${esc(c.resumo)}</p><div class="armgrid">${c.parametros.filter(p => p.tipo !== 'tabela').map(campoArm).join('')}</div></div><div id="dgCons">${dgConsResHTML()}</div>`;
  }
  function dgConsMudou(el) {
    sujar(); sincronizar('#form', el.dataset.p); sincronizar('#conteudoInf', el.dataset.p); listaVigas(); status('calculando', 'calculando…');
    clearTimeout(dgT);
    dgT = setTimeout(async () => {
      await calcularAgora(); if (!dg) return;
      try {
        const r = await pedir('dentes', { viga: dg.it.viga }); if (!dg) return;
        ['consolo', 'verificacoes', 'calculados', 'erroCalculo'].forEach(k => { dg.dados[k] = r[k]; });
        if (dg.aba === 'consolo') { $('dgCons').innerHTML = dgConsResHTML(); $('dgConsRes').textContent = r.consolo.resumo; dgRodape(); }
      } catch (e) { toast('Consolo: ' + e.message, true); }
    }, 500);
  }
  const dgC = $('dgCorpo');
  dgC.addEventListener('input', e => {
    const el = e.target; if (el.type === 'checkbox' || el.tagName === 'SELECT') return;
    if (el.dataset.dc) dgEditou(el);
    else if (el.dataset.p && aplicarArm(el)) dgConsMudou(el);
  });
  dgC.addEventListener('change', e => {
    const el = e.target, lista = el.type === 'checkbox' || el.tagName === 'SELECT';
    if (el.dataset.dgponta) { dg.pontas[el.dataset.dgponta] = dg.cat[+el.value] || null; dg.sujo = true; dgMostrar(); }
    else if (el.dataset.dc) { if (lista) dgEditou(el); else if (el.dataset.dc === 'Nome') $('dgLista').innerHTML = dgListaHTML(); }
    else if (el.dataset.p && lista) { aplicarCampo(el); dgConsMudou(el); }
  });
  dgC.addEventListener('click', e => {
    const li = e.target.closest('li[data-dgsel]'), b = e.target.closest('button[data-dgac]');
    if (li) { dg.sel = +li.dataset.dgsel; dg.calc = !!li.dataset.dgcalc; dgMostrar(); }
    else if (b) dgAcao(b.dataset.dgac);
  });
  document.querySelectorAll('[data-dgaba]').forEach(b => b.addEventListener('click', () => { if (dg) { dg.aba = b.dataset.dgaba; dgMostrar(); } }));
  $('dgGravar').addEventListener('click', dgGravar);
  $('dgFechar').addEventListener('click', dgFechar);
  document.addEventListener('keydown', e => { if (e.key === 'Escape' && dg && !dg.sujo) dgFechar(); });
  document.addEventListener('click', e => { const b = e.target.closest('button[data-dlg]'); if (b) abrirDentes(b.dataset.dlg); });

  // ================================================================== ABA ARMADURAS (D63, item 2)
  // Todos os parâmetros de armadura do template, em seções recolhíveis. Os campos saem das definições que o núcleo manda
  // (est.opcoes.armaduras: grupo, tipo, opções, unidade, mín./máx., descrição) — parâmetro novo aparece sozinho. Edita os mesmos
  // viga.valores dos cartões do formulário (o campo repetido nos dois lugares acompanha o outro) e recalcula pelo mesmo caminho
  // (sujar + agendar → pedido "calcular").
  const ABA_ARM = { id: 'arm', titulo: 'ARMADURAS' };
  const defsArm = () => (est.opcoes && est.opcoes.armaduras) || { secoes: [], dentes: [] };
  const defArm = nome => { for (const s of defsArm().secoes) for (const p of s.parametros) if (p.nome === nome) return p; return null; };
  // condição da seção ("valores.Aba!=Sem aba"): fora dela a seção fica recolhida e marcada "não se aplica", mas editável
  function condArm(se) {
    const m = /^(.+?)(==|!=)(.*)$/.exec(se || ''); if (!m) return true;
    const x = String(get(viga(), m[1]) ?? '');
    return m[2] === '==' ? x === m[3] : x !== m[3];
  }
  const mesmaOpcao = (a, b) => String(a) === String(b) || (String(a).trim() !== '' && String(b).trim() !== '' && isFinite(num(a)) && /^[\d.,\s]+$/.test(String(a)) && num(a) === num(b));
  const rotOpcao = o => /^\d+(\.\d+)?$/.test(String(o)) ? vir(o) : String(o);
  function opcoesArm(lista, cur) {
    const l = (lista || []).map(String);
    if (cur !== '' && cur != null && !l.some(o => mesmaOpcao(o, cur))) l.push(String(cur));
    return l.map(o => `<option value="${esc(o)}"${mesmaOpcao(o, cur) ? ' selected' : ''}>${esc(rotOpcao(o))}</option>`).join('');
  }
  const limArm = p => [p.min !== undefined ? 'mín. ' + vir(p.min) : '', p.max !== undefined ? 'máx. ' + vir(p.max) : ''].filter(Boolean).join(' · ');
  const tipArm = p => [p.descricao, limArm(p)].filter(Boolean).join('\n');
  function campoArm(p) {
    const path = 'valores.' + p.nome, cur = get(viga(), path) ?? '', tip = esc(tipArm(p)), un = `<i>${esc(p.unidade || '')}</i>`;
    if (p.tipo === 'simnao') return `<label class="ck" title="${tip}"><input type="checkbox" data-p="${path}" data-t="sn"${cur === 'Sim' ? ' checked' : ''}><span>${esc(p.rotulo)}</span></label>`;
    const cab = `<span title="${tip}">${esc(p.rotulo)}</span>`;
    // padrão vazio (D70: estribo da nervura): a opção vazia tem significado próprio ("= a do estribo da peça")
    const optVazio = p.vazio !== undefined ? `<option value=""${String(cur) === '' ? ' selected' : ''}>${esc(p.vazio)}</option>` : '';
    if (p.tipo === 'opcao' || p.tipo === 'bitola') return `<label class="f" title="${tip}">${cab}<div class="iu"><select data-p="${path}" data-t="s">${optVazio}${opcoesArm(p.opcoes, cur)}</select>${un}</div></label>`;
    if (p.tipo === 'texto') return `<label class="f" title="${tip}">${cab}<div class="iu"><input type="text" class="txt" data-p="${path}" data-t="s" value="${esc(cur)}">${un}</div></label>`;
    const ph = p.vazio !== undefined ? ` placeholder="${esc(p.vazio)}"` : p.min !== undefined || p.max !== undefined ? ` placeholder="${esc(limArm(p))}"` : '';
    return `<label class="f" title="${tip}">${cab}<div class="iu"><input type="text" inputmode="decimal" data-p="${path}" data-arm="${esc(p.nome)}"${ph} value="${esc(vir(cur))}">${un}</div></label>`;
  }
  // parâmetro tabela (longitudinais, aberturas, cordoalhas): linhas por ";", células por "|", colunas pela definição
  function tabelaArm(p) {
    const val = String(viga().valores[p.nome] ?? ''), rows = lerTab(val), cols = p.colunas || [];
    const cel = (r, i, c, k) => {
      const x = r[k] ?? '', a = `data-tp="${esc(p.nome)}" data-r="${i}" data-c="${k}"`;
      if (c.tipo === 'opcao') return `<td><select ${a}>${opcoesArm(c.opcoes, x)}</select></td>`;
      return `<td><input type="text"${c.tipo === 'numero' ? ' inputmode="decimal"' : ' class="txt"'} ${a} value="${esc(c.tipo === 'numero' ? vir(x) : x)}"></td>`;
    };
    const corpo = rows.map((r, i) => `<tr><td class="idx">${i + 1}</td>${cols.map((c, k) => cel(r, i, c, k)).join('')}<td><button type="button" class="del" data-tdel="${esc(p.nome)}" data-r="${i}" title="Remover ${esc(p.nomeItem || 'linha')}">×</button></td></tr>`).join('');
    const larg = cols.map(c => Math.max(46, Math.round((c.largura || 80) * 0.85)));
    return `<div class="armtab" data-tabp="${esc(p.nome)}"><div class="tt" title="${esc(p.descricao || '')}">${esc(p.rotulo.toUpperCase())}</div>`
      + `<div class="tbw"><table class="tb armt" style="width:${larg.reduce((s, w) => s + w, 0) + 40}px"><colgroup><col style="width:20px">${larg.map(w => `<col style="width:${w}px">`).join('')}<col style="width:20px"></colgroup>`
      + `<thead><tr><th>#</th>${cols.map(c => `<th title="${esc(c.rotulo)}">${esc(c.rotulo)}</th>`).join('')}<th></th></tr></thead>`
      + `<tbody>${corpo || `<tr><td colspan="${cols.length + 2}" class="vazio">sem ${esc(p.nomeItem || 'linha')}s</td></tr>`}</tbody></table></div>`
      + `<button type="button" class="mini" data-tadd="${esc(p.nome)}">+ ${esc(p.nomeItem || 'linha')}</button>${p.descricao ? `<p class="nota">${esc(p.descricao.replace(/^Clique em … para [^:]*:\s*/, ''))}</p>` : ''}</div>`;
  }
  // dentes Gerber: a armadura (tirante, suspensão, costura, grampo, estribos do dente) é do catálogo, só leitura aqui (item 3)
  function dentesArm(v, dentes) {
    const e = v.valores.ExtE, d = v.valores.ExtD, l = (dentes || []).filter(q => q.nome === e || q.nome === d);
    return `<div class="tt">ARMADURA DOS DENTES DESTA VIGA (catálogo de dentes)</div>`
      + (l.length ? `<ul class="armdentes">${l.map(q => `<li><b>${esc(q.nome)}</b> <small>(${[q.nome === e ? 'ponta esq.' : '', q.nome === d ? 'ponta dir.' : ''].filter(Boolean).join(' e ')})</small>: ${esc(q.armadura)}</li>`).join('')}</ul>` : '<p class="nota">Pontas retas: sem dente Gerber.</p>')
      + '<p class="nota">Tirante, suspensão, costura, grampo e estribos do dente são do tipo de dente do catálogo.</p><button type="button" class="mini" data-dlg="dentes">Dentes e consolos…</button>';
  }
  function armHTML() {
    const v = viga(); if (!v) return '<p class="vazio">Nenhuma viga.</p>';
    const D = defsArm();
    if (!D.secoes.length) return '<p class="vazio">Sem as definições das armaduras (o hospedeiro é de uma versão anterior).</p>';
    const fech = new Set(est.fechados || []);
    const secs = D.secoes.map(s => {
      const ok = condArm(s.se), id = 'arm-' + s.id, tabs = s.parametros.filter(p => p.tipo === 'tabela'), simples = s.parametros.filter(p => p.tipo !== 'tabela');
      return `<details class="card armsec${tabs.length ? ' comtab' : ''}${ok ? '' : ' inativa'}" data-card="${id}"${ok && !fech.has(id) ? ' open' : ''}>`
        + `<summary>${esc(s.titulo.toUpperCase())} <small>${s.parametros.length} ${s.parametros.length === 1 ? 'campo' : 'campos'}${ok ? '' : ' · não se aplica a esta viga'}</small></summary>`
        + `<div class="cbody">${tabs.map(tabelaArm).join('')}<div class="armgrid">${simples.map(campoArm).join('')}</div>${s.id === 'dentes' ? dentesArm(v, D.dentes) : ''}</div></details>`;
    }).join('');
    return `<div class="armaba" data-armviga="${esc(item().id)}"><p class="nota">Todas as armaduras da viga, pelos parâmetros do template (os mesmos da paleta do CAD). Mudou aqui, muda nos cartões da esquerda e recalcula; passe o mouse no rótulo para a descrição e os limites.</p><div class="armcols">${secs}</div></div>`;
  }
  function armMostrar() { const c = $('conteudoInf'), st = c.scrollTop; c.innerHTML = armHTML(); c.scrollTop = st; }
  // a aba está aberta e ninguém digita nela: remonta (mudou uma opção que muda seções, tabela ou dente)
  function armAtualizar() { if (est.aba === ABA_ARM.id && item() && !$('conteudoInf').contains(document.activeElement)) armMostrar(); }
  // o mesmo parâmetro em outro lugar da janela (cartão Detalhamento ↔ aba ARMADURAS) recebe o valor novo
  function sincronizar(raiz, path) {
    const v = viga(); if (!v || !path) return;
    document.querySelectorAll(`${raiz} [data-p="${path}"]`).forEach(el => {
      if (el === document.activeElement) return;
      const x = get(v, path);
      if (el.type === 'checkbox') el.checked = el.dataset.t === 'sn' ? x === 'Sim' : !!x;
      else if (el.tagName === 'SELECT') { let o = [...el.options].find(q => mesmaOpcao(q.value, x)); if (!o) { o = new Option(rotOpcao(x), String(x ?? '')); el.add(o); } el.value = o.value; }
      else el.value = el.dataset.t === 's' ? String(x ?? '') : valorTela(path, el.dataset.u);
      el.classList.remove('ruim'); if (el.dataset.arm) el.title = '';
    });
  }
  function erroArm(el, msg) { el.classList.toggle('ruim', !!msg); el.title = msg || ''; if (msg) status('erro', msg); }
  // número da aba: confere mínimo, máximo e inteiro (a mesma regra de ArmadurasJanelaViga.Aplicar no núcleo) antes de gravar
  function aplicarArm(el) {
    const p = el.dataset.arm && defArm(el.dataset.arm);
    if (!p || (p.tipo !== 'numero' && p.tipo !== 'inteiro')) return aplicarCampo(el);
    const txt = el.value.trim(), x = num(txt);
    // padrão vazio (D70): o vazio vale (= o estribo da peça), a mesma regra de ArmadurasJanelaViga.Aplicar
    if (txt === '' && p.vazio !== undefined) { erroArm(el, ''); viga().valores[p.nome] = ''; return true; }
    const msg = txt === '' || !isFinite(x) ? `${p.rotulo}: informe um número.`
      : p.tipo === 'inteiro' && Math.abs(x - Math.round(x)) > 1e-9 ? `${p.rotulo}: informe um número inteiro.`
      : p.min !== undefined && x < p.min - 1e-9 ? `${p.rotulo}: o mínimo é ${vir(p.min)}.`
      : p.max !== undefined && x > p.max + 1e-9 ? `${p.rotulo}: o máximo é ${vir(p.max)}.` : '';
    erroArm(el, msg); if (msg) return false;
    viga().valores[p.nome] = String(x); return true;
  }
  function celulaArm(el) {
    const nome = el.dataset.tp, p = defArm(nome); if (!p) return;
    const r = +el.dataset.r, k = +el.dataset.c, c = (p.colunas || [])[k] || {}, rows = lerTab(viga().valores[nome]);
    if (!rows[r]) return;
    let x = el.value;
    if (c.tipo === 'numero') { const t = x.trim(), n = num(t), ruim = t !== '' && !isFinite(n); erroArm(el, ruim ? `${c.rotulo}: informe um número.` : ''); if (ruim) return; x = t === '' ? '' : String(n); }
    while (rows[r].length <= k) rows[r].push('');
    rows[r][k] = x;
    viga().valores[nome] = gravarTab(rows);
    tabelaMudou(nome);
  }
  function tabelaMudou(nome) { sujar(); if (nome === 'Cordoalhas') montarForm(); listaVigas(); agendar(); }
  const cInf = $('conteudoInf');
  cInf.addEventListener('input', e => {
    const el = e.target;
    if (el.dataset.tp !== undefined) { if (el.tagName !== 'SELECT') celulaArm(el); return; }
    if (!el.dataset.p || el.type === 'checkbox' || el.tagName === 'SELECT') return;
    if (!aplicarArm(el)) return;
    sujar(); sincronizar('#form', el.dataset.p); agendar();
  });
  cInf.addEventListener('change', e => {
    const el = e.target;
    if (el.dataset.tp !== undefined) { if (el.tagName === 'SELECT') celulaArm(el); return; }
    if (!el.dataset.p || !(el.type === 'checkbox' || el.tagName === 'SELECT')) return;
    aplicarCampo(el); sujar(); sincronizar('#form', el.dataset.p); visibilidade(); armMostrar(); listaVigas(); agendar();
  });
  cInf.addEventListener('click', e => {
    const b = e.target.closest('button[data-tadd],button[data-tdel]'); if (!b) return;
    const nome = b.dataset.tadd || b.dataset.tdel, p = defArm(nome); if (!p) return;
    const rows = lerTab(viga().valores[nome]);
    if (b.dataset.tadd) rows.push((p.colunas || []).map(c => c.padrao ?? ''));
    else rows.splice(+b.dataset.r, 1);
    viga().valores[nome] = gravarTab(rows);
    armMostrar(); tabelaMudou(nome);
  });
  cInf.addEventListener('toggle', e => { const d = e.target; if (!d.dataset || !d.dataset.card) return; const f = new Set(est.fechados || []), antes = f.size; if (d.open) f.delete(d.dataset.card); else f.add(d.dataset.card); if (f.size === antes) return; est.fechados = [...f]; gravarPref(); }, true);

  // ================================================================== BOTÕES: exportar, aplicar, projeto
  const nomeArq = () => String((viga() && viga().valores.Nome) || 'viga').replace(/[^\w\-]+/g, '_');
  function baixar(nome, conteudo, tipo) {
    const blob = new Blob([conteudo], { type: tipo }), a = document.createElement('a');
    a.href = URL.createObjectURL(blob); a.download = nome; document.body.appendChild(a); a.click();
    setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 1500);
  }
  // demonstração (sem o núcleo): o relatório é montado com as partes que o núcleo já devolveu no cálculo
  function corpoDemo() {
    const r = est.res[item().id]; if (!r) return '<p>Sem cálculo.</p>';
    return `<header class="rh"><h1>${esc(r.resumo.titulo)}</h1><p>${esc(r.resumo.subtitulo)}</p><p>PCEB · janela de análise de viga (demonstração)</p></header>`
      + `<section class="pg folha-p fx">${r.folha.svg.replace('class="fx folha"', 'class="fx folha svgfolha"')}</section>`
      + `<section class="pg fx"><h2>Seções com as armaduras e protensão</h2><div class="secs-p">${r.secoes.map(s => `<figure><figcaption>${esc(s.titulo)}</figcaption>${s.svg}<div class="sub">${s.legenda.map(esc).join('<br>')}</div></figure>`).join('')}</div><h2>Tipo de fretagem adicionada</h2><div class="fret-p">${r.fretagem.svg}</div><ul>${r.fretagem.textos.map(t => `<li>${esc(t)}</li>`).join('')}</ul></section>`
      + `<section class="pg">${r.relatorio.cabecalho}</section>` + r.relatorio.abas.map(a => `<section class="pg"><h2>${esc(a.titulo)}</h2>${a.html}</section>`).join('');
  }
  function documentoDemo() { return `<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><title>${esc(nomeArq())} — relatório PCEB</title><style>${$('cssRel').textContent}</style></head><body class="rel">${corpoDemo()}</body></html>`; }
  $('btHtml').onclick = async () => {
    if (!item() || !est.res[item().id]) { toast('Calcule a viga antes de exportar.', true); return; }
    try {
      const r = await pedir('exportar', { viga: viga(), formato: 'html' });
      if (r.html) { baixar(r.nome, r.html, 'text/html;charset=utf-8'); toast('Relatório HTML gerado.'); }
      else toast(r.cancelado ? 'Exportação cancelada.' : 'Relatório gravado em ' + r.caminho);
    } catch (e) { toast(e.message, true); }
  };
  $('btPdf').onclick = async () => {
    if (!item() || !est.res[item().id]) { toast('Calcule a viga antes de exportar.', true); return; }
    try {
      const r = await pedir('exportar', { viga: viga(), formato: 'pdf' });
      $('impressao').innerHTML = `<div class="rel">${r.corpo}</div>`;
      setTimeout(() => window.print(), 60);
    } catch (e) { toast(e.message, true); }
  };
  window.addEventListener('afterprint', () => { $('impressao').innerHTML = ''; });
  $('btAplicar').onclick = async () => {
    if (!item()) return;
    try { const r = await pedir('aplicar', { viga: viga() }); toast(r.mensagem || 'Aplicado.'); } catch (e) { toast(e.message, true); }
  };
  $('btSalvar').onclick = async () => {
    const lista = est.vigas.map(v => v.viga);
    if (!host) { baixar('projeto_vigas_pceb.json', JSON.stringify({ app: 'PCEB', tipo: 'projeto-vigas-janela', versao: 1, vigas: lista }, null, 2), 'application/json'); toast('Projeto salvo (todas as vigas da lista).'); return; }
    try { const r = await pedir('salvarProjeto', { vigas: lista }); toast(r.cancelado ? 'Cancelado.' : 'Projeto salvo em ' + r.caminho); } catch (e) { toast(e.message, true); }
  };
  $('btAbrir').onclick = async () => {
    if (!host) { $('arq').click(); return; }
    try { const r = await pedir('abrirProjeto'); if (!r.cancelado) acrescentar(r.vigas); } catch (e) { toast(e.message, true); }
  };
  $('arq').onchange = e => {
    const f = e.target.files[0]; e.target.value = ''; if (!f) return;
    const rd = new FileReader();
    rd.onload = () => { try { const o = JSON.parse(rd.result), l = Array.isArray(o) ? o : o.vigas; if (!Array.isArray(l)) throw new Error('o arquivo não tem a lista "vigas"'); acrescentar(l.map((v, i) => ({ viga: Object.assign(v, { id: v.id || 'p' + i, origem: 'projeto' }) }))); } catch (err) { toast('Não foi possível abrir: ' + err.message, true); } };
    rd.readAsText(f);
  };
  function acrescentar(lista) { const n0 = est.vigas.length; const add = lista.map(q => Object.assign(itemDe(q.viga), { sujo: !host })); est.vigas.push(...add); if (est.vigas.length > n0) { ordenar(add[0]); trocouViga(); toast(`${est.vigas.length - n0} viga(s) do projeto acrescentada(s) à lista.`); } }
  function botoes() {
    const h = est.hospedeiro || {}, b = $('btAplicar'), pol = viga() && viga().forma === 'P';
    b.textContent = h.rotuloAplicar || 'COLOCAR NO DESENHO';
    b.disabled = !h.podeAplicar || pol || !item();
    const motivo = !h.podeAplicar ? (h.motivoSemAplicar || '') : pol ? 'Seção poligonal: o template não tem seção poligonal (D31).' : '';
    b.title = motivo; $('notaAplicar').hidden = !motivo; $('notaAplicar').textContent = motivo;
    $('notaHost').textContent = host ? `Hospedeiro: ${h.nome || ''}. Salvar/abrir projeto = todas as vigas da lista (.json).` : 'Demonstração sem hospedeiro: respostas do núcleo gravadas no arquivo; as vigas editadas não recalculam.';
  }
  let toastT = null;
  function toast(msg, ruim) { const el = $('toast'); el.textContent = msg; el.className = 'toast on' + (ruim ? ' ruim' : ''); clearTimeout(toastT); toastT = setTimeout(() => { el.className = 'toast'; }, 6000); }

  // ================================================================== LAYOUT, TEMA E UNIDADES
  function aplicarTema() {
    // o fundo do desenho (folha 2D e 3D) acompanha o tema (D63, item 13)
    document.documentElement.dataset.tema = est.tema; document.documentElement.dataset.fundo = est.tema;
    $('btTema').textContent = est.tema === 'claro' ? '◐ Escuro' : '◐ Claro';
    if (window.PCEB3D) PCEB3D.fundo(est.tema === 'claro');
  }
  $('btTema').onclick = () => { est.tema = est.tema === 'claro' ? 'escuro' : 'claro'; aplicarTema(); gravarPref(); };
  $('selUn').value = est.un;
  $('selUn').onchange = async e => { est.un = e.target.value; gravarPref(); try { const r = await pedir('unidades'); est.unidades = r.unidades; } catch (x) { } montarForm(); calcularAgora(); };
  const PADRAO = () => { const W = window.innerWidth; return W >= 1600 ? { vigas: 96, dados: 330, secoes: 290, botoes: 118 } : W >= 1400 ? { vigas: 84, dados: 300, secoes: 250, botoes: 104 } : { vigas: 80, dados: 286, secoes: 228, botoes: 100 }; };
  const MINIMO = { vigas: 60, dados: 220, secoes: 160, botoes: 84 }, MAXIMO = { vigas: 220, dados: 620, secoes: 620, botoes: 200 };
  const VAR = { vigas: '--wV', dados: '--wD', secoes: '--wS', botoes: '--wB' };
  function larguras() { const d = PADRAO(), o = {}; Object.keys(d).forEach(k => { o[k] = est.larg[k] > 0 ? est.larg[k] : d[k]; }); return o; }
  function aplicarLarguras() { const w = larguras(); Object.keys(VAR).forEach(k => document.documentElement.style.setProperty(VAR[k], w[k] + 'px')); }
  function layoutCols() {
    const c = est.cols;
    document.body.classList.toggle('semVigas', !c.vigas); document.body.classList.toggle('semDados', !c.dados); document.body.classList.toggle('semSecoes', !c.secoes);
    ['vigas', 'dados', 'secoes'].forEach(k => $('tg-' + k).classList.toggle('on', !!c[k]));
    aplicarLarguras();
  }
  function reenquadrar() { requestAnimationFrame(() => { if (est.modo === '3d') { if (window.PCEB3D) PCEB3D.redimensionar(); } else if (bbFolha) enquadrarLargura(); }); }
  ['vigas', 'dados', 'secoes'].forEach(k => { $('tg-' + k).onclick = () => { est.cols[k] = !est.cols[k]; layoutCols(); gravarPref(); reenquadrar(); }; });
  document.querySelectorAll('.gut').forEach(g => {
    const col = g.dataset.col, sinal = (col === 'vigas' || col === 'dados') ? 1 : -1;
    let ini = null;
    g.addEventListener('pointerdown', e => { ini = { x: e.clientX, w: larguras()[col] }; g.setPointerCapture(e.pointerId); g.classList.add('on'); e.preventDefault(); });
    g.addEventListener('pointermove', e => {
      if (!ini) return;
      const w = larguras(), outros = Object.keys(w).filter(k => k !== col && (k === 'botoes' || est.cols[k])).reduce((a, k) => a + w[k], 0);
      const maxW = Math.min(MAXIMO[col], window.innerWidth - outros - 20 - 300);
      est.larg[col] = clamp(ini.w + sinal * (e.clientX - ini.x), MINIMO[col], Math.max(MINIMO[col], maxW));
      aplicarLarguras();
    });
    const fim = () => { if (!ini) return; ini = null; g.classList.remove('on'); gravarPref(); reenquadrar(); };
    g.addEventListener('pointerup', fim); g.addEventListener('pointercancel', fim);
    g.addEventListener('dblclick', () => { delete est.larg[col]; aplicarLarguras(); gravarPref(); reenquadrar(); });
  });
  function layoutInf() { document.documentElement.style.setProperty('--hInf', (est.inf ? clamp(est.hInf, 120, Math.max(140, window.innerHeight - 220)) : 34) + 'px'); $('btInf').textContent = est.inf ? '▾' : '▴'; }
  $('btInf').onclick = () => { est.inf = !est.inf; layoutInf(); gravarPref(); reenquadrar(); };
  let rz = null;
  $('resizer').addEventListener('pointerdown', e => { rz = { y: e.clientY, h: est.hInf }; $('resizer').setPointerCapture(e.pointerId); $('resizer').classList.add('on'); e.preventDefault(); });
  $('resizer').addEventListener('pointermove', e => { if (!rz) return; est.inf = true; est.hInf = clamp(rz.h + (rz.y - e.clientY), 120, Math.max(140, window.innerHeight - 220)); layoutInf(); });
  const fimRz = () => { if (!rz) return; rz = null; $('resizer').classList.remove('on'); gravarPref(); reenquadrar(); };
  $('resizer').addEventListener('pointerup', fimRz); $('resizer').addEventListener('pointercancel', fimRz);
  $('resizer').addEventListener('dblclick', () => { est.hInf = 270; est.inf = true; layoutInf(); gravarPref(); reenquadrar(); });
  // janela redimensionada: a folha mantém o zoom e a posição (o ResizeObserver ajusta a proporção); o 3D reenquadra
  window.addEventListener('resize', () => { aplicarLarguras(); layoutInf(); if (est.modo === '3d' && window.PCEB3D) PCEB3D.redimensionar(); });
  function setModo(m) {
    est.modo = m === '3d' ? '3d' : '2d';
    $('folhaWrap').classList.toggle('modo3d', est.modo === '3d'); $('bt2d').classList.toggle('on', est.modo === '2d'); $('bt3d').classList.toggle('on', est.modo === '3d');
    if (window.PCEB3D) PCEB3D.mostrar(est.modo === '3d');
    if (est.modo === '2d') reenquadrar();
  }
  $('bt2d').onclick = () => setModo('2d'); $('bt3d').onclick = () => setModo('3d');

  window.PCEB = { toast, pedir, est };

  // ================================================================== INICIALIZAÇÃO
  if (Q.has('ocultar')) Q.get('ocultar').split(',').forEach(k => { if (k in est.cols) est.cols[k] = false; });
  aplicarTema(); layoutCols(); layoutInf();
  (async () => {
    try {
      const r = await pedir('inicio');
      est.opcoes = r.opcoes; est.unidades = r.unidades; est.hospedeiro = r.hospedeiro;
      est.vigas = r.vigas.map(q => itemDe(q.viga)); ordenar(null);
      if (DEMO && DEMO.situacoes) est.vigas.forEach(v => { v.sit = DEMO.situacoes[v.id] || ''; });
      est.sel = est.vigas.length ? clamp((parseInt(Q.get('viga'), 10) || 1) - 1, 0, est.vigas.length - 1) : -1;
      botoes(); montarForm(); listaVigas();
      if (!item()) { limparResultado(); return; }
      await calcularAgora();
      if (Q.get('previa') === 'relatorio') { $('impressao').innerHTML = `<div class="rel">${corpoDemo()}</div>`; document.body.classList.add('previa'); }
      if (Q.has('enquadrar')) enquadrar();
      if (Q.has('dlg')) await abrirDentes(Q.get('dlg'));
      // teste/captura: rola a coluna de dados até um cartão (cartao=prot, cargas…)
      if (Q.has('cartao')) { const cd = document.querySelector(`[data-card="${Q.get('cartao')}"]`); if (cd) { cd.open = true; cd.scrollIntoView({ block: 'start' }); } }
      if (Q.has('zoom')) { const z = parseFloat(Q.get('zoom')); if (z > 0 && bbFolha) zoom(1 / z, bbFolha.x, bbFolha.y); }
      if (Q.has('rolar') && vista && bbFolha) { vista.y = bbFolha.y + parseFloat(Q.get('rolar')) * bbFolha.h; aplicarVista(); }
      if (Q.get('modo') === '3d') {
        setModo('3d');
        if (window.PCEB3D) PCEB3D.teste({ def: Q.has('def'), conc: Q.get('conc3') || undefined, zoom: parseFloat(Q.get('zoom3')) || undefined, foco: Q.has('foco3') ? parseFloat(Q.get('foco3')) : undefined, yaw: Q.has('yaw3') ? parseFloat(Q.get('yaw3')) : undefined, pitch: Q.has('pitch3') ? parseFloat(Q.get('pitch3')) : undefined });
        if (Q.has('vista3') && window.PCEB3D) PCEB3D.vista(Q.get('vista3'));
      }
      document.documentElement.dataset.pronto = '1';
    } catch (e) { toast(e.message, true); status('erro', 'sem hospedeiro'); $('vazioFolha').textContent = e.message; }
  })();
})();
