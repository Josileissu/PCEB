/* =====================================================================================
   PCEB — Janela de análise de pilar · INTERFACE (D75)
   A página não calcula engenharia: o cálculo (combinações, método geral em cada uma, seções, verificações) vem do núcleo
   (DEB.Core, ServicoJanelaPilar) pelas mensagens JSON. Aqui: formulário, lista, esquema de fôrma, diagramas ao longo da altura,
   seções com o diagrama de interação, relatório, unidades, tema e exportação.
   Hospedeiro: window.chrome.webview (CAD e Revit) ou, sem ele, a demonstração (respostas gravadas em window.PCEB_DEMO).
   Unidades internas (as do núcleo): kN, kN·cm, cm. Na tela: tf ou kN, tf·m ou kN·m, cm, mm.
   ===================================================================================== */
(function () {
  'use strict';
  const $ = id => document.getElementById(id);
  const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const fmt = (v, d = 2) => (v === null || v === undefined || !isFinite(v)) ? '—' : (+v).toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
  const fmtS = (v, d = 2) => (v === null || v === undefined || !isFinite(v)) ? '' : (+v).toLocaleString('pt-BR', { maximumFractionDigits: d, useGrouping: false });
  const num = s => { if (typeof s === 'number') return s; const f = parseFloat(String(s ?? '').trim().replace(/\s/g, '').replace(',', '.')); return isFinite(f) ? f : NaN; };
  const TF = 9.80665;
  const lerPref = k => { try { return localStorage.getItem('pceb.pilar.' + k); } catch (e) { return null; } };
  const gravarPref = (k, v) => { try { localStorage.setItem('pceb.pilar.' + k, v); } catch (e) { } };

  // ================================================================== estado
  const est = {
    un: lerPref('un') || 'tf', pilares: [], sel: 0, res: {}, sit: {}, comb: -1, modo: 'planos', secSel: -1, aba: 'resumo',
    host: null, mostrarDef: true,
  };
  const F = () => est.un === 'tf' ? TF : 1;                 // kN por unidade de força da tela
  const uF = () => est.un === 'tf' ? 'tf' : 'kN', uM = () => est.un === 'tf' ? 'tf·m' : 'kN·m';
  const fF = (kn, d = 2) => fmt(kn / F(), d) + ' ' + uF();
  const fM = (kncm, d = 2) => fmt(kncm / 100 / F(), d) + ' ' + uM();
  const atual = () => est.pilares[est.sel];
  const resAtual = () => atual() ? est.res[atual().id] : null;

  // ================================================================== ponte com o hospedeiro
  const host = window.chrome && window.chrome.webview;
  const DEMO = window.PCEB_DEMO || null;
  let seq = 0;
  const pend = new Map();
  function pedir(pedido, dados) {
    const id = ++seq, msg = Object.assign({ id, pedido }, dados || {});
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
    if (r.pedido === 'aviso') toast(r.texto || '', !!r.ruim);
    else if (r.pedido === 'recarregar') iniciar();
  }
  if (host) host.addEventListener('message', e => receber(e.data));
  function demoReceber(m) {
    const base = { id: m.id, pedido: m.pedido, ok: true };
    if (!DEMO) return Object.assign(base, { ok: false, erro: 'Sem hospedeiro e sem demonstração.' });
    switch (m.pedido) {
      case 'inicio': return Object.assign(base, DEMO.inicio);
      case 'calcular': {
        const id = m.pilar && m.pilar.id, ent = DEMO.entradas[id];
        if (ent && JSON.stringify(ent) === JSON.stringify(m.pilar)) return Object.assign(base, { resultado: DEMO.resultados[id] });
        return Object.assign(base, { ok: false, erro: 'Demonstração: só os exemplos vêm calculados. Abra a janela pelo CAD (ARMPILARJANELA) para recalcular.' });
      }
      case 'guardar': return Object.assign(base, { mensagem: '' });
      default: return Object.assign(base, { ok: false, erro: 'Demonstração sem desenho aberto: abra a janela pelo comando ARMPILARJANELA do CAD.' });
    }
  }

  let tToast = 0;
  function toast(t, ruim) {
    const e = $('toast'); e.textContent = t; e.className = 'on' + (ruim ? ' ruim' : '');
    clearTimeout(tToast); tToast = setTimeout(() => { e.className = ''; }, Math.max(ruim ? 6000 : 3500, String(t).length * 55));
  }

  // ================================================================== lista
  function novoId() { let i = est.pilares.length + 1; while (est.pilares.some(p => p.id === 'p' + i)) i++; return 'p' + i; }
  function desenharLista() {
    const ord = est.pilares.map((p, i) => i).sort((a, b) => est.pilares[a].nome.localeCompare(est.pilares[b].nome, 'pt-BR', { numeric: true }));
    $('lista').innerHTML = ord.map(i => {
      const p = est.pilares[i], s = est.sit[p.id] || '';
      return `<div class="pil${i === est.sel ? ' sel' : ''}" data-i="${i}"><b><span class="dot ${s}"></span>${esc(p.nome)}</b>` +
        `<small>${fmtS(p.b)} × ${fmtS(p.h)} · ${fmtS(p.comprimento)}${p.quantidade > 1 ? ' · ' + p.quantidade + ' pç' : ''}</small></div>`;
    }).join('');
    for (const el of document.querySelectorAll('.pil')) el.onclick = () => selecionar(+el.dataset.i);
  }
  function selecionar(i) {
    est.sel = Math.max(0, Math.min(est.pilares.length - 1, i)); est.comb = -1; est.secSel = -1;
    desenharLista(); desenharForm(); mostrar();
    if (atual() && !est.res[atual().id]) calcular();
  }

  // ================================================================== formulário
  // tipos: t texto, n número, f força (kN), k mola (kN/cm), m mola de giro (kN·cm/rad), r ângulo (rad, mostrado como 1/x), s lista, b caixa
  const OPC = {
    tipologia: [['Galpao', 'Galpão (δ ≤ H/300)'], ['Edificio', 'Edifício (δ ≤ H/1700)']],
    base: [['Engaste', 'Engastada (cálice)'], ['Rotula', 'Rotulada'], ['Mola', 'Semirrígida (mola de giro)']],
    trav: [['Livre', 'livre'], ['Fixo', 'fixo'], ['Mola', 'mola']],
    caso: [['G', 'g'], ['Q', 'q'], ['VentoX', 'vento x'], ['VentoY', 'vento y']],
    montagem: [['Furo', 'furo'], ['Alça de topo', 'alça de topo'], ['Nenhuma', 'nenhuma (alça de cima)']],
    furoDir: [['1-3', 'faces 1 e 3 (eixo em x)'], ['2-4', 'faces 2 e 4 (eixo em y)']],
    trrf: [[0, 'sem verificação'], [30, '30 min'], [60, '60 min'], [90, '90 min'], [120, '120 min'], [180, '180 min'], [240, '240 min']],
    facesFogo: [['1234', 'as quatro'], ['123', '1, 2 e 3 (face 4 protegida)'], ['134', '1, 3 e 4 (face 2 protegida)'], ['124', '1, 2 e 4 (face 3 protegida)'], ['234', '2, 3 e 4 (face 1 protegida)'],
      ['13', '1 e 3'], ['24', '2 e 4'], ['1', 'só a 1'], ['2', 'só a 2'], ['3', 'só a 3'], ['4', 'só a 4']],
    protensao: [['Nenhuma', 'sem protensão'], ['Cordoalhas', 'cordoalhas pré-tracionadas']],
    protPhi: [[9.5, 'φ9,5'], [12.7, 'φ12,7'], [15.2, 'φ15,2']],
    emenda: [['Nenhuma', 'sem emenda'], ['Chapas', 'chapas soldadas (CA-50 soldável ancorado)'], ['Bainhas', 'barras grauteadas em bainhas (alternativa)']],
    interface: [['Chaves de cisalhamento', 'chaves de cisalhamento'], ['Rugosa', 'rugosa'], ['Lisa', 'lisa']],
    ligacao: [['Nenhuma', '—'], ['Chumbador', 'chumbador'], ['Cantoneira', 'cantoneira soldada'], ['BarraPassante', 'barra passante (2º estágio)']],
    ponte: [['Nenhuma', 'nenhuma'], ['Calculada', 'calculada (NBR 8800 anexo B)'], ['Fabricante', 'reações do fabricante']],
    sup: [['Nenhum', 'nenhum'], ['Grampos', 'grampos nas barras'], ['GrampoS', 'grampos em S (caranguejo)'], ['EstriboInterno', 'estribo interno'], ['Losango', 'losango (45°)'], ['GrampoCentral', 'grampo central (antigo)']],
  };
  const GRUPOS = [
    ['Identificação', '', true, [['nome', 'Nome', 't'], ['quantidade', 'Quantidade', 'n'], ['tipologia', 'Tipologia', 's', OPC.tipologia]]],
    ['Geometria', 'seção e comprimento', true, [['b', 'b — largura em x (cm)', 'n'], ['h', 'h — largura em y (cm)', 'n'], ['comprimento', 'Comprimento total (cm)', 'n'],
      ['embutimento', 'Embutimento no cálice (cm)', 'n'], ['base', 'Base (topo do cálice)', 's', OPC.base], ['interface', 'Interface com o cálice', 's', OPC.interface], ['kBase', 'Mola da base (§·m/rad)', 'm']]],
    ['Materiais', '', false, [['fck', 'fck (MPa)', 'n'], ['fyk', 'fyk (MPa)', 'n'], ['cobrimento', 'Cobrimento (cm)', 'n'], ['gamaC', 'γc', 'n'], ['gamaS', 'γs', 'n'], ['alfaE', 'αE (agregado)', 'n']]],
    ['Armadura', 'longitudinal e estribos', true, [['phiL', 'φℓ (mm)', 'n'], ['nx', 'Barras por face em x (com os cantos)', 'n'], ['ny', 'Barras por face em y (com os cantos)', 'n'],
      ['phiT', 'φ estribo corrente (mm)', 'n'], ['st', 'Espaçamento corrente (cm)', 'n']]],
  ];
  const GRUPO_FASES = ['Fases transitórias', 'desforma, transporte, giro e montagem', false, [['fcjSaque', 'fcj no saque (MPa)', 'n'], ['fcjMontagem', 'fcj na montagem (MPa)', 'n'],
    ['alcaFace', 'Face das alças (1 a 4, para cima)', 'n'], ['alcaPct', 'Alças: distância às pontas (% de L)', 'n'], ['montagem', 'Montagem (giro) por', 's', OPC.montagem],
    ['furoPct', 'Furo: distância ao topo (% de L)', 'n'], ['furoDir', 'Furo: atravessa', 's', OPC.furoDir], ['coefDesforma', 'Coef. dinâmico na desforma', 'n'],
    ['coefTransporte', 'Coef. dinâmico no transporte', 'n'], ['coefGiro', 'Coef. dinâmico no giro', 'n'], ['gamaFases', 'γf das fases (construção)', 'n'],
    ['ventoMontagemQ', 'Vento de montagem q (kN/m²)', 'n'], ['ventoMontagemCa', 'Coef. de arrasto Ca', 'n'], ['gamaVentoMontagem', 'γ do vento na montagem', 'n']]];
  const GRUPO_PONTE = ['Ponte rolante', 'cargas no pilar', false, [['ponte', 'Ponte rolante', 's', OPC.ponte], ['ponteCota', 'Topo do trilho (cm, do pé)', 'n'],
    ['ponteFace', 'Face da viga de rolamento (1 a 4)', 'n'], ['ponteExc', 'Eixo do trilho ao eixo do pilar (cm)', 'n'],
    ['ponteCapacidade', 'Capacidade — carga içada (§)', 'f', 'C'], ['pontePeso', 'Peso da ponte sem o carro (§)', 'f', 'C'], ['ponteCarro', 'Peso do carro e gancho (§)', 'f', 'C'],
    ['ponteVao', 'Vão da ponte (cm)', 'n', 'C'], ['ponteAprox', 'Aproximação mínima do gancho (cm)', 'n', 'C'], ['ponteRodas', 'Rodas por lado', 'n', 'C'],
    ['ponteDistRodas', 'Distância entre rodas (cm)', 'n', 'C'], ['ponteVaoViga', 'Vão da viga de rolamento (cm)', 'n', 'C'],
    ['ponteRMax', 'Reação máxima no pilar, sem impacto (§)', 'f', 'F'], ['ponteRMin', 'Reação mínima concomitante (§)', 'f', 'F'],
    ['ponteHT', 'Frenagem transversal no pilar (§)', 'f', 'F'], ['ponteHL', 'Frenagem longitudinal no pilar (§)', 'f', 'F'],
    ['ponteImpacto', 'Impacto vertical (0,25 cabine/remoto; 0,10 botoeira)', 'n'], ['ponteLongitudinal', 'O pilar recebe a frenagem longitudinal', 'b'],
    ['psi0P', 'ψ0 da ponte', 'n'], ['psi1P', 'ψ1 da ponte (ELS)', 'n'], ['psi2P', 'ψ2 da ponte (fluência)', 'n']]];
  const GRUPO_FOGO = ['Incêndio', 'NBR 15200', false, [['trrf', 'TRRF (NBR 14432)', 's', OPC.trrf], ['facesFogo', 'Faces expostas ao fogo', 's', OPC.facesFogo],
    ['gamaGFogo', 'γg da combinação excepcional', 'n'], ['gamaQFogo', 'γq da combinação excepcional', 'n']]];
  const GRUPO_EMENDA = ['Emenda', 'pilar em duas peças', false, [['emenda', 'Emenda', 's', OPC.emenda], ['emendaCota', 'Cota da junta (cm, do pé)', 'n'],
    ['emendaNx', 'Barras da junta por face em x (com os cantos)', 'n'], ['emendaNy', 'Barras da junta por face em y (com os cantos)', 'n'],
    ['emendaPhi', 'φ das barras da junta (mm)', 'n'], ['emendaA', 'Eixo das barras à face (cm)', 'n'], ['emendaAncoragem', 'Comprimento ancorado de cada barra (cm)', 'n'],
    ['emendaFckGraute', 'fck do graute (MPa)', 'n'], ['emendaMu', 'μ da junta grauteada (0,6 lisa; 1,0 rugosa)', 'n', 'B'],
    ['emendaChapaLarg', 'Chapa: largura (cm)', 'n', 'C'], ['emendaChapaEsp', 'Chapa: espessura (mm)', 'n', 'C'], ['emendaChapaFy', 'Chapa: fy (MPa)', 'n', 'C'],
    ['emendaSoldaBarra', 'Solda barra–chapa: cordão por barra (cm)', 'n', 'C'], ['emendaSoldaChapas', 'Solda entre chapas: cordão por canto (cm)', 'n', 'C'],
    ['emendaFilete', 'Perna do filete (mm, E70)', 'n', 'C']]];
  const GRUPO_PROT = ['Protensão', 'pré-tração', false, [['protensao', 'Protensão', 's', OPC.protensao], ['protPhi', 'Cordoalha (CP-190 RB)', 's', OPC.protPhi],
    ['protNx', 'Cordoalhas por face em x (com os cantos)', 'n'], ['protNy', 'Cordoalhas por face em y (com os cantos)', 'n'], ['protA', 'Eixo das cordoalhas à face (cm)', 'n'],
    ['protSigmaPi', 'σpi na pista (MPa)', 'n'], ['protUmidade', 'Umidade do ambiente (%)', 'n'], ['protLiberacaoGradual', 'Liberação gradual', 'b']]];
  const GRUPO_ANALISE = ['Análise e combinações', 'método geral sempre', false, [['gamaG', 'γg', 'n'], ['gamaQ', 'γq (q e vento)', 'n'], ['psi0Q', 'ψ0 de q', 'n'], ['psi2Q', 'ψ2 de q', 'n'],
    ['psi0V', 'ψ0 do vento', 'n'], ['psi1V', 'ψ1 do vento (ELS)', 'n'], ['fi', 'Fluência φ (0 = sem)', 'n'], ['theta1', 'θ1 imperfeição (1/x; vazio = norma)', 'r'],
    ['usarGamaF3', 'Formulação com γf3 = 1,1 (15.3.1)', 'b'], ['pesoProprio', 'Peso próprio automático', 'b'], ['pesoEspecifico', 'Peso específico (kN/m³)', 'n']]];

  function paraTela(v, tipo) {
    if (tipo === 'f') return fmtS(v / F(), 3);
    if (tipo === 'k') return fmtS(v / F(), 3);
    if (tipo === 'm') return fmtS(v / 100 / F(), 0);
    if (tipo === 'r') return v > 0 ? fmtS(1 / v, 0) : '';
    return fmtS(v, 4);
  }
  function deTela(s, tipo) {
    if (tipo === 'r') { const x = num(s); return isFinite(x) && x > 0 ? 1 / x : 0; }
    const x = num(s); if (!isFinite(x)) return NaN;
    if (tipo === 'f' || tipo === 'k') return x * F();
    if (tipo === 'm') return x * 100 * F();
    return x;
  }
  const abertos = {};
  function campo(p, [k, rot, tipo, opc]) {
    if (k === 'kBase' && p.base !== 'Mola') return '';
    if ((k === 'facesFogo' || k === 'gamaGFogo' || k === 'gamaQFogo') && !(p.trrf > 0)) return '';
    if (k.startsWith('prot') && k !== 'protensao' && p.protensao !== 'Cordoalhas') return '';
    if (k.startsWith('emenda') && k !== 'emenda' && (!p.emenda || p.emenda === 'Nenhuma')) return '';
    if (k.startsWith('emenda') && opc === 'B' && p.emenda !== 'Bainhas') return '';
    if (k.startsWith('emenda') && opc === 'C' && p.emenda !== 'Chapas') return '';
    // ponte rolante: só o que vale no modo escolhido
    if (k.startsWith('ponte') && k !== 'ponte' || /^psi.P$/.test(k)) {
      if (!p.ponte || p.ponte === 'Nenhuma') return '';
      if (opc === 'C' && p.ponte !== 'Calculada') return '';
      if (opc === 'F' && p.ponte !== 'Fabricante') return '';
    }
    const r = rot.replace('§', uF());
    if (tipo === 's') return `<label>${esc(r)}</label><select data-k="${k}"${typeof opc[0][0] === 'number' ? ' data-t="sn"' : ''}>${opc.map(([v, t]) => `<option value="${v}"${p[k] === v ? ' selected' : ''}>${esc(t)}</option>`).join('')}</select>`;
    if (tipo === 'b') return `<label>${esc(r)}</label><input type="checkbox" data-k="${k}" data-t="b"${p[k] ? ' checked' : ''}>`;
    if (tipo === 't') return `<label>${esc(r)}</label><input data-k="${k}" data-t="t" value="${esc(p[k])}">`;
    return `<label>${esc(r)}</label><input data-k="${k}" data-t="${tipo}" value="${esc(paraTela(p[k], tipo))}">`;
  }
  function grupo(p, [tit, sub, aberto, campos], extra = '') {
    const ab = abertos[tit] ?? aberto;
    return `<details data-g="${esc(tit)}"${ab ? ' open' : ''}><summary>${esc(tit)} <small>${esc(sub)}</small></summary><div class="grid">${campos.map(c => campo(p, c)).join('')}</div>${extra}</details>`;
  }
  function desenharForm() {
    const p = atual(), f = $('form');
    if (!p) { f.innerHTML = '<p class="nota">Nenhum pilar. Use “＋ novo”.</p>'; return; }
    const sel = (opc, v, attrs) => `<select ${attrs}>${opc.map(([o, t]) => `<option value="${o}"${v === o ? ' selected' : ''}>${esc(t)}</option>`).join('')}</select>`;
    const niv = `<table class="ed"><tr><th>Nome</th><th>Cota</th><th>Trav. x</th><th>k x</th><th>Trav. y</th><th>k y</th><th></th></tr>` +
      p.niveis.map((n, i) => `<tr><td><input data-n="${i}" data-k="nome" data-t="t" value="${esc(n.nome)}"></td>` +
        `<td><input data-n="${i}" data-k="cota" data-t="n" value="${fmtS(n.cota)}"></td>` +
        `<td>${sel(OPC.trav, n.travX, `data-n="${i}" data-k="travX"`)}</td><td><input data-n="${i}" data-k="kx" data-t="k" value="${paraTela(n.kx, 'k')}"${n.travX === 'Mola' ? '' : ' disabled'}></td>` +
        `<td>${sel(OPC.trav, n.travY, `data-n="${i}" data-k="travY"`)}</td><td><input data-n="${i}" data-k="ky" data-t="k" value="${paraTela(n.ky, 'k')}"${n.travY === 'Mola' ? '' : ' disabled'}></td>` +
        `<td class="x" data-deln="${i}" title="Tirar o nível">✕</td></tr>`).join('') + `</table><button class="tb mais" id="btMaisNivel">＋ nível</button> <button class="tb mais" id="btMolasPortico" title="kx e ky dos níveis marcados como mola, pelos outros pilares da lista com nível de mesmo nome (vigas articuladas; 0,8·Eci·Ic)">molas pelo pórtico</button>` +
      `<table class="ed" style="margin-top:8px"><tr><th>Ligação com a viga</th><th>Tipo</th><th>Interface</th><th>Aço (cm²)</th><th>fyk</th></tr>` +
      p.niveis.map((n, i) => { const sem = !n.ligacao || n.ligacao === 'Nenhuma'; return `<tr><td>${esc(n.nome)}</td><td>${sel(OPC.ligacao, n.ligacao || 'Nenhuma', `data-n="${i}" data-k="ligacao"`)}</td>` +
        `<td>${sel(OPC.interface, n.ligInterface || 'Rugosa', `data-n="${i}" data-k="ligInterface"${sem ? ' disabled' : ''}`)}</td>` +
        `<td><input data-n="${i}" data-k="ligAs" data-t="n" value="${fmtS(n.ligAs || 0)}"${sem ? ' disabled' : ''}></td>` +
        `<td><input data-n="${i}" data-k="ligFyk" data-t="n" value="${fmtS(n.ligFyk || 500)}"${sem ? ' disabled' : ''}></td></tr>`; }).join('') + `</table>` +
      `<div class="nota">Cota a partir do pé do pilar. Travamento por nível e direção: <b>fixo</b> (laje/viga indeslocável), <b>mola</b> (k em ${uF()}/cm, a rigidez do pórtico) ou <b>livre</b> (viga articulada que só apoia). O método geral usa os apoios reais: não há comprimento de flambagem a escolher. Ligação com a viga: a força horizontal do travamento (com a 2ª ordem) mais as cargas horizontais da cota passa pela ligação — chumbador por cisalhamento-atrito μ·(As·fyd + 0,9·Ng) com μ da interface (lisa 0,6, rugosa 1,0, chaves 1,4), cantoneira soldada pelo corte 0,6·A·fyd, barra passante do 2º estágio como tirante A·fyd [conferir]. Resultado em Verificações → Cálice e ligações.</div>`;
    const car = `<table class="ed"><tr><th>Nome</th><th>Cota</th><th>Caso</th><th>N</th><th>ex</th><th>ey</th><th>Hx</th><th>Hy</th><th></th></tr>` +
      p.cargas.map((c, i) => `<tr><td><input data-c="${i}" data-k="nome" data-t="t" value="${esc(c.nome)}"></td>` +
        `<td><input data-c="${i}" data-k="cota" data-t="n" value="${fmtS(c.cota)}"></td><td>${sel(OPC.caso, c.caso, `data-c="${i}" data-k="caso"`)}</td>` +
        ['n', 'ex', 'ey', 'hx', 'hy'].map(k => `<td><input data-c="${i}" data-k="${k}" data-t="${k === 'ex' || k === 'ey' ? 'n' : 'f'}" value="${paraTela(c[k], k === 'ex' || k === 'ey' ? 'n' : 'f')}"></td>`).join('') +
        `<td class="x" data-delc="${i}" title="Tirar a carga">✕</td></tr>`).join('') + `</table><button class="tb mais" id="btMaisCarga">＋ carga</button>` +
      `<div class="nota">Valores característicos: N e H em ${uF()}, excentricidades ex/ey em cm (a reação da viga no consolo vira N·e). O vento é dado no sentido +; a janela combina também o sentido −. Peso próprio entra sozinho.</div>`;
    const refs = [['pe', 'pé do pilar'], ['topo', 'topo (para baixo)'], ...p.niveis.map(n => [n.nome, 'nível ' + n.nome])];
    // consolos: tipo do catálogo (ARMCONSOLOS), faces, topo a partir do pé, deslocamento; a carga vem das cargas no nível
    const cat = (est.host && est.host.consolos) || [], tipos = cat.map(c => [c.nome, c.nome + (c.duplo ? ' (duplo)' : '')]);
    const facesDe = nome => (cat.find(c => c.nome === nome) || {}).duplo ? [['1 e 3', '1 e 3 (x)'], ['2 e 4', '2 e 4 (y)']] : [['1', '1 (−x)'], ['2', '2 (−y)'], ['3', '3 (+x)'], ['4', '4 (+y)']];
    const con = `<table class="ed"><tr><th>Tipo</th><th>Faces</th><th>Topo (do pé)</th><th>Desloc.</th><th>Carga reconhecida</th><th></th></tr>` +
      (p.consolos || []).map((c, i) => `<tr><td>${sel(tipos.some(q => q[0] === c.tipo) ? tipos : [...tipos, [c.tipo, c.tipo + ' (fora do catálogo)']], c.tipo, `data-o="${i}" data-k="tipo"`)}</td>` +
        `<td>${sel(facesDe(c.tipo).some(q => q[0] === c.faces) ? facesDe(c.tipo) : [...facesDe(c.tipo), [c.faces, c.faces]], c.faces, `data-o="${i}" data-k="faces"`)}</td>` +
        ['cota', 'desl'].map(k => `<td><input data-o="${i}" data-k="${k}" data-t="n" value="${fmtS(c[k])}"></td>`).join('') +
        `<td class="nota" id="cres${i}">${cargaConsolo(i)}</td>` +
        `<td class="x" data-delo="${i}" title="Tirar o consolo">✕</td></tr>`).join('') +
      `</table><button class="tb mais" id="btMaisConsolo"${cat.length ? '' : ' disabled'}>＋ consolo</button>` +
      `<div class="nota">Tipos do catálogo do ARMCONSOLOS (geometria e armadura). Faces: 1 = −x, 2 = −y, 3 = +x, 4 = +y. A carga de cada face é a das cargas verticais (g e q) a até 30 cm do topo do consolo com excentricidade para fora daquela face; a = |e| − meia dimensão. Cálculo pela NBR 9062 7.3 (relatório em Verificações → Consolos); a folha PP-1 leva os consolos.</div>`;
    const zon = `<div class="grid"><label>Suplementar no trecho corrente</label>${sel(OPC.sup, p.supCorrente || 'Nenhum', 'data-k="supCorrente"')}</div>` +
      `<table class="ed"><tr><th>Zona</th><th>Medida a partir</th><th>De</th><th>Até</th><th>φt</th><th>s</th><th>Suplementar</th><th></th></tr>` +
      (p.zonas || []).map((z, i) => `<tr><td><input data-z="${i}" data-k="nome" data-t="t" value="${esc(z.nome)}"></td>` +
        `<td>${sel(refs.some(r => r[0] === z.ref) ? refs : [...refs, [z.ref, z.ref + ' (não existe)']], z.ref, `data-z="${i}" data-k="ref"`)}</td>` +
        ['de', 'ate', 'phiT', 's'].map(k => `<td><input data-z="${i}" data-k="${k}" data-t="n" value="${fmtS(z[k])}"></td>`).join('') +
        `<td>${sel(OPC.sup, z.sup || 'Nenhum', `data-z="${i}" data-k="sup"`)}</td><td class="x" data-delz="${i}" title="Tirar a zona">✕</td></tr>`).join('') +
      `</table><button class="tb mais" id="btMaisZona">＋ zona</button> <button class="tb mais" id="btZonasPadrao" title="Base: do pé até 160 cm acima do cálice, φ8 c/10; topo: últimos 100 cm, φ8 c/5 (o padrão do template PP-1)">zonas padrão</button>` +
      `<div class="nota">Cada zona é medida a partir do pé, do topo (para baixo) ou de um nível (de/até negativos = abaixo dele); onde duas se sobrepõem vale o menor espaçamento, e fora delas o trecho corrente. <b>Suplementar</b> contra a flambagem das longitudinais (NBR 6118 18.2.4): o estribo protege as barras dos cantos e até duas a no máximo 20φt de cada canto; as outras pedem grampos, estribo interno ou losango (barra no meio de cada face) — o programa monta o escolhido e confere; o que ele não alcançar recebe grampos, com aviso.</div>`;
    const ab = (t, a) => abertos[t] ?? a;
    f.innerHTML = GRUPOS.map(g => g[0] === 'Armadura' ? grupo(p, g, `<button class="tb mais" id="btSugerir" title="A armadura mais leve que atende: bitola, barras por face e estribos (método geral conferido no fim)">Sugerir armadura pelo cálculo</button>`) : grupo(p, g)).join('') +
      `<details data-g="Estribos"${ab('Estribos', true) ? ' open' : ''}><summary>Estribos <small>zonas e suplementares</small></summary>${zon}</details>` +
      `<details data-g="Consolos"${ab('Consolos', (p.consolos || []).length > 0) ? ' open' : ''}><summary>Consolos <small>catálogo e carga do nível</small></summary>${con}</details>` +
      `<details data-g="Níveis"${ab('Níveis', true) ? ' open' : ''}><summary>Níveis e travamentos <small>por direção</small></summary>${niv}</details>` +
      `<details data-g="Cargas"${ab('Cargas', true) ? ' open' : ''}><summary>Cargas <small>características, por nível</small></summary>${car}</details>` +
      grupo(p, GRUPO_PONTE, p.ponte && p.ponte !== 'Nenhuma' ? `<div class="nota">Faces: 1 = −x, 2 = −y, 3 = +x, 4 = +y (a viga de rolamento; a frenagem transversal anda nessa direção, a longitudinal na outra). Calculada: rodas com o carro na aproximação mínima, viga de rolamento biapoiada entre pilares (linha de influência), transversal = maior de 10 % (Q + carro), 5 % (Q + ponte + carro) e 15 % Q, metade por trilho; longitudinal = 10 % das rodas de um trilho. Combinações com a ponte principal e com o vento na direção da frenagem; deslocamento no trilho ≤ mín(H/400; 50 mm) (critério adotado). Um consolo no nível do trilho, na mesma face, recebe a reação e a frenagem. Resultado em Verificações → Ponte rolante.</div>` : '') +
      grupo(p, GRUPO_FOGO, p.trrf > 0 ? `<div class="nota">Método simplificado (NBR 15200 8.4) com a seção reduzida: temperaturas da seção pelo incêndio-padrão (anexos C e F), concreto acima de 500 °C desprezado (isoterma de 500 °C), barras com ks,θ da Tabela 2; método geral com 2ª ordem na combinação excepcional γg·g + γq·0,7·ψ2·q, sem vento, γm = 1,0. O método analítico (8.3) entra quando os limites dele valem. Resultado em Verificações → Incêndio e na aba “Incêndio”.</div>` : '') +
      grupo(p, GRUPO_PROT, p.protensao === 'Cordoalhas' ? `<div class="nota">Pré-tração com cordoalhas aderentes no contorno (arranjo simétrico: protensão centrada). Perdas como na viga protendida (NBR 6118 9.6.3: acomodação de 6 mm em pista de 120 m, relaxação até a liberação com 1 dia, encurtamento elástico no fcj do saque, retração, fluência e relaxação pelo processo simplificado, φ e εcs da Tabela 8.1). No ELU as cordoalhas entram na seção com o pré-alongamento (17.2.2): Ap + As no método geral. P0 comprime a peça na desforma, no transporte e no giro. ℓbpd contra o embutimento (senão o topo do cálice é verificado só com a armadura passiva) e ℓbpt contra as alças. Resultado em Verificações → Protensão.</div>` : '') +
      grupo(p, GRUPO_EMENDA, p.emenda && p.emenda !== 'Nenhuma' ? `<div class="nota">Depois de grauteada a emenda é contínua (o modelo não muda). Na junta só trabalham as barras que a atravessam (em bainhas, ou as barras de ancoragem das chapas), com o menor fck entre pilar e graute: flexo-compressão com os esforços do método geral na cota, ancoragem (lb da NBR 6118 9.4.2.4, no graute ou no concreto). Chapas soldadas (o padrão): CA-50 soldável soldado em chapas nos cantos e ancorado no concreto de cada peça; a solda de cada barra leva As·fyd, a solda entre as chapas leva a tração do canto + Vd/4, e a chapa escoa na seção bruta (NBR 8800, E70) — sem atrito. Bainhas (alternativa): atrito μ·(As·fyd + Nd,mín). Fases: desforma, transporte e giro de cada peça; a inferior montada sozinha; a superior escorada até o graute curar. Resultado em Verificações → Emenda e na aba “Fases transitórias”.</div>` : '') +
      grupo(p, GRUPO_FASES, `<div class="nota">Alças simétricas ao CG (regra do template PP-1); transporte sobre calços sob as alças; giro com o pé no chão. Limites: σct ≤ fctk,inf,j (sem fissurar) e σc ≤ 0,7·fcj na desforma, no transporte e no giro; ELU com γf × coef. e a armadura no fcj. Montagem: em pé no cálice, sem as vigas, pelo método geral. Resultados na aba “Fases transitórias”. A folha PP-1 leva fcj, alças e furo.</div>`) +
      grupo(p, GRUPO_ANALISE, `<div class="nota">2ª ordem local pelo método geral (NBR 6118 15.8.3.2) em todas as combinações: relação momento-curvatura da seção armada (1,10·fcd e fyd), P-Δ, imperfeição local θ1 por trecho, fluência por 15.8.4 quando λ &gt; 90. Resistência verificada com 0,85·fcd.</div>`);
    for (const d of f.querySelectorAll('details')) d.addEventListener('toggle', () => { abertos[d.dataset.g] = d.open; });
    for (const el of f.querySelectorAll('input,select')) el.addEventListener('change', () => mudou(el));
    $('btMaisNivel').onclick = () => { const z = Math.max(p.embutimento + 10, ...p.niveis.map(n => n.cota)); p.niveis.push({ nome: 'nível', cota: Math.min(p.comprimento, z === p.embutimento + 10 ? p.comprimento : z), travX: 'Livre', travY: 'Livre', kx: 0, ky: 0, ligacao: 'Nenhuma', ligInterface: 'Rugosa', ligAs: 0, ligFyk: 500 }); desenharForm(); alterado(); };
    $('btSugerir').onclick = sugerir;
    $('btMolasPortico').onclick = async () => {
      try {
        const r = await pedir('molasPortico', { pilar: JSON.parse(JSON.stringify(p)), pilares: est.pilares });
        if (atual() !== p || !r.pilar) return;
        r.pilar.niveis.forEach((n, i) => { if (p.niveis[i]) { p.niveis[i].kx = n.kx; p.niveis[i].ky = n.ky; } });
        desenharForm(); alterado(); toast(r.mensagem);
      } catch (e) { toast(e.message, true); }
    };
    $('btMaisConsolo').onclick = () => {
      const c0 = cat[0]; if (!c0) return;
      const nv = [...p.niveis].sort((a, b) => b.cota - a.cota)[0];
      (p.consolos = p.consolos || []).push({ tipo: c0.nome, faces: c0.duplo ? '1 e 3' : '3', cota: nv ? nv.cota : p.comprimento, desl: 0 });
      abertos['Consolos'] = true; desenharForm(); alterado();
    };
    for (const el of f.querySelectorAll('[data-delo]')) el.onclick = () => { p.consolos.splice(+el.dataset.delo, 1); desenharForm(); alterado(); };
    $('btMaisZona').onclick = () => { (p.zonas = p.zonas || []).push({ nome: 'zona', ref: p.niveis.length ? p.niveis[0].nome : 'pe', de: -30, ate: 30, phiT: Math.max(8, p.phiT), s: 10, sup: p.supCorrente || 'Nenhum' }); desenharForm(); alterado(); };
    $('btZonasPadrao').onclick = () => {
      const phi = Math.max(8, p.phiT), sup = p.supCorrente && p.supCorrente !== 'GrampoCentral' ? p.supCorrente : 'Nenhum';
      p.zonas = [{ nome: 'base', ref: 'pe', de: 0, ate: p.embutimento + 160, phiT: phi, s: 10, sup }, { nome: 'topo', ref: 'topo', de: 0, ate: 100, phiT: phi, s: 5, sup }, ...(p.zonas || []).filter(z => z.nome !== 'base' && z.nome !== 'topo')];
      desenharForm(); alterado();
    };
    for (const el of f.querySelectorAll('[data-delz]')) el.onclick = () => { p.zonas.splice(+el.dataset.delz, 1); desenharForm(); alterado(); };
    $('btMaisCarga').onclick = () => { p.cargas.push({ nome: '', cota: p.comprimento, caso: 'G', n: 0, ex: 0, ey: 0, hx: 0, hy: 0 }); desenharForm(); alterado(); };
    for (const el of f.querySelectorAll('[data-deln]')) el.onclick = () => { p.niveis.splice(+el.dataset.deln, 1); desenharForm(); alterado(); };
    for (const el of f.querySelectorAll('[data-delc]')) el.onclick = () => { p.cargas.splice(+el.dataset.delc, 1); desenharForm(); alterado(); };
  }
  function mudou(el) {
    const p = atual(), k = el.dataset.k, t = el.dataset.t;
    let alvo = p;
    if (el.dataset.n !== undefined) alvo = p.niveis[+el.dataset.n];
    if (el.dataset.c !== undefined) alvo = p.cargas[+el.dataset.c];
    if (el.dataset.z !== undefined) alvo = p.zonas[+el.dataset.z];
    if (el.dataset.o !== undefined) {
      alvo = p.consolos[+el.dataset.o];
      // tipo trocado: as faces seguem o tipo (duplo = par oposto)
      if (k === 'tipo') { const c = ((est.host && est.host.consolos) || []).find(q => q.nome === el.value); if (c) alvo.faces = c.duplo ? (['2', '4', '2 e 4'].includes(alvo.faces) ? '2 e 4' : '1 e 3') : (alvo.faces.startsWith('2') ? '2' : alvo.faces.startsWith('1') ? '1' : alvo.faces.startsWith('4') ? '4' : '3'); alvo.tipo = el.value; desenharForm(); alterado(); return; }
    }
    // nível renomeado: as zonas medidas a partir dele acompanham
    if (el.dataset.n !== undefined && k === 'nome') for (const z of p.zonas || []) if (z.ref === alvo.nome) z.ref = el.value;
    let v;
    if (el.tagName === 'SELECT') v = t === 'sn' ? +el.value : el.value;
    else if (t === 'b') v = el.checked;
    else if (t === 't') v = el.value;
    else { v = deTela(el.value, t); if (!isFinite(v)) { el.classList.add('erro'); return; } }
    el.classList.remove('erro');
    if (k === 'quantidade' || k === 'nx' || k === 'ny' || k === 'alcaFace' || k === 'ponteFace' || k === 'ponteRodas' || k === 'emendaNx' || k === 'emendaNy' || k === 'protNx' || k === 'protNy') v = Math.round(v);
    alvo[k] = v;
    if (k === 'travX' || k === 'travY' || k === 'base' || k === 'ponte' || k === 'trrf' || k === 'emenda' || k === 'protensao' || k === 'ligacao' || (k === 'nome' && el.dataset.z === undefined)) { desenharForm(); desenharLista(); }
    alterado();
  }
  let tCalc = 0, tGuardar = 0;
  function alterado() {
    const p = atual(); if (!p) return;
    delete est.res[p.id]; est.sit[p.id] = '';
    desenharLista(); mostrar();
    clearTimeout(tCalc); tCalc = setTimeout(calcular, 650);
    clearTimeout(tGuardar); tGuardar = setTimeout(() => pedir('guardar', { pilares: est.pilares }).then(r => { if (r.mensagem) toast(r.mensagem); }).catch(() => { }), 1500);
  }

  // ================================================================== cálculo
  let calcSeq = 0;
  async function calcular() {
    const p = atual(); if (!p) return;
    const meu = ++calcSeq, id = p.id, copia = JSON.parse(JSON.stringify(p));
    $('ocupado').classList.add('on');
    try {
      const r = await pedir('calcular', { pilar: copia });
      est.res[id] = r.resultado;
      const s = r.resultado.situacao;
      est.sit[id] = s === 'OK' ? 'ok' : s === 'NÃO ATENDE' ? 'nao' : 'conf';
    } catch (e) {
      est.sit[id] = 'erro'; delete est.res[id];
      toast(e.message, true);
    } finally {
      if (meu === calcSeq) $('ocupado').classList.remove('on');
    }
    if (atual() && atual().id === id) { if (est.secSel < 0) est.secSel = 0; mostrar(); }
    desenharLista();
  }

  // armadura sugerida pelo cálculo: o núcleo devolve o pilar com φℓ, barras por face, φt e s novos e o cálculo dele
  async function sugerir() {
    const p = atual(); if (!p) return;
    const antes = `${p.phiL}|${p.nx}|${p.ny}|${p.phiT}|${p.st}`, texto = `antes: φ${fmtS(p.phiL, 1)}, ${p.nx} × ${p.ny} por face, estribos φ${fmtS(p.phiT, 1)} c/${fmtS(p.st)}`;
    $('ocupado').classList.add('on'); const b = $('btSugerir'); if (b) b.disabled = true;
    try {
      const r = await pedir('sugerir', { pilar: JSON.parse(JSON.stringify(p)) });
      if (!r.pilar) { toast(r.mensagem, true); return; }
      if (atual() !== p) return;
      for (const k of ['phiL', 'nx', 'ny', 'phiT', 'st', 'supCorrente', 'zonas']) p[k] = r.pilar[k];
      est.res[p.id] = r.resultado; const s = r.resultado.situacao;
      est.sit[p.id] = s === 'OK' ? 'ok' : s === 'NÃO ATENDE' ? 'nao' : 'conf';
      desenharForm(); desenharLista(); mostrar();
      if (`${p.phiL}|${p.nx}|${p.ny}|${p.phiT}|${p.st}` !== antes) {
        clearTimeout(tGuardar); tGuardar = setTimeout(() => pedir('guardar', { pilares: est.pilares }).catch(() => { }), 300);
        toast(`${r.mensagem} (${texto})`);
      } else toast(r.mensagem + ' É a armadura que já está.');
    } catch (e) { toast(e.message, true); }
    finally { $('ocupado').classList.remove('on'); if ($('btSugerir')) $('btSugerir').disabled = false; }
  }

  // ================================================================== BOTÃO CORRIGIR (05/12/2026; o da viga, D66)
  // O núcleo devolve as estratégias que resolvem a verificação, cada uma com o pilar já alterado (e calculado, no cache): uma só é
  // aplicada direto; com várias, o engenheiro escolhe.
  async function corrigir(bt) {
    const p = atual(); if (!p || bt.disabled) return;
    const grupo = bt.dataset.corrG, item = bt.dataset.corrI;
    bt.disabled = true; $('ocupado').classList.add('on');
    try {
      const r = await pedir('corrigir', { pilar: JSON.parse(JSON.stringify(p)), grupo, item });
      if (atual() !== p) return;
      const ps = r.propostas || [];
      if (!ps.length) toast(r.mensagem || 'Nenhuma correção automática resolve esta verificação.', true);
      else if (ps.length === 1) aplicarCorrecao(p, ps[0]);
      else escolherCorrecao(p, grupo + ' — ' + item, ps);
    } catch (e) { toast('Corrigir: ' + e.message, true); }
    finally { bt.disabled = false; $('ocupado').classList.remove('on'); }
  }
  function aplicarCorrecao(p, q) {
    if (atual() !== p) return;
    const id = p.id;
    for (const k of Object.keys(q.pilar)) p[k] = q.pilar[k];
    p.id = id;
    desenharForm(); desenharLista(); calcular().then(mostrar);
    clearTimeout(tGuardar); tGuardar = setTimeout(() => pedir('guardar', { pilares: est.pilares }).catch(() => { }), 300);
    toast(q.titulo + ' — ' + q.mudanca);
  }
  function escolherCorrecao(p, oque, ps) {
    $('corrOq').textContent = oque;
    $('corrOps').innerHTML = ps.map((q, i) => `<button type="button" class="op" data-i="${i}"><b>${esc(q.titulo)}</b><span>${esc(q.mudanca)}</span><small>${esc(q.efeito)}</small></button>`).join('');
    $('corrOps').onclick = e => { const b = e.target.closest('.op'); if (!b) return; $('corr').hidden = true; aplicarCorrecao(p, ps[+b.dataset.i]); };
    $('corr').hidden = false;
  }
  $('corrFechar').addEventListener('click', () => { $('corr').hidden = true; });
  $('rel').addEventListener('click', e => { const b = e.target.closest('[data-corr-g]'); if (b) corrigir(b); });

  // ================================================================== cabeçalho e seleção de combinação
  // carga reconhecida e situação de cada face do consolo i (do último cálculo)
  function cargaConsolo(i) {
    const r = resAtual(), cs = ((r && r.consolos) || []).filter(q => q.indice === i + 1);
    if (!r) return '—';
    return cs.map(q => q.vg + q.vq > 0 ? `face ${q.face}: ${fmt((q.vg + q.vq) / F(), 2)} ${uF()}, a = ${fmtS(q.a, 1)} cm (${esc(q.cargas)}) — <span class="${q.situacao === 'Ok' ? 'ok' : q.situacao === 'Conferir' ? 'conf' : 'nao'}">${q.situacao === 'Ok' ? 'atende' : q.situacao === 'Conferir' ? 'conferir' : 'não atende'}</span>`
      : `face ${q.face}: sem carga no nível`).join('<br>') || '—';
  }
  function mostrar() {
    const p = atual(), r = resAtual();
    $('hdrPilar').textContent = p ? `${p.nome} — ${fmtS(p.b)} × ${fmtS(p.h)} · L = ${fmtS(p.comprimento)} cm · ${p.quantidade} peça${p.quantidade > 1 ? 's' : ''}` : '—';
    const pill = $('hdrSit');
    if (!r) { pill.className = 'pill'; pill.textContent = est.sit[p && p.id] === 'erro' ? 'erro no cálculo' : 'não calculado'; }
    else { pill.className = 'pill ' + (r.situacao === 'OK' ? 'ok' : r.situacao === 'NÃO ATENDE' ? 'nao' : 'conf'); pill.textContent = r.situacao === 'OK' ? 'atende' : r.situacao === 'NÃO ATENDE' ? `${r.naoAtendidas} não atende${r.naoAtendidas > 1 ? 'm' : ''}` : 'atenção'; }
    const sc = $('selComb');
    sc.innerHTML = '<option value="-1">— combinação —</option>' + (r ? r.combinacoes.map((c, i) => `<option value="${i}"${i === est.comb ? ' selected' : ''}>${c.els || c.fogo ? '' : 'ELU · '}${esc(c.nome)}${c.convergiu ? '' : ' ✕'}</option>`).join('') : '');
    $('btEnv').classList.toggle('on', est.comb < 0);
    desenharFolha(); desenharEsforcos(); desenharSecoes(); desenharRelatorio();
    if (p) (p.consolos || []).forEach((c, i) => { const el = $('cres' + i); if (el) el.innerHTML = cargaConsolo(i); });
  }
  $('selComb').onchange = e => { est.comb = +e.target.value; mostrar(); };
  $('btEnv').onclick = () => { est.comb = -1; mostrar(); };

  // ================================================================== folha (esquema de fôrma e armadura)
  const vbFolha = { x: 0, y: 0, w: 0, h: 0, base: null };
  let modoFolha = lerPref('folha') || 'esquema';
  function desenharFolha() {
    const p = atual(), svg = $('svgFolha');
    $('btEsq').classList.toggle('on', modoFolha !== 'pp1'); $('btPP1').classList.toggle('on', modoFolha === 'pp1');
    svg.classList.remove('fx');
    if (!p) { svg.innerHTML = ''; return; }
    const rf = resAtual();
    if (modoFolha === 'pp1') {
      if (rf && rf.folha && rf.folha.svg) { folhaPP1(svg, rf.folha); return; }
      $('subFolha').textContent = '(a folha PP-1 sai com o cálculo)';
    } else $('subFolha').textContent = '(esquema)';
    // pilar deitado, como na prancha: cota ao longo de x (pé à esquerda), a vista 1 mostra b (x da seção para cima), a vista 2 mostra h
    const L = p.comprimento, emb = p.embutimento, b = p.b, h = p.h, cob = p.cobrimento + p.phiT / 10 + p.phiL / 20;
    const fs = Math.max(10, Math.min(28, L / 50)), gap = Math.max(110, 7 * fs + 40);
    const X = z => z;
    const yv1 = 0, yv2 = b + gap, kS = Math.max(1.5, Math.min(3, 120 / Math.max(b, h)));
    const xs = L + 150 + 9 * fs, W = xs + b * kS + 120, H = Math.max(b + gap + h + 60, h * kS + 120);
    let s = '';
    const T = (x, y, t, o = {}) => `<text x="${x}" y="${y}" font-size="${o.fs || fs}" fill="${o.cor || 'var(--f-tx)'}" text-anchor="${o.a || 'middle'}"${o.rot ? ` transform="rotate(-90 ${x} ${y})"` : ''}>${esc(t)}</text>`;
    const bars = barrasLocais(p);
    const rr = resAtual(), trechos = rr && rr.estribos && rr.estribos.length ? rr.estribos : [{ nome: 'corrente', y1: 0, y2: L, s: p.st, phiT: p.phiT, sup: '', amarras: [], desprotegidas: [] }];
    const trSec = trechos.find(q => q.nome === 'corrente') || trechos[0];
    const vista = (y0, larg, tit, pos, dir) => {
      // y0 = face de cima na tela (lado + da direção); a coordenada da seção cresce para cima
      const Yd = c => y0 + larg - c;
      s += `<rect x="${X(0)}" y="${y0 - 18}" width="${X(emb)}" height="${larg + 36}" fill="var(--f-oc)" fill-opacity=".18" stroke="var(--f-oc)" stroke-dasharray="6 4"/>`;
      s += `<rect x="${X(0)}" y="${y0}" width="${L}" height="${larg}" fill="none" stroke="var(--f-cc)" stroke-width="1.6"/>`;
      if (p.emenda && p.emenda !== 'Nenhuma' && p.emendaCota > 0 && p.emendaCota < L)
        s += `<line x1="${X(p.emendaCota)}" y1="${y0 - 10}" x2="${X(p.emendaCota)}" y2="${y0 + larg + 10}" stroke="var(--f-m)" stroke-width="1.4" stroke-dasharray="8 3 2 3"><title>junta da emenda</title></line>` +
             T(X(p.emendaCota), y0 - 13, 'emenda', { fs: fs * 0.8, cor: 'var(--f-m)' });
      for (const c of pos) s += `<line x1="${X(3)}" y1="${Yd(c)}" x2="${X(L - 3)}" y2="${Yd(c)}" stroke="var(--f-ar)" stroke-width="${Math.max(0.8, p.phiL / 10)}"/>`;
      // estribos por trecho (zonas e corrente, do núcleo); sem resultado, o corrente no pilar todo
      for (const tr of trechos) {
        const n = Math.min(400, Math.floor((tr.y2 - tr.y1 - 5) / tr.s));
        for (let i = 0; i <= n; i++) { const z = tr.y1 + 2.5 + i * tr.s; s += `<line x1="${X(z)}" y1="${y0 + cob}" x2="${X(z)}" y2="${y0 + larg - cob}" stroke="var(--f-al)" stroke-width="${tr.nome === 'corrente' ? .5 : .9}" stroke-opacity=".75"/>`; }
        if (dir === 'x' && tr.nome !== 'corrente') s += T(X((tr.y1 + tr.y2) / 2), y0 + larg + fs * 1.25, `${tr.nome}: φ${fmtS(tr.phiT, 1)} c/${fmtS(tr.s)}${tr.sup && tr.sup !== 'Não' ? ' + ' + tr.sup.toLowerCase() : ''}`, { fs: fs * 0.75, cor: 'var(--f-al)' });
      }
      for (const nv of p.niveis) {
        const t = dir === 'x' ? nv.travX : nv.travY, xz = X(nv.cota);
        s += `<line x1="${xz}" y1="${y0 - 30}" x2="${xz}" y2="${y0 + larg + 30}" stroke="var(--f-tx2)" stroke-dasharray="8 4"/>`;
        if (t !== 'Livre') {
          const cor = t === 'Fixo' ? 'var(--f-cd)' : 'var(--f-v)';
          s += t === 'Fixo' ? `<path d="M${xz} ${y0} l-8 -14 h16 z M${xz - 11} ${y0 - 18} h22" stroke="${cor}" fill="none" stroke-width="1.8"/>`
            : `<path d="M${xz} ${y0} l-6 -3 l12 -4 l-12 -4 l12 -4 l-6 -3 M${xz - 10} ${y0 - 21} h20" stroke="${cor}" fill="none" stroke-width="1.8"/>`;
        }
      }
      for (const c of [...p.cargas, ...cargasPonte(resAtual(), null)]) {
        const e = dir === 'x' ? c.ex : c.ey, hh = dir === 'x' ? c.hx : c.hy, xz = X(c.cota), cor = c.caso === 'Q' || c.caso === 'P' ? 'var(--f-d)' : c.caso === 'G' ? 'var(--f-tx)' : 'var(--f-cd)';
        const ye = Yd(larg / 2 + e), rot = c.caso === 'G' ? 'g' : c.caso === 'Q' ? 'q' : c.caso === 'P' ? 'ponte' : 'v';
        if (Math.abs(c.n) > 1e-9) { const xa = Math.min(xz + 70, L + 90); s += `<path d="M${xa} ${ye} H${xz} m8 -4 l-8 4 l8 4" stroke="${cor}" fill="none" stroke-width="1.5"/>` + T(xa + 3, ye + fs * 0.35, `${rot} ${fmtS(c.n / F(), 2)}`, { a: 'start', fs: fs * 0.85, cor }); }
        if (Math.abs(hh) > 1e-9) { const sg = Math.sign(hh), ya = sg > 0 ? y0 + larg + 45 : y0 - 45, yb = sg > 0 ? y0 + larg : y0; s += `<path d="M${xz} ${ya} V${yb} m-4 ${sg * 8} l4 ${-sg * 8} l4 ${sg * 8}" stroke="var(--f-cd)" fill="none" stroke-width="1.5"/>` + T(xz + 5, ya + (sg > 0 ? -3 : fs * 0.8), `${rot} ${fmtS(hh / F(), 2)}`, { a: 'start', fs: fs * 0.85, cor: 'var(--f-cd)' }); }
      }
      // consolos: perfil nas faces deste plano (1/3 em x, 2/4 em y); de frente (tracejado) nas do outro plano
      const cat = (est.host && est.host.consolos) || [];
      for (const co of p.consolos || []) {
        const tp = cat.find(q => q.nome === co.tipo); if (!tp) continue;
        for (const f of String(co.faces).split(/[^1-4]+/).filter(Boolean).map(Number)) {
          const noPlano = dir === 'x' ? (f === 1 || f === 3) : (f === 2 || f === 4), zt = co.cota, zb = co.cota - tp.h, zp = co.cota - tp.h1;
          if (noPlano) {
            const sup = f === 3 || f === 4, yf = sup ? y0 : y0 + larg, sg = sup ? -1 : 1, ya = yf + sg * tp.a;
            s += `<path d="M${X(zt)} ${yf} L${X(zt)} ${ya} L${X(zp)} ${ya} L${X(zb)} ${yf} Z" fill="var(--f-oc)" fill-opacity=".25" stroke="var(--f-cc)" stroke-width="1.3"/>`;
          } else {
            const c0 = larg / 2 + (co.desl || 0) - tp.b / 2, c1 = c0 + tp.b;
            s += `<rect x="${X(zb)}" y="${Yd(Math.min(larg, c1))}" width="${X(zt) - X(zb)}" height="${(Math.min(larg, c1) - Math.max(0, c0))}" fill="none" stroke="var(--f-cc)" stroke-dasharray="4 3"/>`;
          }
        }
      }
      s += T(X(L / 2), y0 - 30, tit, { fs: fs * 1.1 });
      s += T(X(L) + 8, y0 + larg / 2 + fs * 0.35, `${fmtS(larg)}`, { a: 'start', fs: fs * 0.9, cor: 'var(--f-ct)' });
    };
    vista(yv1, b, 'VISTA 1 — plano xz (x para cima)', [...new Set(bars.map(q => +q[0].toFixed(2)))], 'x');
    vista(yv2, h, 'VISTA 2 — plano yz (y para cima)', [...new Set(bars.map(q => +q[1].toFixed(2)))], 'y');
    // cotas do comprimento e dos níveis, embaixo
    const yc = yv2 + h + 60;
    s += `<line x1="${X(0)}" y1="${yc}" x2="${X(L)}" y2="${yc}" stroke="var(--f-ct)" stroke-width=".7"/>`;
    const marcas = [0, emb, ...p.niveis.map(n => n.cota), ...(p.emenda && p.emenda !== 'Nenhuma' ? [p.emendaCota] : []), L].filter((v, i, a) => a.indexOf(v) === i).sort((a, c) => a - c);
    for (const z of marcas) s += `<line x1="${X(z)}" y1="${yc - 5}" x2="${X(z)}" y2="${yc + 5}" stroke="var(--f-ct)"/>` + T(X(z), yc + fs * 1.3, fmtS(z), { fs: fs * 0.85, cor: 'var(--f-ct)' });
    for (const nv of p.niveis) s += T(X(nv.cota) - 3, yc - 8, nv.nome, { a: 'end', fs: fs * 0.8, cor: 'var(--f-tx2)' });
    s += T(X(emb / 2), yc - 8, 'cálice', { fs: fs * 0.8, cor: 'var(--f-tx2)' });
    // seção transversal ampliada (y da seção para cima)
    const x0 = xs, y0 = 10;
    s += T(x0 + b * kS / 2, y0 + 2, 'SEÇÃO', { fs: fs * 1.1 });
    const yS = y0 + fs * 1.2;
    s += `<rect x="${x0}" y="${yS}" width="${b * kS}" height="${h * kS}" fill="var(--f-oc)" fill-opacity=".12" stroke="var(--f-cc)" stroke-width="1.6"/>`;
    const ce = (p.cobrimento + p.phiT / 20) * kS;
    s += `<rect x="${x0 + ce}" y="${yS + ce}" width="${b * kS - 2 * ce}" height="${h * kS - 2 * ce}" rx="${3 * kS}" fill="none" stroke="var(--f-al)" stroke-width="${Math.max(1, p.phiT / 10 * kS)}"/>`;
    s += amarrasSvg(trSec, x0, yS, h, kS, Math.max(1, trSec.phiT / 10 * kS));
    for (const [yb, zb] of bars) s += `<circle cx="${x0 + yb * kS}" cy="${yS + (h - zb) * kS}" r="${p.phiL / 20 * kS}" fill="var(--f-ar)"/>`;
    const cords = (resAtual() || {}).cordoalhas || [];
    for (const [yc_, zc_] of cords) s += `<circle cx="${x0 + yc_ * kS}" cy="${yS + (h - zc_) * kS}" r="${Math.max(2, (p.protPhi || 12.7) / 20 * kS)}" fill="var(--f-m)"><title>cordoalha φ${fmtS(p.protPhi || 12.7, 1)}</title></circle>`;
    if (cords.length && p.protensao === 'Cordoalhas') s += T(x0, yS + h * kS + fs * 5.4, `${cords.length} cordoalhas φ${fmtS(p.protPhi, 1)} (pré-tração)`, { a: 'start', fs: fs * 0.9, cor: 'var(--f-m)' });
    for (const [yb, zb] of trSec.desprotegidas || []) s += `<circle cx="${x0 + yb * kS}" cy="${yS + (h - zb) * kS}" r="${p.phiL / 20 * kS + 4}" fill="none" stroke="var(--f-m)" stroke-width="1.5"><title>sem proteção contra a flambagem (NBR 6118 18.2.4)</title></circle>`;
    s += T(x0 + b * kS / 2, yS + h * kS + fs * 1.3, `b = ${fmtS(b)} (x)`, { fs: fs * 0.9, cor: 'var(--f-ct)' });
    s += T(x0 + b * kS + fs, yS + h * kS / 2, `h = ${fmtS(h)} (y)`, { rot: true, fs: fs * 0.9, cor: 'var(--f-ct)' });
    s += T(x0, yS + h * kS + fs * 2.8, `${bars.length} φ${fmtS(p.phiL, 1)} · As = ${fmt(bars.length * Math.PI * p.phiL * p.phiL / 400, 2)} cm²`, { a: 'start', fs: fs * 0.9 });
    s += T(x0, yS + h * kS + fs * 4.1, `estribos φ${fmtS(p.phiT, 1)} c/${fmtS(p.st)}${trSec.sup && trSec.sup !== 'Não' ? ' + ' + trSec.sup.toLowerCase() : ''} (corrente)`, { a: 'start', fs: fs * 0.9, cor: 'var(--f-al)' });
    svg.innerHTML = s;
    const base = { x: -40, y: -60, w: W + 60, h: Math.max(H, yc + 40) + 70 };
    if (!vbFolha.base || vbFolha.base.w !== base.w || vbFolha.base.h !== base.h) Object.assign(vbFolha, base, { base });
    svg.setAttribute('viewBox', `${vbFolha.x} ${vbFolha.y} ${vbFolha.w} ${vbFolha.h}`);
    svg.setAttribute('preserveAspectRatio', 'xMidYMid meet');
  }
  // posição das barras como no núcleo (SecaoArmadaPilar.Barras), só para o desenho antes do primeiro cálculo
  // folha do template (SVG do núcleo, classes .fx): a mesma que o "Colocar no CAD" desenha
  function folhaPP1(svg, f) {
    const doc = new DOMParser().parseFromString(f.svg, 'image/svg+xml'), src = doc.documentElement;
    const vb = (src.getAttribute('viewBox') || '0 0 100 100').split(/[\s,]+/).map(Number);
    svg.classList.add('fx');
    svg.innerHTML = src.innerHTML;
    $('subFolha').textContent = '(folha PP-1)';
    const base = { x: vb[0], y: vb[1], w: vb[2], h: vb[3], pp1: true };
    if (!vbFolha.base || !vbFolha.base.pp1 || vbFolha.base.w !== base.w || vbFolha.base.h !== base.h) Object.assign(vbFolha, base, { base });
    svg.setAttribute('viewBox', `${vbFolha.x} ${vbFolha.y} ${vbFolha.w} ${vbFolha.h}`);
    svg.setAttribute('preserveAspectRatio', 'xMidYMid meet');
  }
  $('btEsq').onclick = () => { modoFolha = 'esquema'; gravarPref('folha', modoFolha); vbFolha.base = null; desenharFolha(); };
  $('btPP1').onclick = () => { modoFolha = 'pp1'; gravarPref('folha', modoFolha); vbFolha.base = null; desenharFolha(); };
  function barrasLocais(p) {
    const r = resAtual(); if (r && r.barras) return r.barras;
    const a = p.cobrimento + p.phiT / 10 + p.phiL / 20, l = [];
    for (let i = 0; i < p.nx; i++) { const y = a + (p.b - 2 * a) * i / (p.nx - 1); l.push([y, a], [y, p.h - a]); }
    for (let j = 1; j < p.ny - 1; j++) { const z = a + (p.h - 2 * a) * j / (p.ny - 1); l.push([a, z], [p.b - a, z]); }
    return l;
  }
  // zoom e arrasto do esquema
  (function () {
    const svg = $('svgFolha'); let arr = null;
    svg.addEventListener('wheel', e => {
      e.preventDefault(); const r = svg.getBoundingClientRect(), k = e.deltaY < 0 ? 1 / 1.2 : 1.2;
      const fx = (e.clientX - r.left) / r.width, fy = (e.clientY - r.top) / r.height;
      const nx = vbFolha.x + fx * vbFolha.w * (1 - k), ny = vbFolha.y + fy * vbFolha.h * (1 - k);
      Object.assign(vbFolha, { x: nx, y: ny, w: vbFolha.w * k, h: vbFolha.h * k });
      svg.setAttribute('viewBox', `${vbFolha.x} ${vbFolha.y} ${vbFolha.w} ${vbFolha.h}`);
    }, { passive: false });
    svg.addEventListener('mousedown', e => { arr = { x: e.clientX, y: e.clientY }; });
    window.addEventListener('mouseup', () => { arr = null; });
    window.addEventListener('mousemove', e => {
      if (!arr) return; const r = svg.getBoundingClientRect(), k = Math.max(vbFolha.w / r.width, vbFolha.h / r.height);
      vbFolha.x -= (e.clientX - arr.x) * k; vbFolha.y -= (e.clientY - arr.y) * k; arr = { x: e.clientX, y: e.clientY };
      svg.setAttribute('viewBox', `${vbFolha.x} ${vbFolha.y} ${vbFolha.w} ${vbFolha.h}`);
    });
    $('btEnq').onclick = () => { if (vbFolha.base) Object.assign(vbFolha, vbFolha.base); svg.setAttribute('viewBox', `${vbFolha.x} ${vbFolha.y} ${vbFolha.w} ${vbFolha.h}`); };
  })();

  // ================================================================== diagramas ao longo da altura (dois planos) e 3D
  // séries de uma combinação, ou da envoltória (máximo e mínimo das ELU em equilíbrio)
  function serie(r, k, i) { const c = r.combinacoes[i]; return c && c[k] ? c[k] : null; }
  function envoltoria(r, k) {
    const cs = r.combinacoes.filter(c => !c.els && !c.fogo && c.convergiu);
    if (!cs.length) return null;
    const n = r.x.length, mx = new Array(n).fill(-Infinity), mn = new Array(n).fill(Infinity);
    for (const c of cs) for (let j = 0; j < n; j++) { const v = c[k][j]; if (v == null) continue; if (v > mx[j]) mx[j] = v; if (v < mn[j]) mn[j] = v; }
    return { mx, mn, todas: cs.map(c => c[k]) };
  }
  let geoEsf = null;
  function desenharEsforcos() {
    const svg = $('svgEsf'), p = atual(), r = resAtual();
    const area = $('areaEsf'), W = Math.max(400, area.clientWidth), H = Math.max(200, area.clientHeight);
    svg.setAttribute('viewBox', `0 0 ${W} ${H}`);
    if (est.modo === '3d') { svg.style.display = 'none'; mostrar3D(); return; }
    svg.style.display = 'block'; if (window.PCEB3D) window.PCEB3D.ativar(false);
    if (!p || !r || !r.x) { svg.innerHTML = `<text x="${W / 2}" y="${H / 2}" fill="var(--tx3)" text-anchor="middle">${p ? (est.sit[p.id] === 'erro' ? 'Sem resultado: veja a mensagem de erro.' : 'calculando…') : ''}</text>`; geoEsf = null; return; }
    // topo mais baixo: em cima de cada modelo vai o corte com as duas visadas, e as cargas do topo não encostam no título
    const L = p.comprimento, top = 82, bot = H - 22, Y = z => bot - (z / L) * (bot - top);
    const comb = est.comb >= 0 ? r.combinacoes[est.comb] : null;
    const cols = [
      // os dois modelos lado a lado (com as visadas) e depois os esforços, x e depois y (pedido do engenheiro, 04/12)
      { t: 'Modelo xz', tipo: 'modelo', dir: 'x', w: 1.5 },
      { t: 'Modelo yz', tipo: 'modelo', dir: 'y', w: 1.5 },
      { t: `Nd (${uF()})`, k: 'n', esc: v => v / F(), cor: 'var(--f-tx)', w: 1, sep: true },
      { t: `Vd,x (${uF()})`, k: 'vx', esc: v => v / F(), cor: 'var(--f-v)', w: 1 },
      { t: `Md,y (${uM()})`, k: 'my', k1: 'my1', esc: v => v / 100 / F(), cor: 'var(--f-m)', w: 1.3 },
      { t: 'δx (mm)', k: 'dx', esc: v => v * 10, cor: 'var(--f-d)', w: 1 },
      { t: `Vd,y (${uF()})`, k: 'vy', esc: v => v / F(), cor: 'var(--f-v)', w: 1, sep: true },
      { t: `Md,x (${uM()})`, k: 'mx', k1: 'mx1', esc: v => v / 100 / F(), cor: 'var(--f-m)', w: 1.3 },
      { t: 'δy (mm)', k: 'dy', esc: v => v * 10, cor: 'var(--f-d)', w: 1 },
    ];
    const tw = cols.reduce((a, c) => a + c.w, 0), larg = (W - 60) / tw;
    let x = 50, s = '';
    // escala comum de cotas (eixo à esquerda)
    s += `<line x1="40" y1="${Y(0)}" x2="40" y2="${Y(L)}" stroke="var(--f-tx2)" stroke-width=".7"/>`;
    for (const z of [0, p.embutimento, ...p.niveis.map(n => n.cota)]) s += `<text x="36" y="${Y(z) + 3}" font-size="9" fill="var(--f-tx2)" text-anchor="end">${fmtS(z)}</text><line x1="38" x2="42" y1="${Y(z)}" y2="${Y(z)}" stroke="var(--f-tx2)"/>`;
    const xs = r.x;
    const geo = { Y, cols: [], xs, top, bot, L };
    for (const c of cols) {
      const w = c.w * larg, x0 = x, cx = x0 + w / 2;
      if (c.sep) s += `<line x1="${x0 - 3}" y1="${top - 72}" x2="${x0 - 3}" y2="${bot + 12}" stroke="var(--line2)" stroke-width="2"/>`;
      s += `<text x="${cx}" y="${c.tipo === 'modelo' ? top - 70 : top - 16}" font-size="11" font-weight="700" fill="var(--f-tx)" text-anchor="middle">${esc(c.t)}</text>`;
      if (c.tipo === 'modelo') s += visadas(c.dir, cx, top - 52, p);
      for (const nv of p.niveis) s += `<line x1="${x0 + 2}" x2="${x0 + w - 2}" y1="${Y(nv.cota)}" y2="${Y(nv.cota)}" stroke="var(--f-tx2)" stroke-opacity=".35" stroke-dasharray="4 3"/>`;
      s += `<line x1="${x0 + 2}" x2="${x0 + w - 2}" y1="${Y(p.embutimento)}" y2="${Y(p.embutimento)}" stroke="var(--f-oc)" stroke-opacity=".5"/>`;
      if (c.tipo === 'modelo') s += modelo(c, x0, w, Y, comb, r);
      else s += curva(c, x0, w, Y, xs, r, comb);
      geo.cols.push({ x0, w, c });
      x += w;
    }
    // seção crítica escolhida
    const sc = r.secoes && r.secoes[est.secSel];
    if (sc) s += `<line x1="44" x2="${W - 8}" y1="${Y(sc.cota)}" y2="${Y(sc.cota)}" stroke="var(--f-al)" stroke-dasharray="7 4"/><text x="${W - 10}" y="${Y(sc.cota) - 4}" font-size="10" fill="var(--f-al)" text-anchor="end">${esc(sc.nome)}</text>`;
    s += `<text x="10" y="${H - 6}" font-size="10" fill="var(--f-tx2)">${comb ? esc(comb.nome) + (comb.convergiu ? '' : ' — SEM EQUILÍBRIO: ' + esc(comb.falha)) : 'Envoltória das ELU em equilíbrio (máx./mín.); tracejado = 1ª ordem'}</text>`;
    s += `<line id="guia" x1="44" x2="${W - 8}" y1="-10" y2="-10" stroke="var(--ac)" stroke-opacity=".6"/>`;
    svg.innerHTML = s;
    geoEsf = geo;
  }
  function curva(c, x0, w, Y, xs, r, comb) {
    let s = '', vals = [];
    const linhas = [];
    if (comb) {
      if (!comb[c.k]) return '';
      linhas.push({ v: comb[c.k], cor: c.cor, larg: 2, fill: true });
      if (c.k1 && comb[c.k1]) linhas.push({ v: comb[c.k1], cor: c.cor, larg: 1.2, tr: true });
    } else {
      const e = envoltoria(r, c.k); if (!e) return '';
      for (const t of e.todas) linhas.push({ v: t, cor: c.cor, larg: .6, op: .25 });
      linhas.push({ v: e.mx, cor: c.cor, larg: 2, fill: true }, { v: e.mn, cor: c.cor, larg: 2, fill: true });
      if (c.k1) { const e1 = envoltoria(r, c.k1); if (e1) linhas.push({ v: e1.mx, cor: c.cor, larg: 1, tr: true }, { v: e1.mn, cor: c.cor, larg: 1, tr: true }); }
    }
    for (const l of linhas) for (const v of l.v) if (v != null && isFinite(v)) vals.push(c.esc(v));
    const m = Math.max(1e-9, ...vals.map(Math.abs)), x00 = x0 + w / 2, k = (w / 2 - 8) / m;
    s += `<line x1="${x00}" x2="${x00}" y1="${Y(xs[0])}" y2="${Y(xs[xs.length - 1])}" stroke="var(--f-tx2)" stroke-width=".8"/>`;
    for (const l of linhas) {
      const pts = l.v.map((v, j) => v == null ? null : `${(x00 + c.esc(v) * k).toFixed(1)},${Y(xs[j]).toFixed(1)}`).filter(Boolean);
      if (l.fill) s += `<polygon points="${x00},${Y(xs[0])} ${pts.join(' ')} ${x00},${Y(xs[xs.length - 1])}" fill="${l.cor}" fill-opacity=".10" stroke="none"/>`;
      s += `<polyline points="${pts.join(' ')}" fill="none" stroke="${l.cor}" stroke-width="${l.larg}"${l.tr ? ' stroke-dasharray="5 3"' : ''}${l.op ? ` stroke-opacity="${l.op}"` : ''}/>`;
    }
    // valores extremos
    const base = linhas.filter(l => l.fill);
    const marcados = new Set();
    for (const l of base) {
      let jm = -1, vm = 0;
      l.v.forEach((v, j) => { if (v != null && Math.abs(v) > Math.abs(vm)) { vm = v; jm = j; } });
      if (jm < 0 || Math.abs(c.esc(vm)) < 1e-6) continue;
      const key = jm + ':' + Math.sign(vm); if (marcados.has(key)) continue; marcados.add(key);
      const xv = x00 + c.esc(vm) * k;
      s += `<text x="${xv + (vm > 0 ? 3 : -3)}" y="${Y(xs[jm]) + (jm === 0 ? -4 : 10)}" font-size="10" fill="${c.cor}" text-anchor="${vm > 0 ? 'start' : 'end'}">${fmt(c.esc(vm), c.k === 'dx' || c.k === 'dy' ? 1 : 2)}</text>`;
    }
    return s;
  }
  // corte do pilar com as duas visadas (de onde se olha cada plano): a do plano da coluna destacada, a outra apagada
  function visadas(dir, cx, cy, p) {
    const k = 22 / Math.max(p.b, p.h), bw = p.b * k, bh = p.h * k, x0 = cx - bw / 2, y0 = cy - bh / 2;
    let s = `<rect x="${x0}" y="${y0}" width="${bw}" height="${bh}" fill="var(--f-oc)" fill-opacity=".25" stroke="var(--f-cc)"/>`;
    const seta = (ativo, x1, y1, x2, y2, rot, xt, yt, a) => {
      const cor = ativo ? 'var(--f-cd)' : 'var(--f-tx2)', op = ativo ? 1 : .45, ang = Math.atan2(y2 - y1, x2 - x1), q = 5;
      const ha = `M${x2} ${y2} l${(-q * Math.cos(ang - .45)).toFixed(1)} ${(-q * Math.sin(ang - .45)).toFixed(1)} M${x2} ${y2} l${(-q * Math.cos(ang + .45)).toFixed(1)} ${(-q * Math.sin(ang + .45)).toFixed(1)}`;
      return `<g opacity="${op}"><path d="M${x1} ${y1} L${x2} ${y2} ${ha}" stroke="${cor}" fill="none" stroke-width="${ativo ? 1.8 : 1.2}"/>` +
        `<text x="${xt}" y="${yt}" font-size="9" fill="${cor}" text-anchor="${a}"${ativo ? ' font-weight="700"' : ''}>${rot}</text></g>`;
    };
    // plano xz: olha-se ao longo de y (seta de baixo para cima); plano yz: ao longo de x (da esquerda para a direita)
    s += seta(dir === 'x', cx, y0 + bh + 13, cx, y0 + bh + 3, 'xz', cx + 5, y0 + bh + 13, 'start');
    s += seta(dir === 'y', x0 - 15, cy, x0 - 4, cy, 'yz', x0 - 16, cy - 4, 'end');
    s += `<text x="${x0 + bw + 3}" y="${y0 + bh + 1}" font-size="8" fill="var(--f-tx2)">x</text><text x="${x0 - 1}" y="${y0 - 2}" font-size="8" fill="var(--f-tx2)" text-anchor="end">y</text>`;
    return s;
  }
  // cargas da ponte rolante: as da combinação (já com o fator) ou as características (Rmáx e as duas frenagens)
  function cargasPonte(r, comb) {
    if (!r) return [];
    const l = comb ? (comb.ponte || []) : r.ponte ? [r.ponte] : [];
    return l.map(c => ({ ...c, caso: 'P', nome: 'ponte rolante' }));
  }
  function modelo(c, x0, w, Y, comb, r) {
    const p = atual(), cx = x0 + w / 2, L = p.comprimento, k = (Y(0) - Y(L)) / L;
    let s = '';
    // cálice e pilar (largura na escala das cotas, no mínimo 4 px)
    const larg = Math.max(4, (c.dir === 'x' ? p.b : p.h) * k);
    s += `<rect x="${cx - larg / 2 - 8}" y="${Y(p.embutimento)}" width="${larg + 16}" height="${Y(0) - Y(p.embutimento) + 6}" fill="var(--f-oc)" fill-opacity=".25"/>`;
    s += `<rect x="${cx - larg / 2}" y="${Y(L)}" width="${larg}" height="${Y(0) - Y(L)}" fill="var(--f-oc)" fill-opacity=".18" stroke="var(--f-oc)"/>`;
    // base
    if (p.base === 'Engaste') s += `<path d="M${cx - 16} ${Y(p.embutimento)} h32" stroke="var(--f-cd)" stroke-width="3"/>`;
    else s += `<path d="M${cx} ${Y(p.embutimento)} l-9 14 h18 z" stroke="var(--f-cd)" fill="none" stroke-width="1.5"/>` + (p.base === 'Mola' ? `<text x="${cx + 12}" y="${Y(p.embutimento) + 12}" font-size="9" fill="var(--f-v)">k</text>` : '');
    for (const nv of p.niveis) {
      const t = c.dir === 'x' ? nv.travX : nv.travY;
      if (t === 'Livre') continue;
      const xa = cx + larg / 2 + 2, y = Y(nv.cota), cor = t === 'Fixo' ? 'var(--f-cd)' : 'var(--f-v)';
      s += t === 'Fixo' ? `<path d="M${xa} ${y} l12 -6 v12 z M${xa + 15} ${y - 8} v16" stroke="${cor}" fill="none" stroke-width="1.5"/>`
        : `<path d="M${xa} ${y} l3 -5 l4 10 l4 -10 l4 10 l3 -5 M${xa + 20} ${y - 8} v16" stroke="${cor}" fill="none" stroke-width="1.5"/>`;
    }
    // cargas da combinação (ou características)
    const fat = cs => !comb ? 1 : cs === 'G' ? comb.fG : cs === 'Q' ? comb.fQ : cs === 'VentoX' ? comb.fVx : comb.fVy;
    const vert = {};
    for (const ca of [...p.cargas, ...cargasPonte(r, comb)]) {
      const f = ca.caso === 'P' ? 1 : fat(ca.caso), hh = (c.dir === 'x' ? ca.hx : ca.hy) * f, y = Y(ca.cota);
      if (Math.abs(hh) > 1e-9) { const sg = Math.sign(hh), xa = cx - sg * (larg / 2 + 34), xb = cx - sg * larg / 2; s += `<path d="M${xa} ${y} H${xb} m${-sg * 7} -4 l${sg * 7} 4 l${-sg * 7} 4" stroke="var(--f-cd)" fill="none" stroke-width="1.4"/><text x="${xa}" y="${y - 4}" font-size="9" fill="var(--f-cd)" text-anchor="${sg > 0 ? 'start' : 'end'}">${fmt(hh / F(), 2)}</text>`; }
      const nn = ca.n * f, e = c.dir === 'x' ? ca.ex : ca.ey;
      if (Math.abs(nn) > 1e-9) { const kk = ca.cota.toFixed(1) + '|' + e.toFixed(2); (vert[kk] = vert[kk] || { y, xe: cx + e * k, v: [] }).v.push(nn / F()); }
    }
    // verticais no mesmo ponto (g e q da mesma viga): uma seta só, com os valores juntos
    for (const q of Object.values(vert))
      s += `<path d="M${q.xe} ${q.y - 26} V${q.y} m-4 -7 l4 7 l4 -7" stroke="var(--f-tx)" fill="none" stroke-width="1.2"/><text x="${q.xe + 4}" y="${q.y - 18}" font-size="9" fill="var(--f-tx2)">${q.v.map(v => fmt(v, 1)).join(' + ')}</text>`;
    // deformada ampliada (combinação escolhida ou a de maior deslocamento no plano)
    let cmb = comb;
    if (!cmb) { const kk = c.dir === 'x' ? 'dx' : 'dy'; let m = -1; for (const q of r.combinacoes) if (!q.els && !q.fogo && q.convergiu) { const v = Math.abs(q[kk][q[kk].length - 1] || 0); if (v > m) { m = v; cmb = q; } } }
    if (cmb && est.mostrarDef) {
      const ee = Math.max(0, num($('escDef').value) || 10), d = cmb[c.dir === 'x' ? 'dx' : 'dy'];
      const pts = [`${cx},${Y(0)}`, `${cx},${Y(p.embutimento)}`].concat(r.x.map((z, j) => `${(cx + (d[j] || 0) * ee * k).toFixed(1)},${Y(z).toFixed(1)}`));
      s += `<polyline points="${pts.join(' ')}" fill="none" stroke="var(--f-d)" stroke-width="2"/>`;
      s += `<text x="${x0 + 3}" y="${Y(0) + 12}" font-size="9" fill="var(--f-d)">deformada ×${fmtS(ee)}</text>`;
    }
    return s;
  }
  // valores na cota do mouse
  $('svgEsf').addEventListener('mousemove', e => {
    const r = resAtual(); if (!geoEsf || !r) return;
    const svg = $('svgEsf'), rc = svg.getBoundingClientRect(), vb = svg.viewBox.baseVal, k = vb.height / rc.height;
    const y = (e.clientY - rc.top) * Math.max(vb.width / rc.width, k);
    const z = geoEsf.L * (geoEsf.bot - y) / (geoEsf.bot - geoEsf.top);
    const xs = r.x; let j = 0; for (let i = 1; i < xs.length; i++) if (Math.abs(xs[i] - z) < Math.abs(xs[j] - z)) j = i;
    if (z < xs[0] - 20 || z > xs[xs.length - 1] + 20) { $('dica').style.display = 'none'; return; }
    const comb = est.comb >= 0 ? r.combinacoes[est.comb] : null;
    let t = `cota ${fmt(xs[j], 1)} cm\n`;
    const L = (rot, k2, f, d) => {
      if (comb) return `${rot} ${fmt(f(comb[k2][j]), d)}\n`;
      const e2 = envoltoria(r, k2); return e2 ? `${rot} ${fmt(f(e2.mn[j]), d)} … ${fmt(f(e2.mx[j]), d)}\n` : '';
    };
    t += L(`Nd (${uF()})  `, 'n', v => v / F(), 2) + L(`Md,x (${uM()})`, 'mx', v => v / 100 / F(), 2) + L(`Md,y (${uM()})`, 'my', v => v / 100 / F(), 2) +
      L(`Vd,x (${uF()})`, 'vx', v => v / F(), 2) + L(`Vd,y (${uF()})`, 'vy', v => v / F(), 2) + L('δx (mm)   ', 'dx', v => v * 10, 1) + L('δy (mm)   ', 'dy', v => v * 10, 1);
    if (comb && comb.aprov[j] != null) t += `Md/MRd     ${fmt(comb.aprov[j], 2)}\n`;
    const dica = $('dica'); dica.textContent = t.trim(); dica.style.display = 'block';
    const ar = $('areaEsf').getBoundingClientRect();
    dica.style.left = Math.min(ar.width - 230, e.clientX - ar.left + 14) + 'px'; dica.style.top = Math.max(4, e.clientY - ar.top - 60) + 'px';
    const g = $('guia'); if (g) { g.setAttribute('y1', geoEsf.Y(xs[j])); g.setAttribute('y2', geoEsf.Y(xs[j])); }
  });
  $('svgEsf').addEventListener('mouseleave', () => { $('dica').style.display = 'none'; });

  function mostrar3D() {
    const p = atual(), r = resAtual();
    if (!window.PCEB3D || !p) return;
    $('dica').style.display = 'none';
    const comb = est.comb >= 0 && r ? r.combinacoes[est.comb] : null;
    const fat = cs => !comb ? 1 : cs === 'G' ? comb.fG : cs === 'Q' ? comb.fQ : cs === 'VentoX' ? comb.fVx : comb.fVy;
    let def = null;
    if (r && r.x) {
      let c = comb;
      if (!c) { let m = -1; for (const q of r.combinacoes) if (!q.els && !q.fogo && q.convergiu) { const v = Math.hypot(q.dx[q.dx.length - 1] || 0, q.dy[q.dy.length - 1] || 0); if (v > m) { m = v; c = q; } } }
      if (c) def = { x: r.x, dx: c.dx, dy: c.dy, nome: c.nome };
    }
    const cargas = [];
    for (const ca of [...p.cargas, ...cargasPonte(r, comb)]) {
      const f = ca.caso === 'P' ? 1 : fat(ca.caso); if (f === 0) continue;
      cargas.push({ cota: ca.cota, caso: ca.caso, n: ca.n * f, hx: ca.hx * f, hy: ca.hy * f, ex: ca.ex, ey: ca.ey });
    }
    const sc = r && r.secoes && r.secoes[est.secSel];
    window.PCEB3D.ativar(true);
    window.PCEB3D.mostrar({
      b: p.b, h: p.h, comp: p.comprimento, emb: p.embutimento, niveis: p.niveis, cargas, barras: barrasLocais(p), def, mostrarDef: est.mostrarDef,
      esc: Math.max(0, num($('escDef').value) || 10), secCota: sc ? sc.cota : null,
      fmtF: v => fmt(v / F(), 2) + ' ' + uF(), fmtCota: z => fmtS(z) + ' cm',
      legenda: (comb ? comb.nome : 'Cargas características (g cinza, q laranja, ponte rolante coral, vento azul)') + (def ? ` · deformada: ${def.nome}` : '') + ' · arrastar = girar, Shift = mover, roda = zoom, duplo clique = enquadrar',
    });
  }
  for (const b of document.querySelectorAll('[data-modo]')) b.onclick = () => {
    est.modo = b.dataset.modo;
    for (const o of document.querySelectorAll('[data-modo]')) o.classList.toggle('on', o === b);
    $('bt3d').style.display = est.modo === '3d' ? 'inline-flex' : 'none';
    desenharEsforcos();
  };
  for (const b of document.querySelectorAll('[data-vista]')) b.onclick = () => window.PCEB3D && window.PCEB3D.vista(b.dataset.vista);
  $('btDef').onclick = () => { est.mostrarDef = !est.mostrarDef; $('btDef').classList.toggle('on', est.mostrarDef); desenharEsforcos(); };
  $('escDef').onchange = () => desenharEsforcos();

  // ================================================================== seções críticas
  function desenharSecoes() {
    const r = resAtual(), p = atual(), el = $('secoes');
    if (!r || !r.secoes) { el.innerHTML = '<p class="nota" style="padding:8px">Sem resultado.</p>'; return; }
    el.innerHTML = r.secoes.map((s, i) => {
      const cls = s.aprov <= 1 ? 'ok' : 'nao';
      return `<div class="sec${i === est.secSel ? ' sel' : ''}" data-i="${i}"><h4><span>${esc(s.nome.toUpperCase())}</span><span>cota ${fmtS(s.cota, 1)}</span><span class="${cls}">${fmt(s.aprov, 2)}</span></h4>` +
        svgInteracao(s, p, r) + `<small>Nd = ${fF(s.nd)} · Md,x = ${fM(s.mx)} · Md,y = ${fM(s.my)}<br>${esc(s.comb)}</small></div>`;
    }).join('');
    for (const d of el.querySelectorAll('.sec')) d.onclick = () => { est.secSel = +d.dataset.i; desenharSecoes(); desenharEsforcos(); if (est.aba === 'secoes') desenharRelatorio(); };
  }
  // suplementares de um trecho (eixos do núcleo, cm na seção; y para cima)
  function amarrasSvg(tr, x0, y0, h, k, w) {
    let o = '';
    for (const a of (tr && tr.amarras) || []) {
      const pts = a.map(q => `${(x0 + q[0] * k).toFixed(2)},${(y0 + (h - q[1]) * k).toFixed(2)}`).join(' ');
      o += a.length > 2 ? `<polygon points="${pts}" fill="none" stroke="var(--f-al)" stroke-width="${w}"/>` : `<polyline points="${pts}" fill="none" stroke="var(--f-al)" stroke-width="${w}"/>`;
    }
    return o;
  }
  function svgInteracao(s, p, r) {
    const W = 270, H = 150, sx = 70, cx = 175, cy = 75;
    let o = `<svg viewBox="0 0 ${W} ${H}">`;
    // seção (à esquerda)
    const k = Math.min(55 / p.b, 110 / p.h), x0 = 35 - p.b * k / 2, y0 = cy - p.h * k / 2;
    o += `<rect x="${x0}" y="${y0}" width="${p.b * k}" height="${p.h * k}" fill="var(--f-oc)" fill-opacity=".15" stroke="var(--f-cc)"/>`;
    const tr = (r.estribos || []).find(q => s.cota >= q.y1 - 1e-6 && s.cota <= q.y2 + 1e-6);
    if (tr) o += amarrasSvg(tr, x0, y0, p.h, k, 1);
    for (const [yb, zb] of (r.barras || [])) o += `<circle cx="${x0 + yb * k}" cy="${y0 + (p.h - zb) * k}" r="${Math.max(1.2, p.phiL / 20 * k)}" fill="var(--f-ar)"/>`;
    // diagrama de interação (Mx horizontal, My vertical)
    const m = Math.max(1e-9, ...s.curva.map(q => Math.max(Math.abs(q[0]), Math.abs(q[1]))), Math.abs(s.mx), Math.abs(s.my));
    const kk = 64 / m;
    o += `<line x1="${cx - 70}" x2="${cx + 70}" y1="${cy}" y2="${cy}" stroke="var(--f-tx2)" stroke-width=".6"/><line x1="${cx}" x2="${cx}" y1="${cy - 70}" y2="${cy + 70}" stroke="var(--f-tx2)" stroke-width=".6"/>`;
    o += `<polygon points="${s.curva.map(q => `${(cx + q[0] * kk).toFixed(1)},${(cy - q[1] * kk).toFixed(1)}`).join(' ')}" fill="var(--f-cd)" fill-opacity=".12" stroke="var(--f-cd)" stroke-width="1.3"/>`;
    const px = cx + s.mx * kk, py = cy - s.my * kk, cor = s.aprov <= 1 ? 'var(--f-v)' : 'var(--f-m)';
    o += `<line x1="${cx}" y1="${cy}" x2="${px}" y2="${py}" stroke="${cor}" stroke-width="1"/><circle cx="${px}" cy="${py}" r="3.5" fill="${cor}"/>`;
    o += `<text x="${cx + 72}" y="${cy - 3}" font-size="9" fill="var(--f-tx2)" text-anchor="end">Mx</text><text x="${cx + 3}" y="${cy - 63}" font-size="9" fill="var(--f-tx2)">My</text>`;
    o += `<text x="${W - 4}" y="${H - 4}" font-size="9" fill="var(--f-tx2)" text-anchor="end">MRd = ${fmt(m / 100 / F(), 1)} ${uM()} (escala)</text>`;
    return o + '</svg>';
  }

  // ================================================================== relatório
  const ABAS = [['resumo', 'Resumo'], ['verif', 'Verificações'], ['comb', 'Combinações'], ['ordem2', '2ª ordem'], ['reacoes', 'Reações nos apoios'], ['secoes', 'Seções'], ['fases', 'Fases transitórias'], ['fogo', 'Incêndio'], ['hip', 'Hipóteses e o que falta']];
  $('abas').innerHTML = ABAS.map(([k, t]) => `<button data-aba="${k}">${t}</button>`).join('');
  for (const b of document.querySelectorAll('[data-aba]')) b.onclick = () => { est.aba = b.dataset.aba; desenharRelatorio(); };
  const sitTxt = s => s === 'ok' ? '<span class="ok">ok</span>' : s === 'nao' ? '<span class="nao">não atende</span>' : '<span class="conf">atenção</span>';
  // esquema da fase: o pilar deitado (pé à esquerda), apoios/suspensões e o diagrama de momento característico (com o coeficiente)
  function svgFase(f, p) {
    if (!f.x || !f.x.length) return '';
    const W = 900, H = 215, L = p.comprimento, k = (W - 80) / L, X = z => 40 + z * k, y0 = 50, hh = 14;
    let s = `<svg viewBox="0 0 ${W} ${H}" style="max-width:${W}px;width:100%;background:var(--bg2,transparent)">`;
    s += `<rect x="${X(0)}" y="${y0 - hh / 2}" width="${L * k}" height="${hh}" fill="var(--f-oc)" fill-opacity=".25" stroke="var(--f-cc)"/>`;
    const susp = f.nome.startsWith('Desforma') || f.nome.startsWith('Giro');
    f.apoios.forEach((z, i) => {
      const xz = X(z), giroBase = f.nome.startsWith('Giro') && i === 0;
      s += susp && !giroBase ? `<path d="M${xz} ${y0 - hh / 2} V${y0 - 40} m-5 9 l5 -9 l5 9" stroke="var(--f-cd)" fill="none" stroke-width="1.6"/>`
        : `<path d="M${xz} ${y0 + hh / 2} l-8 12 h16 z" stroke="var(--f-cd)" fill="none" stroke-width="1.5"/>`;
      if (f.reacoes && f.reacoes[i] != null) s += `<text x="${xz + 6}" y="${susp && !giroBase ? y0 - 30 : y0 + 26}" font-size="10" fill="var(--f-cd)">${fmt(f.reacoes[i] / F(), 2)} ${uF()}</text>`;
    });
    const m = Math.max(1e-9, ...f.m.map(Math.abs)), km = 50 / m, yb = y0 + 85;
    s += `<line x1="${X(0)}" x2="${X(L)}" y1="${yb}" y2="${yb}" stroke="var(--f-tx2)" stroke-width=".7"/>`;
    // positivo (tração embaixo) para baixo, como no desenho de vigas
    s += `<polygon points="${X(f.x[0])},${yb} ${f.x.map((z, j) => `${X(z).toFixed(1)},${(yb + f.m[j] * km).toFixed(1)}`).join(' ')} ${X(f.x[f.x.length - 1])},${yb}" fill="var(--f-m)" fill-opacity=".15" stroke="var(--f-m)" stroke-width="1.4"/>`;
    let jmx = 0, jmn = 0; f.m.forEach((v, j) => { if (v > f.m[jmx]) jmx = j; if (v < f.m[jmn]) jmn = j; });
    for (const j of [...new Set([jmx, jmn])]) if (Math.abs(f.m[j]) > 1e-6) s += `<text x="${X(f.x[j])}" y="${yb + f.m[j] * km + (f.m[j] > 0 ? 12 : -4)}" font-size="10" fill="var(--f-m)" text-anchor="middle">${fmt(f.m[j] / 100 / F(), 2)} ${uM()}</text>`;
    s += `<text x="${X(0)}" y="${H - 6}" font-size="10" fill="var(--f-tx2)">pé</text><text x="${X(L)}" y="${H - 6}" font-size="10" fill="var(--f-tx2)" text-anchor="end">topo</text>`;
    s += `<text x="${W / 2}" y="${H - 6}" font-size="10" fill="var(--f-tx2)" text-anchor="middle">momento característico × ${fmtS(f.coef, 2)} (${f.braco === 'y' ? 'Md,x' : 'Md,y'}; positivo traciona a face de baixo)</text>`;
    return s + '</svg>';
  }
  // seção no incêndio: mapa de temperaturas, isoterma de 500 °C e as barras com θ
  function svgFogo(I, p) {
    const W = 360, esc2 = W / Math.max(p.b, p.h), w = p.b * esc2, hh = p.h * esc2, m = 30;
    const cor = t => { const u = Math.max(0, Math.min(1, (t - 20) / 980)); const h = 240 - 240 * Math.min(1, u * 1.15); const l = u > 0.85 ? 50 - (u - 0.85) * 120 : 50; return `hsl(${h.toFixed(0)},85%,${l.toFixed(0)}%)`; };
    const X = y => m + y * esc2, Y = z => m + hh - z * esc2, cy = p.b / I.ny, cz = p.h / I.nz;
    let g = '';
    for (let j = 0; j < I.nz; j++) for (let i = 0; i < I.ny; i++) g += `<rect x="${X(i * cy).toFixed(1)}" y="${Y((j + 1) * cz).toFixed(1)}" width="${(cy * esc2 + 0.6).toFixed(1)}" height="${(cz * esc2 + 0.6).toFixed(1)}" fill="${cor(I.t[j][i])}"/>`;
    if (I.reduzida.length > 2) g += `<polygon points="${I.reduzida.map(q => X(q[0]).toFixed(1) + ',' + Y(q[1]).toFixed(1)).join(' ')}" fill="none" stroke="#fff" stroke-width="2" stroke-dasharray="6 3"/>`;
    for (const b of I.barras) g += `<circle cx="${X(b.y).toFixed(1)}" cy="${Y(b.z).toFixed(1)}" r="${Math.max(3, p.phiL / 20 * esc2).toFixed(1)}" fill="#222" stroke="#fff"/><text x="${(X(b.y) + 6).toFixed(1)}" y="${(Y(b.z) - 5).toFixed(1)}" font-size="10" fill="#fff">${fmt(b.theta, 0)}°</text>`;
    g += `<rect x="${m}" y="${m}" width="${w.toFixed(1)}" height="${hh.toFixed(1)}" fill="none" stroke="var(--fg)"/>`;
    // faces e escala
    g += [[1, m - 14, m + hh / 2], [3, m + w + 6, m + hh / 2], [2, m + w / 2, m + hh + 16], [4, m + w / 2, m - 8]].map(([f, x, y]) => `<text x="${x}" y="${y}" font-size="11" fill="var(--fg)">${f}</text>`).join('');
    const fx = { 1: [m, m, m, m + hh], 3: [m + w, m, m + w, m + hh], 2: [m, m + hh, m + w, m + hh], 4: [m, m, m + w, m] };
    for (const f of [1, 2, 3, 4]) if ((p.facesFogo || '1234').includes(String(f))) { const [a1, b1, a2, b2] = fx[f]; g += `<line x1="${a1}" y1="${b1}" x2="${a2}" y2="${b2}" stroke="#ff5a1f" stroke-width="4"/>`; }
    const esc3 = [20, 200, 400, 500, 600, 800, 1000];
    g += esc3.map((t, k) => `<rect x="${m + k * 44}" y="${m + hh + 26}" width="44" height="10" fill="${cor(t)}"/><text x="${m + k * 44}" y="${m + hh + 48}" font-size="10" fill="var(--fg)">${t}°</text>`).join('');
    return `<svg width="${w + 2 * m + 20}" height="${hh + 2 * m + 40}" style="max-width:100%">${g}</svg>`;
  }
  function conteudo(aba, r, p) {
    if (!r) return '<p>Sem resultado.</p>';
    const R = r.resumo;
    switch (aba) {
      case 'resumo': {
        const lin = (a, b) => `<tr><th>${a}</th><td class="n">${b}</td></tr>`;
        let h = `<h3>${esc(p.nome)} — situação: ${r.situacao === 'OK' ? '<span class="ok">atende</span>' : r.situacao === 'NÃO ATENDE' ? `<span class="nao">${r.naoAtendidas} verificação(ões) não atende(m)</span>` : '<span class="conf">atenção</span>'}</h3>`;
        h += `<table style="max-width:720px">` + lin('Nd máximo', fF(R.ndMax)) + lin('λx · λy', `${fmt(R.lambdaX, 0)} · ${fmt(R.lambdaY, 0)}`) + lin('Md/MRd máximo (17.2)', fmt(R.aprovMax, 2)) +
          lin('Armadura longitudinal', `${R.barras} φ${fmtS(p.phiL, 1)} = ${fmt(R.as, 2)} cm² (ρ = ${fmt(R.rho, 2)} %)`) + lin('Estribos', `φ${fmtS(p.phiT, 1)} c/${fmtS(p.st)}`) +
          lin('θ1 da imperfeição local', `1/${fmt(1 / R.theta1, 0)}`) + lin('Fluência (15.8.4)', R.fluencia ? `sim — φ = ${fmtS(p.fi)}, NSg = ${fF(R.nsg)}` : 'não') +
          lin('Combinações ELU em equilíbrio', `${R.emEquilibrio} de ${R.combinacoes}`) + lin('Limite do deslocamento do topo', fmt(R.limiteDesl * 10, 1) + ' mm') +
          lin('Volume · peso da peça', `${fmt(R.volume, 3)} m³ · ${fF(R.peso)}`) + lin('Aço (estimativa sem dobras)', `${fmt(R.acoKg, 1)} kg por peça · ${fmt(R.acoKg * p.quantidade, 1)} kg no total`) +
          lin('Tempo de cálculo', `${fmt(r.ms / 1000, 1)} s`) + '</table>';
        if (r.avisos && r.avisos.length) h += '<h3>Avisos</h3><ul>' + r.avisos.map(a => `<li>${esc(a)}</li>`).join('') + '</ul>';
        return h;
      }
      case 'verif': {
        let h = '<table><tr><th>Item</th><th>Solicitação</th><th>Valor</th><th>Limite</th><th>Situação</th><th>Referência</th><th></th></tr>', g = '';
        for (const v of r.verificacoes) {
          if (v.grupo !== g) { g = v.grupo; h += `<tr class="g"><td colspan="7">${esc(g)}</td></tr>`; }
          // botão Corrigir (D77; o da viga, D66): só nas que não atendem ou pedem conferência e têm correção automática (o núcleo diz)
          const bt = !v.corrigivel ? '' : `<button type="button" class="tb corrbt" data-corr-g="${esc(v.grupo)}" data-corr-i="${esc(v.item)}" title="Procurar uma mudança nos dados que resolva esta verificação sem piorar o pilar">Corrigir</button>`;
          h += `<tr><td>${esc(v.item)}</td><td>${esc(v.solicitacao)}</td><td class="n">${esc(v.valor)}</td><td class="n">${esc(v.limite)}</td><td>${sitTxt(v.situacao)}</td><td>${esc(v.ref)}</td><td>${bt}</td></tr>`;
        }
        return h + '</table>';
      }
      case 'comb': {
        let h = `<table><tr><th>Combinação</th><th>Equilíbrio</th><th>Md/MRd máx.</th><th>δx topo (mm)</th><th>δy topo (mm)</th><th>Md,x base 1ª · total (${uM()})</th><th>Md,y base 1ª · total (${uM()})</th></tr>`;
        r.combinacoes.forEach((c, i) => {
          const u = c.dx.length - 1;
          h += `<tr${i === est.comb ? ' style="background:var(--bg3)"' : ''}><td>${c.els || c.fogo ? '' : 'ELU · '}${esc(c.nome)}</td><td>${c.convergiu ? '<span class="ok">sim</span>' : `<span class="nao">${fmt(c.fator * 100, 0)} %</span>`}</td>` +
            `<td class="n">${c.els ? '—' : fmt(c.aprovMax, 2)}</td><td class="n">${fmt(c.dx[u] * 10, 1)}</td><td class="n">${fmt(c.dy[u] * 10, 1)}</td>` +
            `<td class="n">${fmt(c.mx1[0] / 100 / F(), 2)} · ${fmt(c.mx[0] / 100 / F(), 2)}</td><td class="n">${fmt(c.my1[0] / 100 / F(), 2)} · ${fmt(c.my[0] / 100 / F(), 2)}</td></tr>`;
        });
        return h + '</table><p>ELU: γg·g + γq·(principal) + γq·ψ0·(secundárias); g favorável (1,0) com o vento principal. ELS frequente: g + ψ1·v + ψ2·q, materiais com γ = 1. Vento nos dois sentidos de cada direção. Na base, 1ª ordem com os mesmos apoios, sem imperfeição.</p>';
      }
      case 'ordem2': {
        let h = `<p>Método geral (NBR 6118 15.8.3.2) em todas as combinações: barra em elementos com a rigidez tangente de cada seção (relação momento-curvatura com 1,10·fcd e fyd, 15.3), não linearidade geométrica P-Δ, cargas em incrementos com Newton. Imperfeição local θ1 = 1/${fmt(1 / R.theta1, 0)}: desaprumo no trecho acima do último travamento e falta de retilineidade (θ1·ℓ/2) entre travamentos, na direção e sentido mais desfavoráveis de cada combinação. ${R.fluencia ? `Fluência por 15.8.4 (φ = ${fmtS(p.fi)}, NSg = ${fF(R.nsg)}) como excentricidade inicial a mais.` : ''}</p>`;
        h += `<table><tr><th>Combinação</th><th>imperf.</th><th>ecc,x · ecc,y (cm)</th><th>Md,x base: 1ª → total</th><th>Md,y base: 1ª → total</th><th>acréscimo</th></tr>`;
        for (const c of r.combinacoes.filter(c => !c.els && !c.fogo)) {
          const a1 = Math.hypot(c.mx1[0], c.my1[0]), a = Math.hypot(c.mx[0], c.my[0]);
          h += `<tr><td>${esc(c.nome)}</td><td>${c.imp}${c.impSinal > 0 ? '+' : '−'}</td><td class="n">${fmt(c.eccX, 2)} · ${fmt(c.eccY, 2)}</td><td class="n">${fM(c.mx1[0])} → ${fM(c.mx[0])}</td><td class="n">${fM(c.my1[0])} → ${fM(c.my[0])}</td><td class="n">${a1 > 1e-6 ? fmt((a / a1 - 1) * 100, 0) + ' %' : '—'}</td></tr>`;
        }
        return h + '</table>';
      }
      case 'reacoes': {
        const cs = est.comb >= 0 ? [r.combinacoes[est.comb]] : r.combinacoes.filter(c => !c.els && !c.fogo && c.convergiu);
        const nomes = cs.length ? cs[0].reacoes.map(a => a.nome + ' · ' + fmtS(a.cota)) : [];
        let h = `<p>Forças que cada apoio faz sobre o pilar, com a 2ª ordem (o travamento precisa resistir ao valor com o sinal trocado). ${est.comb >= 0 ? 'Combinação escolhida.' : 'Máximo em módulo entre as ELU em equilíbrio.'}</p>`;
        h += `<table><tr><th>Apoio</th><th>Rx (${uF()})</th><th>Ry (${uF()})</th><th>Mx (${uM()})</th><th>My (${uM()})</th><th>Combinação de Rx · Ry</th></tr>`;
        nomes.forEach((nm, j) => {
          const mx = k => { let b = null; for (const c of cs) { const v = c.reacoes[j][k]; if (!b || Math.abs(v) > Math.abs(b.v)) b = { v, c: c.nome }; } return b; };
          const rx = mx('rx'), ry = mx('ry'), mmx = mx('mx'), mmy = mx('my');
          h += `<tr><td>${esc(nm)}</td><td class="n">${fmt(rx.v / F(), 2)}</td><td class="n">${fmt(ry.v / F(), 2)}</td><td class="n">${fmt(mmx.v / 100 / F(), 2)}</td><td class="n">${fmt(mmy.v / 100 / F(), 2)}</td><td>${esc(rx.c)} · ${esc(ry.c)}</td></tr>`;
        });
        return h + '</table>';
      }
      case 'secoes': {
        let h = `<table><tr><th>Seção</th><th>Cota</th><th>Combinação</th><th>Nd</th><th>Md,x</th><th>Md,y</th><th>Md/MRd</th></tr>`;
        r.secoes.forEach((s, i) => { h += `<tr${i === est.secSel ? ' style="background:var(--bg3)"' : ''}><td>${esc(s.nome)}</td><td class="n">${fmtS(s.cota, 1)}</td><td>${esc(s.comb)}</td><td class="n">${fF(s.nd)}</td><td class="n">${fM(s.mx)}</td><td class="n">${fM(s.my)}</td><td class="n ${s.aprov <= 1 ? 'ok' : 'nao'}">${fmt(s.aprov, 2)}</td></tr>`; });
        return h + '</table><p>Resistência à flexo-compressão oblíqua (17.2) com a parábola-retângulo de 0,85·fcd e o aço com fyd; MRd na direção do momento solicitante, no Nd da seção. Em cada seção, a combinação que mais a aproveita.</p>';
      }
      case 'fases': {
        const fs = r.fases || [];
        if (!fs.length) return '<p>Sem fases.</p>';
        return fs.map(f => {
          const v = (f.verif || []).map(q => `<tr><td>${esc(q.item)}</td><td class="n">${esc(q.valor)}</td><td class="n">${esc(q.limite)}</td><td class="${q.sit}">${q.sit === 'ok' ? 'ok' : q.sit === 'nao' ? 'não atende' : 'conferir'}</td></tr>`).join('');
          return `<h3>${esc(f.nome)}</h3><p class="nota">${esc(f.esquema)}${f.onde ? ' — ' + esc(f.onde) : ''}</p>` + svgFase(f, p) +
            `<table style="max-width:900px"><tr><th>Verificação</th><th>Valor</th><th>Limite</th><th></th></tr>${v}</table>`;
        }).join('');
      }
      case 'fogo': {
        const I = r.incendio;
        if (!I) return '<p>Sem verificação em situação de incêndio (TRRF = 0 no grupo “Incêndio” dos dados).</p>';
        const vs = r.verificacoes.filter(v => v.grupo === 'Incêndio');
        let h = `<h3>TRRF ${fmt(I.trrf, 0)} min — incêndio-padrão a ${fmt(I.thetaG, 0)} °C</h3><div style="display:flex;gap:24px;flex-wrap:wrap;align-items:flex-start">${svgFogo(I, p)}<div style="flex:1;min-width:320px">`;
        h += `<table><tr><th>Verificação</th><th>Valor</th><th>Limite</th><th></th></tr>` + vs.map(v => `<tr><td>${esc(v.item)}</td><td class="n">${esc(v.valor)}</td><td class="n">${esc(v.limite)}</td><td>${sitTxt(v.situacao)}</td></tr>`).join('') + '</table>';
        h += '<ul>' + I.memoria.map(m => `<li>${esc(m)}</li>`).join('') + (I.trf === undefined ? `<li>Método analítico (8.3) fora dos limites: ${esc(I.analiticoFora)}.</li>` : '') + '</ul>';
        h += `<table><tr><th>Barra (x · y, cm)</th><th>θ (°C)</th><th>ks,θ</th></tr>` + I.barras.map(b => `<tr><td class="n">${fmt(b.y, 1)} · ${fmt(b.z, 1)}</td><td class="n">${fmt(b.theta, 0)}</td><td class="n">${fmt(b.ks, 2)}</td></tr>`).join('') + '</table>';
        return h + `<p class="nota">Temperaturas por diferenças finitas (NBR 15200 anexos C e F: condutividade C.3, calor específico com 1,5 % de umidade, ρ = peso específico do pilar (25 kN/m³ → 2 500 kg/m³), αc = 25 W/m²°C, εres = 0,7); faces não expostas trocam calor com 20 °C. A linha branca é a isoterma de 500 °C: o concreto de fora é desprezado e o de dentro fica com fck. Barras com ks,θ de compressão (Tabela 2). As combinações de incêndio aparecem na lista de combinações e não entram na envoltória da temperatura ambiente.</p></div></div>`;
      }
      case 'hip': return `<h3>Hipóteses</h3><ul>
        <li>Pilar isolado: base no topo do cálice (engastada, rotulada ou semirrígida) e os travamentos por nível dados; as vigas articuladas que só apoiam são “livres”.</li>
        <li>x na direção de b e y na de h. Md,x = momento em torno do eixo x, Md,y = em torno do eixo y: no plano xz (o vento em x) ficam δx, Vd,x e Md,y; no plano yz, δy, Vd,y e Md,x.</li>
        <li>2ª ordem local sempre pelo método geral (15.8.3.2); ver a aba “2ª ordem”. Esbeltez λ por trecho: 2ℓ no balanço acima do último travamento, ℓ entre travamentos — usada só para λ e para a fluência.</li>
        <li>Cisalhamento pelo modelo I (17.4.2.2), estribos de 2 ramos, sem o acréscimo de Vc pela compressão (a favor da segurança).</li>
        <li>Deslocamento do topo: ELS frequente; limite H/1700 em edifício (NBR 6118 Tab. 13.3) ou H/300 em galpão (critério adotado), H = altura acima do cálice.</li>
        <li>Detalhamento: As,mín e As,máx (8 % com as emendas), φℓ, espaçamentos e estribos pela 18.4; zonas de estribos e suplementares contra a flambagem (18.2.4, leitura literal: até duas barras a 20φt de cada canto).</li>
        <li>Consolos: tipos do catálogo do ARMCONSOLOS; carga da face = verticais g e q a até 30 cm do topo com excentricidade para fora dela (a = |e| − meia dimensão); NBR 9062 7.3 com Hd do aparelho padrão da configuração.</li>
        <li>Fases transitórias: desforma (alças, coef. 1,3, fcj do saque), transporte (calços sob as alças, 1,3) e giro (pé no chão e furo ou alça de topo, 1,3) com σct ≤ fctk,inf,j, σc ≤ 0,7·fcj e ELU com γf das fases e a armadura no fcj; montagem sem as vigas pelo método geral (livre no topo, vento de montagem, combinação de construção, sem fluência). Valores de partida editáveis.</li>
        <li>Protensão: pré-tração centrada; perdas pelo cálculo da viga (9.6.3) com P0/Ac no concreto; pré-alongamento εpnd = σp∞/Ep + σc,p∞/Eci no ELU (bilinear de cálculo, acréscimo ≤ 10 ‰); P0 nas tensões das fases; no incêndio as cordoalhas ficam fora.</li>
        <li>Cálice e ligações: embutimento pela NBR 9062 com a interface do pé (NBR 9062:2017, tab. 15: lisa ou rugosa 1,5h–2,0h; chaves 1,2h–1,6h; tração: 2,0h e interface não lisa); ligação com a viga por nível (chumbador, cantoneira soldada, barra passante) com a força do travamento + as cargas horizontais da cota [conferir μ e as resistências].</li>
        <li>Emenda: uma junta, contínua depois de grauteada; na junta só as barras que a atravessam, no menor fck (pilar ou graute); ancoragem pela 9.4.2.4 (boa aderência, As,calc = As,ef); chapas soldadas: solda das barras (As·fyd), solda entre chapas por canto e escoamento da chapa, sem atrito (NBR 8800, E70) [conferir]; bainhas: atrito μ·(As·fyd + Nd,mín) ≤ 0,25·fcd·Ac [conferir]; fases por peça, e a superior escorada a 2/3 da altura até o graute curar (critério adotado).</li></ul>
        <h3>Ainda não incluídos (vêm a seguir)</h3><ul>
        <li>Peso próprio do consolo no pilar na fase final, Hd pelas cargas horizontais, torção pela excentricidade horizontal, capacidade das alças.</li>
        <li>Incêndio: método tabular geral (anexo E), revestimento no c1, armadura ativa aquecida; fadiga da ponte rolante.</li>
        <li>Protensão: arranjo de cordoalhas por linha (assimétrico, com excentricidade), isolamento, protensão com emenda.</li>
        <li>Emenda: mais de uma junta; detalhe da ligação com a viga (só indicação e nota na folha).</li>
        <li>Pórtico completo do modelo por objetos (D46: vigas com rigidez, acoplamento entre níveis, 2ª ordem global); métodos aproximados para comparação. Hoje: “molas pelo pórtico” com os outros pilares da lista (balanços ligados por vigas articuladas).</li></ul>`;
    }
    return '';
  }
  function desenharRelatorio() {
    for (const b of document.querySelectorAll('[data-aba]')) b.classList.toggle('on', b.dataset.aba === est.aba);
    $('rel').innerHTML = conteudo(est.aba, resAtual(), atual());
  }

  // ================================================================== botões
  $('btNovo').onclick = async () => {
    let p;
    try { p = (await pedir('padrao')).pilar; } catch (e) { p = JSON.parse(JSON.stringify(est.padrao || {})); }
    p.id = novoId(); p.nome = 'P' + (est.pilares.length + 1);
    est.pilares.push(p); selecionar(est.pilares.length - 1); alterado();
  };
  $('btDup').onclick = () => { const p = atual(); if (!p) return; const q = JSON.parse(JSON.stringify(p)); q.id = novoId(); q.nome = p.nome + '′'; est.pilares.push(q); selecionar(est.pilares.length - 1); alterado(); };
  $('btDel').onclick = () => { if (!atual() || !confirm(`Tirar ${atual().nome} da lista?`)) return; est.pilares.splice(est.sel, 1); selecionar(Math.min(est.sel, est.pilares.length - 1)); pedir('guardar', { pilares: est.pilares }).catch(() => { }); };
  $('btPadrao').onclick = async () => { const p = atual(); if (!p) return; try { const q = (await pedir('padrao')).pilar; q.id = p.id; q.nome = p.nome; est.pilares[est.sel] = q; desenharForm(); alterado(); } catch (e) { toast(e.message, true); } };
  $('btCalc').onclick = () => { const p = atual(); if (p) { delete est.res[p.id]; calcular(); } };
  $('btTema').onclick = () => { const r = document.documentElement; r.dataset.tema = r.dataset.tema === 'claro' ? '' : 'claro'; gravarPref('tema', r.dataset.tema); mostrar(); };
  const un = u => { est.un = u; gravarPref('un', u); $('unTf').classList.toggle('on', u === 'tf'); $('unKn').classList.toggle('on', u === 'kN'); desenharForm(); mostrar(); };
  $('unTf').onclick = () => un('tf'); $('unKn').onclick = () => un('kN');
  $('btSalvar').onclick = async () => { try { const r = await pedir('salvarProjeto', { pilares: est.pilares }); if (!r.cancelado) toast('Projeto salvo: ' + r.caminho); } catch (e) { toast(e.message, true); } };
  $('btAbrir').onclick = async () => {
    try { const r = await pedir('abrirProjeto'); if (r.cancelado) return; est.pilares = r.pilares; for (const p of est.pilares) if (!p.id) p.id = novoId(); est.res = {}; est.sit = {}; selecionar(0); pedir('guardar', { pilares: est.pilares }).catch(() => { }); }
    catch (e) { toast(e.message, true); }
  };
  $('btAplicar').onclick = async () => { try { const r = await pedir('aplicar', { pilar: atual() }); toast(r.mensagem || 'Aplicado.'); } catch (e) { toast(e.message, true); } };
  $('btExpHtml').onclick = async () => {
    const p = atual(), r = resAtual(); if (!p || !r) { toast('Calcule o pilar antes de exportar.', true); return; }
    const estilo = [...document.querySelectorAll('style')].map(s => s.textContent).join('\n');
    const svgF = $('svgFolha').outerHTML, modoAnt = est.modo;
    if (est.modo === '3d') { est.modo = 'planos'; desenharEsforcos(); }
    const svgE = $('svgEsf').outerHTML; est.modo = modoAnt; desenharEsforcos();
    const html = `<!DOCTYPE html><html lang="pt-BR" data-tema="claro"><head><meta charset="utf-8"><title>PCEB — pilar ${esc(p.nome)}</title><style>${estilo}
      body{display:block;overflow:auto;padding:16px;background:#fff} section{page-break-inside:avoid;margin-bottom:18px} svg{max-width:100%;height:auto;border:1px solid #ddd}
      #rel table{border-collapse:collapse;width:100%} #rel th,#rel td{border-bottom:1px solid #ccc;padding:3px 6px;text-align:left} #rel td.n{text-align:right;font-family:Consolas,monospace}</style></head>
      <body><h2>PCEB — análise do pilar ${esc(p.nome)} (${fmtS(p.b)} × ${fmtS(p.h)}, L = ${fmtS(p.comprimento)} cm)</h2><div id="rel">` +
      ABAS.map(([k, t]) => `<section><h2>${t}</h2>${conteudo(k, r, p)}</section>`).join('') +
      `<section><h2>Esquema de fôrma e armadura</h2>${svgF}</section><section><h2>Esforços e deformada</h2>${svgE}</section>` +
      `<section><h2>Seções críticas</h2>${$('secoes').innerHTML}</section></div></body></html>`;
    try { const res = await pedir('exportar', { nome: 'pilar_' + p.nome, formato: 'html', conteudo: html }); if (!res.cancelado) toast('Exportado: ' + res.caminho); }
    catch (e) {
      // demonstração: baixar pelo navegador
      const a = document.createElement('a'); a.href = URL.createObjectURL(new Blob([html], { type: 'text/html' })); a.download = 'pilar_' + p.nome + '.html'; a.click();
    }
  };

  // divisórias (centro e faixa inferior)
  (function () {
    let arr = null;
    $('divCentro').onmousedown = e => { arr = { t: 'c', y: e.clientY }; e.preventDefault(); };
    $('divInf').onmousedown = e => { arr = { t: 'i', y: e.clientY }; e.preventDefault(); };
    window.addEventListener('mouseup', () => { if (arr) { arr = null; desenharEsforcos(); } });
    window.addEventListener('mousemove', e => {
      if (!arr) return;
      if (arr.t === 'i') { const h = Math.max(80, Math.min(window.innerHeight - 200, window.innerHeight - e.clientY - 3)); document.body.style.setProperty('--altInf', h + 'px'); }
      else { const c = $('centro').getBoundingClientRect(), f = Math.max(0.1, Math.min(0.9, (e.clientY - c.top) / c.height)); $('centro').style.setProperty('--fFolha', f + 'fr'); $('centro').style.setProperty('--fEsf', (1 - f) + 'fr'); }
    });
  })();
  let tRes = 0; window.addEventListener('resize', () => { clearTimeout(tRes); tRes = setTimeout(desenharEsforcos, 120); });

  // ================================================================== início
  async function iniciar() {
    try {
      const r = await pedir('inicio');
      est.host = r; est.padrao = r.padrao;
      $('hdrHost').textContent = r.hospedeiro ? 'hospedeiro: ' + r.hospedeiro : '';
      const ap = $('btAplicar'); ap.textContent = r.rotuloAplicar || 'COLOCAR NO CAD'; ap.disabled = !r.podeAplicar; ap.title = r.podeAplicar ? '' : (r.motivoSemAplicar || '');
      est.pilares = (r.pilares || []).map(p => p); for (const p of est.pilares) if (!p.id) p.id = novoId();
      if (!est.pilares.length) { const p = JSON.parse(JSON.stringify(r.padrao)); p.id = novoId(); est.pilares.push(p); }
      for (const a of r.avisos || []) toast(a);
      est.res = {}; est.sit = {};
      // parâmetros da página (autoteste e capturas): ?pilar=1&modo=3d&aba=verif&comb=2&vista=xz&folha=pp1
      const Q = new URLSearchParams(location.search);
      if (Q.get('aba')) est.aba = Q.get('aba');
      if (Q.get('folha')) modoFolha = Q.get('folha');
      if (Q.get('modo') === '3d') { est.modo = '3d'; for (const o of document.querySelectorAll('[data-modo]')) o.classList.toggle('on', o.dataset.modo === '3d'); $('bt3d').style.display = 'inline-flex'; }
      selecionar(+(Q.get('pilar') || 0));
      if (Q.get('comb')) { est.comb = +Q.get('comb'); }
      if (Q.get('vista') && window.PCEB3D) setTimeout(() => window.PCEB3D.vista(Q.get('vista')), 50);
      // calcula os demais em sequência, para a lista mostrar a situação de todos
      for (let i = 0; i < est.pilares.length; i++) {
        const p = est.pilares[i]; if (est.res[p.id] || i === est.sel) continue;
        try { const rr = await pedir('calcular', { pilar: JSON.parse(JSON.stringify(p)) }); est.res[p.id] = rr.resultado; const s = rr.resultado.situacao; est.sit[p.id] = s === 'OK' ? 'ok' : s === 'NÃO ATENDE' ? 'nao' : 'conf'; }
        catch (e) { est.sit[p.id] = 'erro'; }
        desenharLista();
      }
    } catch (e) { toast(e.message, true); }
    document.documentElement.dataset.pronto = '1';
  }
  document.documentElement.dataset.tema = lerPref('tema') || '';
  $('unTf').classList.toggle('on', est.un === 'tf'); $('unKn').classList.toggle('on', est.un === 'kN');
  window.PCEB_JANELA_PILAR = { est, mostrar, selecionar, calcular };
  iniciar();
})();
