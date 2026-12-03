/* =====================================================================================
   PCEB — Janela de análise de viga · VISTA 3D (D56)
   Monta os tubos a partir do modelo 3D que o núcleo devolve (as mesmas barras do Revit, as cordoalhas por grupo com o
   isolamento, o concreto por trecho). WebGL puro (z-buffer; concreto translúcido por último); sem WebGL, canvas 2D simples.
   Nada de cálculo de engenharia aqui: só geometria de desenho (tubos, triangulação, câmera).
   ===================================================================================== */
(function () {
  'use strict';
  const $ = id => document.getElementById(id);
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
  const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const c3 = $('c3d'), c3gl = $('c3gl');
  const cam = { yaw: -0.62, pitch: 0.42, s: 1, alvo: [0, 0, 0], Dc: 3000, orto: false, diag: 1000 };
  const vis3 = { conc: 'transl', pass: true, est: true, cord: true, def: false, corte: 100 };
  let modelo = null, malha = null, ativo = false, fundoClaro = false;

  const COR = {
    inf: ['#8a9cb8', 'longitudinal inferior'], sup: ['#ff8a1f', 'superior (porta-estribo / negativa)'], pele: ['#d9b23a', 'armadura de pele'],
    est: ['#9b5cff', 'estribos'], dente: ['#14b8a6', 'dente: tirante, suspensão, costura, grampos'], aba: ['#e879f9', 'aba / ressalto / ligação com a capa'],
    alca: ['#c084fc', 'alças de içamento'], cord: ['#1f7aff', 'cordoalha aderente'], iso: ['#8cc4ff', 'trecho isolado (mangueira)'], apo: ['#5b6270', 'aparelho de apoio']
  };
  const hex3 = h => [parseInt(h.slice(1, 3), 16) / 255, parseInt(h.slice(3, 5), 16) / 255, parseInt(h.slice(5, 7), 16) / 255];
  const v3 = {
    sub: (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]], add: (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]], mul: (a, k) => [a[0] * k, a[1] * k, a[2] * k],
    dot: (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], cross: (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]],
    norm: a => { const n = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / n, a[1] / n, a[2] / n]; }, len: a => Math.hypot(a[0], a[1], a[2])
  };
  // cantos arredondados (raio de dobra) por curva de Bézier quadrática
  function arredonda(pts, raio, nArco = 5) {
    if (pts.length < 3) return pts;
    const out = [pts[0]];
    for (let i = 1; i < pts.length - 1; i++) {
      const P = pts[i], a = v3.sub(P, pts[i - 1]), c = v3.sub(pts[i + 1], P), la = v3.len(a), lc = v3.len(c);
      if (la < 1e-6 || lc < 1e-6) continue;
      const ua = v3.mul(a, 1 / la), uc = v3.mul(c, 1 / lc), th = Math.acos(clamp(v3.dot(ua, uc), -1, 1));
      if (th < 1e-3) { out.push(P); continue; }
      const t = Math.min(raio * Math.tan(th / 2), 0.45 * la, 0.45 * lc), A = v3.sub(P, v3.mul(ua, t)), C = v3.add(P, v3.mul(uc, t));
      for (let k = 0; k <= nArco; k++) { const s = k / nArco; out.push([0, 1, 2].map(j => (1 - s) * (1 - s) * A[j] + 2 * (1 - s) * s * P[j] + s * s * C[j])); }
    }
    out.push(pts[pts.length - 1]);
    return out;
  }
  function subdivide(pts, passo) { const out = [pts[0]]; for (let i = 1; i < pts.length; i++) { const a = pts[i - 1], b = pts[i], n = Math.max(1, Math.ceil(v3.len(v3.sub(b, a)) / passo)); for (let k = 1; k <= n; k++) out.push([0, 1, 2].map(j => a[j] + (b[j] - a[j]) * k / n)); } return out; }
  function tubo(buf, pts, r, cor, lados = 8, tampas = true) {
    const n = pts.length; if (n < 2) return;
    const tg = pts.map((p, i) => v3.norm(i === 0 ? v3.sub(pts[1], p) : i === n - 1 ? v3.sub(p, pts[n - 2]) : v3.add(v3.norm(v3.sub(p, pts[i - 1])), v3.norm(v3.sub(pts[i + 1], p)))));
    let nr = Math.abs(tg[0][1]) < 0.9 ? v3.norm(v3.cross(tg[0], [0, 1, 0])) : v3.norm(v3.cross(tg[0], [1, 0, 0]));
    const aneis = [];
    for (let i = 0; i < n; i++) {
      if (i > 0) { nr = v3.norm(v3.sub(nr, v3.mul(tg[i], v3.dot(nr, tg[i])))); }
      const bn = v3.cross(tg[i], nr), anel = [];
      for (let k = 0; k < lados; k++) { const a = 2 * Math.PI * k / lados, d = v3.add(v3.mul(nr, Math.cos(a)), v3.mul(bn, Math.sin(a))); anel.push([v3.add(pts[i], v3.mul(d, r)), d]); }
      aneis.push(anel);
    }
    const V = (p, nn) => buf.push(p[0], p[1], p[2], nn[0], nn[1], nn[2], cor[0], cor[1], cor[2]);
    for (let i = 0; i < n - 1; i++) for (let k = 0; k < lados; k++) {
      const k2 = (k + 1) % lados, a = aneis[i][k], b = aneis[i][k2], c = aneis[i + 1][k], d = aneis[i + 1][k2];
      V(a[0], a[1]); V(c[0], c[1]); V(b[0], b[1]); V(b[0], b[1]); V(c[0], c[1]); V(d[0], d[1]);
    }
    if (tampas) [[0, v3.mul(tg[0], -1)], [n - 1, tg[n - 1]]].forEach(([i, nn]) => { for (let k = 0; k < lados; k++) { V(pts[i], nn); V(aneis[i][k][0], nn); V(aneis[i][(k + 1) % lados][0], nn); } });
  }
  function triangula(pol) {
    let p = pol.map((q, i) => i); const area = pol.reduce((s, q, i) => { const c = pol[(i + 1) % pol.length]; return s + q[0] * c[1] - c[0] * q[1]; }, 0); if (area < 0) p.reverse();
    const tri = [], cruz = (a, b, c) => (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
    const dentro = (P, a, b, c) => cruz(a, b, P) >= 0 && cruz(b, c, P) >= 0 && cruz(c, a, P) >= 0;
    let guarda = 0;
    while (p.length > 3 && guarda++ < 4000) {
      let achou = false;
      for (let i = 0; i < p.length; i++) {
        const ia = p[(i + p.length - 1) % p.length], ib = p[i], ic = p[(i + 1) % p.length], a = pol[ia], b = pol[ib], c = pol[ic];
        if (cruz(a, b, c) <= 1e-9) continue;
        if (p.some(j => j !== ia && j !== ib && j !== ic && dentro(pol[j], a, b, c))) continue;
        tri.push([ia, ib, ic]); p.splice(i, 1); achou = true; break;
      }
      if (!achou) break;
    }
    if (p.length === 3) tri.push([p[0], p[1], p[2]]);
    return tri;
  }

  // ---------- malha a partir do modelo do núcleo (cm: x ao longo, y para cima, z na largura)
  function montarMalha(m) {
    const L = m.L, cat = {}, buf = k => (cat[k] = cat[k] || []), aresta = [];
    const xd = m.deformada ? m.deformada.x : [], dd = m.deformada ? m.deformada.d : [];
    const dmax = Math.max(1e-6, ...dd.map(q => Math.abs(q || 0)));
    const fat = vis3.def ? 0.06 * L / dmax : 0;
    const dy = x => { if (!fat || xd.length < 2) return 0; let k = 0; while (k < xd.length - 2 && xd[k + 1] < x) k++; const t = clamp((x - xd[k]) / Math.max(1e-9, xd[k + 1] - xd[k]), 0, 1); return -((dd[k] || 0) + t * ((dd[k + 1] || 0) - (dd[k] || 0))) * fat; };
    const def = pts => fat ? subdivide(pts, Math.max(10, L / 40)).map(p => [p[0], p[1] + dy(p[0]), p[2]]) : pts;
    // barras (as mesmas do Revit)
    (m.barras || []).forEach(b => {
      let pts = b.p.map(q => [q[0], q[1], q[2]]);
      if (b.fechada && pts.length > 2) pts = pts.concat([pts[0], pts[1]]);
      const cor = hex3((COR[b.f] || COR.inf)[0]);
      const k = b.f === 'est' ? 'est' : b.f;
      tubo(buf(k), def(arredonda(pts, Math.max(2 * b.d, 1.2), 4)), Math.max(b.d / 2, 0.25), cor, b.f === 'est' ? 6 : 8);
    });
    // cordoalhas: aderente azul; trecho isolado azul claro com a mangueira translúcida
    (m.cordoalhas || []).forEach(c => {
      const y = c.y, z = c.z, r = c.d / 2, corC = hex3(COR.cord[0]), corI = hex3(COR.iso[0]);
      const a = c.ini, b = c.fim, ie = Math.min(c.isoE, (b - a) / 2), id = Math.min(c.isoD, (b - a) / 2);
      if (ie > 0) { tubo(buf('iso'), def([[a, y, z], [a + ie, y, z]]), r, corI, 10); tubo(buf('mang'), def([[a, y, z], [a + ie, y, z]]), r * 1.7, corI, 12); }
      tubo(buf('cord'), def([[a + ie, y, z], [b - id, y, z]]), r, corC, 10);
      if (id > 0) { tubo(buf('iso'), def([[b - id, y, z], [b, y, z]]), r, corI, 10); tubo(buf('mang'), def([[b - id, y, z], [b, y, z]]), r * 1.7, corI, 12); }
    });
    // concreto: trechos extrudados + tampas + arestas
    const corConc = hex3('#c3c8cf'), corCapa = hex3('#d6cfae');
    const quad = (k, a, b, c, d, cor) => { const nn = v3.norm(v3.cross(v3.sub(b, a), v3.sub(d, a))); [a, b, c, a, c, d].forEach(p => buf(k).push(p[0], p[1], p[2], nn[0], nn[1], nn[2], cor[0], cor[1], cor[2])); };
    const passo = Math.max(10, L / 30), Pd = (x, y, z) => [x, y + dy(x), z];
    let zMin = Infinity, zMax = -Infinity;
    (m.concreto || []).forEach(tr => {
      const pol = tr.pol, x0 = tr.x0, x1 = tr.x1;
      pol.forEach(q => { zMin = Math.min(zMin, q[0]); zMax = Math.max(zMax, q[0]); });
      const n = fat ? Math.max(1, Math.ceil((x1 - x0) / passo)) : 1, xs = Array.from({ length: n + 1 }, (_, k) => x0 + (x1 - x0) * k / n);
      for (let k = 0; k < n; k++) pol.forEach((a, i) => { const c = pol[(i + 1) % pol.length]; quad('conc', Pd(xs[k], a[1], a[0]), Pd(xs[k + 1], a[1], a[0]), Pd(xs[k + 1], c[1], c[0]), Pd(xs[k], c[1], c[0]), corConc); });
      pol.forEach(a => { for (let k = 0; k < n; k++) aresta.push(Pd(xs[k], a[1], a[0]), Pd(xs[k + 1], a[1], a[0])); });
      [[x0, -1], [x1, 1]].forEach(([x, sg]) => { triangula(pol).forEach(t => t.forEach(i => { const p = Pd(x, pol[i][1], pol[i][0]); buf('conc').push(p[0], p[1], p[2], sg, 0, 0, corConc[0], corConc[1], corConc[2]); })); pol.forEach((a, i) => { const c = pol[(i + 1) % pol.length]; aresta.push(Pd(x, a[1], a[0]), Pd(x, c[1], c[0])); }); });
    });
    if (!isFinite(zMin)) { zMin = -m.b / 2; zMax = m.b / 2; }
    if (m.capa > 0) {
      // capa em T/L (D63, item 11): as faces vêm do núcleo (capaZ0, capaZ1); sem elas, a largura da alma
      // D70: com a nervura (capaHl = h,laje), o contorno em T do croqui: nervura de capaNz0 a capaNz1 e a mesa por cima
      const h = m.h, hc = m.capa, za = m.capaZ0 ?? -m.b / 2, zb = m.capaZ1 ?? m.b / 2, hl = m.capaHl || 0, n0 = m.capaNz0 ?? za, n1 = m.capaNz1 ?? zb;
      const cp = hl > 0 ? [[n0, h], [n1, h], [n1, h + hl], [zb, h + hl], [zb, h + hc], [za, h + hc], [za, h + hl], [n0, h + hl]]
                        : [[za, h], [zb, h], [zb, h + hc], [za, h + hc]], n = fat ? Math.max(1, Math.ceil(L / passo)) : 1;
      for (let k = 0; k < n; k++) { const xa = L * k / n, xb = L * (k + 1) / n; cp.map((_, i) => [i, (i + 1) % cp.length]).forEach(([i, j]) => quad('capa', Pd(xa, cp[i][1], cp[i][0]), Pd(xb, cp[i][1], cp[i][0]), Pd(xb, cp[j][1], cp[j][0]), Pd(xa, cp[j][1], cp[j][0]), corCapa)); cp.forEach(q => aresta.push(Pd(xa, q[1], q[0]), Pd(xb, q[1], q[0]))); }
    }
    const corA = hex3(COR.apo[0]);
    (m.apoios || []).forEach(a => {
      const x0 = a.x - a.w / 2, x1 = a.x + a.w / 2, z0 = -m.b / 2 + 2, z1 = m.b / 2 - 2, y0 = a.y - 3 + dy(a.x), y1 = a.y + dy(a.x);
      const c8 = [[x0, y0, z0], [x1, y0, z0], [x1, y1, z0], [x0, y1, z0], [x0, y0, z1], [x1, y0, z1], [x1, y1, z1], [x0, y1, z1]];
      [[0, 1, 2, 3], [5, 4, 7, 6], [4, 0, 3, 7], [1, 5, 6, 2], [4, 5, 1, 0], [3, 2, 6, 7]].forEach(f => quad('apo', c8[f[0]], c8[f[1]], c8[f[2]], c8[f[3]], corA));
    });
    const bb = { x: [0, L], y: [-3, m.h + (m.capa || 0)], z: [Math.min(zMin, m.capa > 0 && m.capaZ0 != null ? m.capaZ0 : zMin), Math.max(zMax, m.capa > 0 && m.capaZ1 != null ? m.capaZ1 : zMax)] };
    const nTri = Object.values(cat).reduce((s, a) => s + a.length / 27, 0);
    return { cat, aresta, bb, fat, nTri, L, tem: new Set(Object.keys(cat)) };
  }

  // ---------- WebGL
  let gl = null, glp = null, glb = {};
  try { gl = c3gl.getContext('webgl', { antialias: true, alpha: false, preserveDrawingBuffer: true }) || c3gl.getContext('experimental-webgl'); } catch (e) { gl = null; }
  const usaGL = !!gl;
  if (usaGL) {
    const vs = 'attribute vec3 aP; attribute vec3 aN; attribute vec3 aC; uniform mat4 uM; varying vec3 vN; varying vec3 vC; varying float vX;' +
      'void main(){ vN = aN; vC = aC; vX = aP.x; gl_Position = uM * vec4(aP, 1.0); }';
    const fs = 'precision mediump float; uniform vec3 uL; uniform vec3 uV; uniform float uA; uniform float uCorte; uniform float uLuz; uniform vec3 uCor; uniform float uUsaCor;' +
      'varying vec3 vN; varying vec3 vC; varying float vX;' +
      'void main(){ if (vX > uCorte) discard; vec3 c = mix(vC, uCor, uUsaCor);' +
      ' if (uLuz > 0.5) { vec3 n = normalize(vN); if (dot(n, uV) < 0.0) n = -n; float d = max(dot(n, uL), 0.0); vec3 hh = normalize(uL + uV); float sp = pow(max(dot(n, hh), 0.0), 36.0);' +
      '  float amb = 0.42 + 0.12 * max(dot(n, vec3(0.0, 1.0, 0.0)), 0.0); c = c * (amb + 0.55 * d) + vec3(0.42) * sp; }' +
      ' gl_FragColor = vec4(c, uA); }';
    const sh = (t, src) => { const s = gl.createShader(t); gl.shaderSource(s, src); gl.compileShader(s); if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s)); return s; };
    try {
      glp = gl.createProgram(); gl.attachShader(glp, sh(gl.VERTEX_SHADER, vs)); gl.attachShader(glp, sh(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(glp);
      glp.u = n => gl.getUniformLocation(glp, n); glp.a = n => gl.getAttribLocation(glp, n);
      c3.style.display = 'none';
    } catch (e) { gl = null; }
  }
  if (!gl) c3gl.style.display = 'none';
  function enviarMalha(m) {
    Object.values(glb).forEach(o => gl.deleteBuffer(o.buf)); glb = {};
    Object.entries(m.cat).forEach(([k, a]) => { if (!a.length) return; const buf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(a), gl.STATIC_DRAW); glb[k] = { buf, n: a.length / 9, modo: gl.TRIANGLES }; });
    if (m.aresta.length) { const a = []; m.aresta.forEach(p => a.push(p[0], p[1], p[2], 0, 1, 0, 0, 0, 0)); const buf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(a), gl.STATIC_DRAW); glb.aresta = { buf, n: a.length / 9, modo: gl.LINES }; }
    m.cat = null; m.aresta = null;
  }
  function base3() {
    const cy = Math.cos(cam.pitch), F = [-Math.sin(cam.yaw) * cy, -Math.sin(cam.pitch), Math.cos(cam.yaw) * cy];
    let Rv = [F[2], 0, -F[0]]; const n = Math.hypot(...Rv) || 1; Rv = Rv.map(q => q / n);
    const Uv = [F[1] * Rv[2] - F[2] * Rv[1], F[2] * Rv[0] - F[0] * Rv[2], F[0] * Rv[1] - F[1] * Rv[0]];
    return { F, Rv, Uv };
  }
  const cv3 = () => gl ? c3gl : c3;
  function ajustarCanvas() {
    const el = cv3(), r = el.getBoundingClientRect(), dpr = window.devicePixelRatio || 1; if (r.width < 2) return;
    el.width = Math.round(r.width * dpr); el.height = Math.round(r.height * dpr);
    if (!gl) c3.getContext('2d').setTransform(dpr, 0, 0, dpr, 0, 0);
  }
  function enquadrar() {
    if (!malha) return; const { Rv, Uv } = base3(), r = cv3().getBoundingClientRect(); if (r.width < 2) return;
    const bb = malha.bb, c = [(bb.x[0] + bb.x[1]) / 2, (bb.y[0] + bb.y[1]) / 2, (bb.z[0] + bb.z[1]) / 2]; cam.alvo = c;
    let x0 = Infinity, x1 = -Infinity, y0 = Infinity, y1 = -Infinity;
    bb.x.forEach(x => bb.y.forEach(y => bb.z.forEach(z => { const d = [x - c[0], y - c[1], z - c[2]], px = v3.dot(d, Rv), py = v3.dot(d, Uv); x0 = Math.min(x0, px); x1 = Math.max(x1, px); y0 = Math.min(y0, py); y1 = Math.max(y1, py); })));
    cam.diag = Math.hypot(bb.x[1] - bb.x[0], bb.y[1] - bb.y[0], bb.z[1] - bb.z[0]);
    cam.Dc = (cam.orto ? 1e4 : 7) * cam.diag;
    cam.s = 0.86 * Math.min(r.width / Math.max(x1 - x0, 1), r.height / Math.max(y1 - y0, 1));
    if (cam.fixo) { if (isFinite(cam.fixo.frac)) cam.alvo = [bb.x[1] * cam.fixo.frac, (bb.y[0] + bb.y[1]) / 2, 0]; if (cam.fixo.z > 0) cam.s *= cam.fixo.z; }
    desenhar();
  }
  const fundo = () => fundoClaro ? [1, 1, 1] : [0.12, 0.12, 0.125];
  function desenharGL() {
    if (!ativo || !malha) return;
    const el = c3gl, W = el.width, H = el.height, dpr = window.devicePixelRatio || 1, Wc = W / dpr, Hc = H / dpr;
    const { F, Rv, Uv } = base3(), A = cam.alvo, s = cam.s, Dc = cam.Dc, Zr = 1.6 * (cam.diag || 1000);
    const a = 2 * s / Wc, bq = 2 * s / Hc, RA = v3.dot(Rv, A), UA = v3.dot(Uv, A), FA = v3.dot(F, A);
    const M = new Float32Array([a * Rv[0], bq * Uv[0], F[0] / Zr, F[0] / Dc, a * Rv[1], bq * Uv[1], F[1] / Zr, F[1] / Dc, a * Rv[2], bq * Uv[2], F[2] / Zr, F[2] / Dc, -a * RA, -bq * UA, -FA / Zr, 1 - FA / Dc]);
    const bg = fundo();
    gl.viewport(0, 0, W, H); gl.clearColor(bg[0], bg[1], bg[2], 1); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.useProgram(glp); gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL);
    gl.uniformMatrix4fv(glp.u('uM'), false, M);
    gl.uniform3fv(glp.u('uL'), v3.norm(v3.add(v3.add(v3.mul(F, -0.8), v3.mul(Uv, 0.6)), v3.mul(Rv, -0.3)))); gl.uniform3fv(glp.u('uV'), v3.mul(F, -1));
    gl.uniform1f(glp.u('uCorte'), vis3.corte >= 100 ? 1e9 : malha.L * vis3.corte / 100);
    const aP = glp.a('aP'), aN = glp.a('aN'), aC = glp.a('aC');
    const desenha = (k, alfa, luz, cor) => {
      const o = glb[k]; if (!o) return;
      gl.bindBuffer(gl.ARRAY_BUFFER, o.buf);
      gl.enableVertexAttribArray(aP); gl.vertexAttribPointer(aP, 3, gl.FLOAT, false, 36, 0);
      if (aN >= 0) { gl.enableVertexAttribArray(aN); gl.vertexAttribPointer(aN, 3, gl.FLOAT, false, 36, 12); }
      gl.enableVertexAttribArray(aC); gl.vertexAttribPointer(aC, 3, gl.FLOAT, false, 36, 24);
      gl.uniform1f(glp.u('uA'), alfa); gl.uniform1f(glp.u('uLuz'), luz ? 1 : 0);
      gl.uniform1f(glp.u('uUsaCor'), cor ? 1 : 0); gl.uniform3fv(glp.u('uCor'), cor || [0, 0, 0]);
      gl.drawArrays(o.modo, 0, o.n);
    };
    gl.disable(gl.BLEND); gl.depthMask(true);
    if (vis3.pass) ['inf', 'sup', 'pele', 'dente', 'aba', 'alca'].forEach(k => desenha(k, 1, true));
    if (vis3.est) desenha('est', 1, true);
    if (vis3.cord) { desenha('cord', 1, true); desenha('iso', 1, true); }
    desenha('apo', 1, true);
    if (vis3.conc === 'solido') { desenha('conc', 1, true); desenha('capa', 1, true); }
    if (vis3.conc !== 'oculto') desenha('aresta', 1, false, fundoClaro ? [0.15, 0.15, 0.17] : [0.85, 0.86, 0.88]);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    if (vis3.cord) desenha('mang', 0.38, true);
    if (vis3.conc === 'transl') { desenha('conc', fundoClaro ? 0.2 : 0.13, true); desenha('capa', 0.12, true); }
    gl.depthMask(true); gl.disable(gl.BLEND);
    eixos(Rv, Uv);
  }
  function eixos(Rv, Uv) {
    const ov = $('eix3'); if (!ov) return;
    const ax = [[[1, 0, 0], 'x', '#e5484d'], [[0, 1, 0], 'y', '#2fb36d'], [[0, 0, 1], 'z', '#4ea1ff']];
    ov.innerHTML = '<svg width="70" height="70" viewBox="-35 -35 70 70">' + ax.map(([d, t, c]) => { const px = v3.dot(d, Rv) * 24, py = -v3.dot(d, Uv) * 24; return `<line x1="0" y1="0" x2="${px}" y2="${py}" stroke="${c}" stroke-width="2"/><text x="${px * 1.3 - 3}" y="${py * 1.3 + 4}" fill="${c}" font-size="11">${t}</text>`; }).join('') + '</svg>';
  }
  function desenharCanvas() {
    if (!ativo || !modelo) return;
    const g = c3.getContext('2d'), r = c3.getBoundingClientRect(), W = r.width, H = r.height;
    g.fillStyle = fundoClaro ? '#fff' : '#1f1f1f'; g.fillRect(0, 0, W, H);
    const { F, Rv, Uv } = base3(), A = cam.alvo;
    const pr = p => { const d = v3.sub(p, A), z = v3.dot(d, F), k = cam.s * cam.Dc / Math.max(cam.Dc * 0.05, cam.Dc + z); return [W / 2 + v3.dot(d, Rv) * k, H / 2 - v3.dot(d, Uv) * k]; };
    g.lineWidth = 1;
    (modelo.barras || []).forEach(b => { if ((b.f === 'est' && !vis3.est) || (b.f !== 'est' && !vis3.pass)) return; g.strokeStyle = (COR[b.f] || COR.inf)[0]; g.beginPath(); b.p.forEach((q, i) => { const s = pr(q); i ? g.lineTo(s[0], s[1]) : g.moveTo(s[0], s[1]); }); if (b.fechada) g.closePath(); g.stroke(); });
    if (vis3.cord) (modelo.cordoalhas || []).forEach(c => { g.strokeStyle = COR.cord[0]; g.lineWidth = 2; g.beginPath(); const a = pr([c.ini, c.y, c.z]), b = pr([c.fim, c.y, c.z]); g.moveTo(a[0], a[1]); g.lineTo(b[0], b[1]); g.stroke(); });
    g.fillStyle = fundoClaro ? '#333' : '#ccc'; g.font = '11px Segoe UI, Arial'; g.fillText('modo simplificado (sem WebGL)', 12, 20);
  }
  function desenhar() { if (gl) desenharGL(); else desenharCanvas(); }
  function legenda() {
    const el = $('leg3d'); if (!el) return;
    if (!malha && !modelo) { el.hidden = true; return; }
    const tem = malha ? malha.tem : new Set();
    const itens = Object.entries(COR).filter(([k]) => tem.has(k)).map(([, [c, t]]) => `<div><i style="background:${c}"></i>${esc(t)}</div>`);
    el.hidden = !itens.length;
    el.innerHTML = itens.join('') + (malha && malha.fat ? `<div><small>deformada t∞ exagerada ${Math.round(malha.fat)}×</small></div>` : '');
  }
  function atualizar(refazerVista) {
    if (!modelo) return;
    try {
      if (gl) { const t0 = performance.now(); malha = montarMalha(modelo); const ms = performance.now() - t0, nTri = malha.nTri; enviarMalha(malha); malha.tem = malha.tem || new Set(); $('coord').textContent = `3D: ${Math.round(nTri / 100) / 10} mil triângulos · ${Math.round(ms)} ms`; }
      else { malha = { bb: { x: [0, modelo.L], y: [-3, modelo.h], z: [-modelo.b / 2, modelo.b / 2] }, L: modelo.L, tem: new Set() }; }
    } catch (e) { malha = null; if (window.PCEB && PCEB.toast) PCEB.toast('Falha ao montar o 3D: ' + e.message, true); return; }
    legenda();
    if (ativo) { ajustarCanvas(); if (refazerVista) enquadrar(); else desenhar(); }
  }
  const VISTAS = { iso: [-0.62, 0.42], frente: [0, 0], topo: [0, Math.PI / 2 - 0.0015], lateral: [-Math.PI / 2, 0.02] };
  function vista(nome) { const v = VISTAS[nome] || VISTAS.iso; cam.yaw = v[0]; cam.pitch = v[1]; cam.orto = nome !== 'iso'; enquadrar(); }

  document.querySelectorAll('[data-vista]').forEach(b => { b.onclick = () => vista(b.dataset.vista); });
  document.querySelectorAll('[data-c3]').forEach(c => { c.checked = vis3[c.dataset.c3]; c.onchange = () => { vis3[c.dataset.c3] = c.checked; if (c.dataset.c3 === 'def') atualizar(false); else desenhar(); }; });
  $('selConc').onchange = e => { vis3.conc = e.target.value; desenhar(); };
  $('rngCorte').oninput = e => { vis3.corte = +e.target.value; $('lblCorte').textContent = vis3.corte >= 100 ? 'sem corte' : `corte em ${Math.round(malha ? malha.L * vis3.corte / 100 : 0)} cm`; desenhar(); };
  let o3 = null;
  [c3, c3gl].forEach(el => {
    el.addEventListener('contextmenu', e => e.preventDefault());
    el.addEventListener('pointerdown', e => { cam.fixo = null; if (cam.orto && !(e.button === 2 || e.shiftKey)) { cam.orto = false; cam.Dc /= 1e4 / 7; } o3 = { x: e.clientX, y: e.clientY, pan: e.button === 2 || e.shiftKey, yaw: cam.yaw, pitch: cam.pitch, alvo: [...cam.alvo] }; el.setPointerCapture(e.pointerId); el.style.cursor = 'grabbing'; });
    el.addEventListener('pointermove', e => {
      if (!o3) return; const dx = e.clientX - o3.x, dy = e.clientY - o3.y;
      if (o3.pan) { const { Rv, Uv } = base3(); cam.alvo = o3.alvo.map((a, i) => a - Rv[i] * dx / cam.s + Uv[i] * dy / cam.s); }
      else { cam.yaw = o3.yaw - dx * 0.008; cam.pitch = clamp(o3.pitch + dy * 0.008, -Math.PI / 2 + 0.0015, Math.PI / 2 - 0.0015); }
      if (!o3.raf) { o3.raf = true; requestAnimationFrame(() => { if (o3) o3.raf = false; desenhar(); }); }
    });
    const fim = () => { o3 = null; el.style.cursor = ''; };
    el.addEventListener('pointerup', fim); el.addEventListener('pointercancel', fim);
    el.addEventListener('wheel', e => {
      e.preventDefault();
      const r = el.getBoundingClientRect(), f = e.deltaY > 0 ? 1 / 1.15 : 1.15, { Rv, Uv } = base3(), mx = e.clientX - r.left - r.width / 2, my = e.clientY - r.top - r.height / 2;
      cam.alvo = cam.alvo.map((a, i) => a + (Rv[i] * mx - Uv[i] * my) / cam.s * (1 - 1 / f)); cam.s *= f; desenhar();
    }, { passive: false });
    el.addEventListener('dblclick', enquadrar);
    new ResizeObserver(() => { if (ativo) { ajustarCanvas(); desenhar(); } }).observe(el);
  });

  window.PCEB3D = {
    /** modelo 3D do núcleo (resultado.modelo3d) */
    definir(m) { modelo = m; atualizar(ativo); },
    mostrar(on) { ativo = !!on; if (ativo) { ajustarCanvas(); if (!malha) atualizar(true); else enquadrar(); } },
    fundo(claro) { fundoClaro = !!claro; desenhar(); },
    redimensionar() { if (ativo) { ajustarCanvas(); enquadrar(); } },
    vista, enquadrar,
    /** para as capturas de teste: aproximação fixa (zoom e fração do comprimento) e opções de visualização */
    teste(o) { if (o.def !== undefined) vis3.def = !!o.def; if (o.conc) vis3.conc = o.conc; if (o.corte) vis3.corte = o.corte; if (o.zoom || o.foco !== undefined) cam.fixo = { z: o.zoom, frac: o.foco }; if (o.yaw !== undefined) { cam.yaw = o.yaw; cam.pitch = o.pitch ?? cam.pitch; } document.querySelectorAll('[data-c3]').forEach(c => { c.checked = vis3[c.dataset.c3]; }); $('selConc').value = vis3.conc; atualizar(true); }
  };
})();
