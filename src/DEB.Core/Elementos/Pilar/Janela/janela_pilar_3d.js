/* =====================================================================================
   PCEB — Janela de análise de pilar · VISTA 3D (D75)
   O pilar com o cálice, os níveis e travamentos, as cargas da combinação em setas com os valores e a deformada ampliada.
   WebGL puro (z-buffer, concreto translúcido por último), câmera ortográfica que orbita. Sem cálculo de engenharia aqui:
   a página manda a geometria, as cargas e a deformada que o núcleo calculou. Eixos: X = x da janela (b), Y = y (h), Z = cota.
   ===================================================================================== */
(function () {
  'use strict';
  const $ = id => document.getElementById(id);
  const cv = $('c3gl'), tx = $('c3tx');
  const cam = { yaw: -1.05, pitch: 0.42, zoom: 1, pan: [0, 0] };
  let dados = null, gl = null, prog = null, buf = null, ativo = false, rotulos = [];

  const hex = h => [parseInt(h.slice(1, 3), 16) / 255, parseInt(h.slice(3, 5), 16) / 255, parseInt(h.slice(5, 7), 16) / 255];
  const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]], add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
  const mul = (a, k) => [a[0] * k, a[1] * k, a[2] * k], dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
  const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
  const norm = a => { const n = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / n, a[1] / n, a[2] / n]; };

  // ------------------------------------------------------------------ malhas
  function Malha() { this.t = []; this.tt = []; this.l = []; }   // opacos, translúcidos, linhas: [x,y,z, nx,ny,nz, r,g,b,a]
  Malha.prototype.tri = function (a, b, c, cor, alfa) {
    const n = norm(cross(sub(b, a), sub(c, a))), dst = alfa < 1 ? this.tt : this.t;
    for (const p of [a, b, c]) dst.push(p[0], p[1], p[2], n[0], n[1], n[2], cor[0], cor[1], cor[2], alfa);
  };
  Malha.prototype.quad = function (a, b, c, d, cor, alfa) { this.tri(a, b, c, cor, alfa); this.tri(a, c, d, cor, alfa); };
  Malha.prototype.caixa = function (x0, x1, y0, y1, z0, z1, cor, alfa = 1) {
    const P = (i, j, k) => [i ? x1 : x0, j ? y1 : y0, k ? z1 : z0];
    this.quad(P(0, 0, 0), P(0, 1, 0), P(1, 1, 0), P(1, 0, 0), cor, alfa); this.quad(P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), cor, alfa);
    this.quad(P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1), cor, alfa); this.quad(P(0, 1, 0), P(0, 1, 1), P(1, 1, 1), P(1, 1, 0), cor, alfa);
    this.quad(P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), cor, alfa); this.quad(P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1), cor, alfa);
  };
  Malha.prototype.linha = function (a, b, cor) { for (const p of [a, b]) this.l.push(p[0], p[1], p[2], 0, 0, 0, cor[0], cor[1], cor[2], 1); };
  // tubo (ou cone, r1 = 0) entre dois pontos
  Malha.prototype.tubo = function (a, b, r0, r1, cor, nSeg = 10) {
    const d = norm(sub(b, a)), aux = Math.abs(d[2]) < 0.9 ? [0, 0, 1] : [1, 0, 0];
    const u = norm(cross(d, aux)), v = cross(d, u);
    for (let i = 0; i < nSeg; i++) {
      const t0 = 2 * Math.PI * i / nSeg, t1 = 2 * Math.PI * (i + 1) / nSeg;
      const e0 = add(mul(u, Math.cos(t0)), mul(v, Math.sin(t0))), e1 = add(mul(u, Math.cos(t1)), mul(v, Math.sin(t1)));
      const a0 = add(a, mul(e0, r0)), a1 = add(a, mul(e1, r0)), b0 = add(b, mul(e0, r1)), b1 = add(b, mul(e1, r1));
      if (r1 > 0) this.quad(a0, a1, b1, b0, cor, 1); else this.tri(a0, a1, b, cor, 1);
    }
  };
  Malha.prototype.seta = function (de, ate, r, cor) {
    const L = Math.hypot(...sub(ate, de)), cab = Math.min(L * 0.35, r * 6), d = norm(sub(ate, de));
    const base = sub(ate, mul(d, cab));
    if (L - cab > 0) this.tubo(de, base, r, r, cor, 8);
    this.tubo(base, ate, r * 2.6, 0, cor, 12);
  };

  // ------------------------------------------------------------------ modelo
  function montar() {
    const d = dados, m = new Malha(), b = d.b, h = d.h, L = d.comp, emb = d.emb;
    const claro = document.documentElement.dataset.tema === 'claro';
    const cConc = claro ? hex('#8c96a3') : hex('#b9c2cc'), cCal = hex('#6b6f76'), cBarra = hex('#ff5a4f');
    const cTrav = hex('#3aa0ff'), cMola = hex('#2ecc40'), cDef = hex('#ff9f1a');
    const corCaso = { G: hex('#c9ced6'), Q: hex('#ffb020'), P: hex('#ff7a45'), VentoX: hex('#4ea1ff'), VentoY: hex('#4ea1ff'), C: hex('#ff5af0') };
    rotulos = [];
    // cálice (bloco com o furo) e terreno
    const f = 18, ex = b / 2 + f, ey = h / 2 + f;
    m.caixa(-ex - 25, ex + 25, -ey - 25, ey + 25, -30, 0, cCal, 0.5);
    m.caixa(-ex, -b / 2, -ey, ey, 0, emb, cCal, 0.35); m.caixa(b / 2, ex, -ey, ey, 0, emb, cCal, 0.35);
    m.caixa(-b / 2, b / 2, -ey, -h / 2, 0, emb, cCal, 0.35); m.caixa(-b / 2, b / 2, h / 2, ey, 0, emb, cCal, 0.35);
    // barras longitudinais (do pé ao topo, com o cobrimento)
    for (const [y, z] of d.barras) m.linha([y - b / 2, z - h / 2, 3], [y - b / 2, z - h / 2, L - 3], cBarra);
    // níveis: contorno e travamentos (bloco azul = fixo, verde = mola) do lado de fora da face
    for (const n of d.niveis) {
      const z = n.cota, c = hex('#7f8b99');
      m.linha([-b / 2 - 30, -h / 2, z], [b / 2 + 30, -h / 2, z], c); m.linha([-b / 2, -h / 2 - 30, z], [-b / 2, h / 2 + 30, z], c);
      const t = Math.min(b, h) * 0.35;
      if (n.travX !== 'Livre') m.caixa(b / 2 + 4, b / 2 + 4 + t, -t / 2, t / 2, z - t / 2, z + t / 2, n.travX === 'Fixo' ? cTrav : cMola);
      if (n.travY !== 'Livre') m.caixa(-t / 2, t / 2, h / 2 + 4, h / 2 + 4 + t, z - t / 2, z + t / 2, n.travY === 'Fixo' ? cTrav : cMola);
      rotulos.push({ p: [b / 2 + 34, -h / 2, z], t: n.nome + ' · ' + d.fmtCota(z), cor: '#9aa5b1' });
    }
    // cargas: setas com comprimento proporcional à força (a maior = 18 % da altura)
    // escalas separadas para as forças verticais e as horizontais (o vento é bem menor que N e sumiria na mesma escala)
    const nMax = Math.max(1e-9, ...d.cargas.map(c => Math.abs(c.n))), hMax = Math.max(1e-9, ...d.cargas.map(c => Math.max(Math.abs(c.hx), Math.abs(c.hy))));
    const Ls = 0.18 * L, Lh = Math.max(4 * Math.max(b, h), 0.12 * L), r = Math.max(b, h) * 0.022;
    for (const c of d.cargas) {
      const cor = corCaso[c.caso] || corCaso.C, z = c.cota;
      if (Math.abs(c.n) > 1e-9) {
        const l = Math.max(Ls * 0.25, Ls * Math.abs(c.n) / nMax), px = c.ex, py = c.ey, s = c.n > 0 ? 1 : -1;
        m.seta([px, py, z + (s > 0 ? l : 0)], [px, py, z + (s > 0 ? 0 : l)], r, cor);
        rotulos.push({ p: [px, py, z + l], t: d.fmtF(c.n), cor: '#' + cor.map(v => Math.round(v * 255).toString(16).padStart(2, '0')).join('') });
      }
      if (Math.abs(c.hx) > 1e-9) {
        const l = Math.max(Lh * 0.3, Lh * Math.abs(c.hx) / hMax), s = Math.sign(c.hx), x0 = -s * (b / 2 + l), x1 = -s * b / 2;
        m.seta([x0, 0, z], [x1, 0, z], r, cor);
        rotulos.push({ p: [x0, 0, z], t: 'Hx ' + d.fmtF(c.hx), cor: '#4ea1ff' });
      }
      if (Math.abs(c.hy) > 1e-9) {
        const l = Math.max(Lh * 0.3, Lh * Math.abs(c.hy) / hMax), s = Math.sign(c.hy), y0 = -s * (h / 2 + l), y1 = -s * h / 2;
        m.seta([0, y0, z], [0, y1, z], r, cor);
        rotulos.push({ p: [0, y0, z], t: 'Hy ' + d.fmtF(c.hy), cor: '#4ea1ff' });
      }
    }
    // deformada ampliada (eixo do pilar), a partir do topo do cálice
    if (d.def && d.mostrarDef) {
      const e = d.esc; let ant = [0, 0, 0];
      const pts = [[0, 0, 0], [0, 0, emb]].concat(d.def.x.map((z, i) => [d.def.dx[i] * e, d.def.dy[i] * e, z]));
      for (const p of pts) { if (p !== pts[0]) m.tubo(ant, p, r * 0.8, r * 0.8, cDef, 6); ant = p; }
      const t = pts[pts.length - 1];
      rotulos.push({ p: t, t: `δ ×${e}`, cor: '#ff9f1a' });
    }
    if (d.secCota != null) {
      const z = d.secCota, c = hex('#d68cff');
      m.linha([-b / 2 - 15, -h / 2 - 15, z], [b / 2 + 15, -h / 2 - 15, z], c); m.linha([b / 2 + 15, -h / 2 - 15, z], [b / 2 + 15, h / 2 + 15, z], c);
      m.linha([b / 2 + 15, h / 2 + 15, z], [-b / 2 - 15, h / 2 + 15, z], c); m.linha([-b / 2 - 15, h / 2 + 15, z], [-b / 2 - 15, -h / 2 - 15, z], c);
    }
    // concreto translúcido (por último)
    m.caixa(-b / 2, b / 2, -h / 2, h / 2, 0, L, cConc, 0.32);
    // eixos no pé
    m.linha([0, 0, 0], [Math.max(b, 60), 0, 0], hex('#ff3b30')); m.linha([0, 0, 0], [0, Math.max(h, 60), 0], hex('#2ecc40'));
    rotulos.push({ p: [Math.max(b, 60) + 6, 0, 0], t: 'x', cor: '#ff3b30' }, { p: [0, Math.max(h, 60) + 6, 0], t: 'y', cor: '#2ecc40' });
    return m;
  }

  // ------------------------------------------------------------------ WebGL
  function iniciarGl() {
    if (gl) return true;
    gl = cv.getContext('webgl', { antialias: true, alpha: false });
    if (!gl) return false;
    const vs = `attribute vec3 p; attribute vec3 n; attribute vec4 c; uniform mat4 M; uniform mat4 R; varying vec4 vc;
      void main(){ gl_Position = M*vec4(p,1.0); float l = 1.0; if (dot(n,n) > 0.0) { vec3 nn = normalize((R*vec4(n,0.0)).xyz); l = 0.42 + 0.58*abs(dot(nn, normalize(vec3(0.35,0.45,1.0)))); }
      vc = vec4(c.rgb*l, c.a); }`;
    const fs = `precision mediump float; varying vec4 vc; void main(){ gl_FragColor = vc; }`;
    const sh = (t, s) => { const o = gl.createShader(t); gl.shaderSource(o, s); gl.compileShader(o); return o; };
    prog = gl.createProgram(); gl.attachShader(prog, sh(gl.VERTEX_SHADER, vs)); gl.attachShader(prog, sh(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(prog);
    buf = gl.createBuffer();
    return true;
  }

  // câmera ortográfica: d = direção do alvo para o olho; r e u = direita e cima na tela
  function base() {
    const p = Math.max(-1.55, Math.min(1.55, cam.pitch));
    const d = [Math.cos(p) * Math.cos(cam.yaw), Math.cos(p) * Math.sin(cam.yaw), Math.sin(p)];
    const r = norm(cross([0, 0, 1], d)), u = cross(d, r);
    return { d, r, u };
  }
  function matriz(w, hh) {
    const { d, r, u } = base(), D = dados;
    const C = [0, 0, D.comp / 2], raio = Math.hypot(D.comp, Math.max(D.b, D.h) * 3) / 2 * 1.08;
    const s = cam.zoom / raio, asp = w / hh;
    const sx = asp >= 1 ? s / asp : s, sy = asp >= 1 ? s : s * asp, sz = -0.5 / raio;
    const px = cam.pan[0], py = cam.pan[1];
    // linhas da matriz (clip = M·[p,1])
    const L0 = [r[0] * sx, r[1] * sx, r[2] * sx, -dot(r, C) * sx + px];
    const L1 = [u[0] * sy, u[1] * sy, u[2] * sy, -dot(u, C) * sy + py];
    const L2 = [d[0] * sz, d[1] * sz, d[2] * sz, -dot(d, C) * sz];
    const M = [L0[0], L1[0], L2[0], 0, L0[1], L1[1], L2[1], 0, L0[2], L1[2], L2[2], 0, L0[3], L1[3], L2[3], 1];
    const R = [r[0], u[0], d[0], 0, r[1], u[1], d[1], 0, r[2], u[2], d[2], 0, 0, 0, 0, 1];
    return { M, R };
  }

  function desenhar() {
    if (!ativo || !dados) return;
    const area = cv.parentElement, w = area.clientWidth, hh = area.clientHeight, dpr = window.devicePixelRatio || 1;
    for (const c of [cv, tx]) { c.width = Math.max(1, w * dpr); c.height = Math.max(1, hh * dpr); }
    const ctx = tx.getContext('2d');
    if (!iniciarGl()) { ctx.fillStyle = '#e5484d'; ctx.font = '13px Segoe UI'; ctx.fillText('WebGL indisponível neste computador: use os dois planos.', 20, 30); return; }
    const m = montar(), { M, R } = matriz(w, hh);
    const claro = document.documentElement.dataset.tema === 'claro';
    gl.viewport(0, 0, cv.width, cv.height);
    const fundo = claro ? [1, 1, 1] : [0.12, 0.12, 0.12];
    gl.clearColor(fundo[0], fundo[1], fundo[2], 1); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.useProgram(prog);
    gl.uniformMatrix4fv(gl.getUniformLocation(prog, 'M'), false, new Float32Array(M));
    gl.uniformMatrix4fv(gl.getUniformLocation(prog, 'R'), false, new Float32Array(R));
    const ap = gl.getAttribLocation(prog, 'p'), an = gl.getAttribLocation(prog, 'n'), ac = gl.getAttribLocation(prog, 'c');
    gl.bindBuffer(gl.ARRAY_BUFFER, buf);
    const enviar = (arr, modo) => {
      if (!arr.length) return;
      gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(arr), gl.STREAM_DRAW);
      gl.enableVertexAttribArray(ap); gl.vertexAttribPointer(ap, 3, gl.FLOAT, false, 40, 0);
      gl.enableVertexAttribArray(an); gl.vertexAttribPointer(an, 3, gl.FLOAT, false, 40, 12);
      gl.enableVertexAttribArray(ac); gl.vertexAttribPointer(ac, 4, gl.FLOAT, false, 40, 24);
      gl.drawArrays(modo, 0, arr.length / 10);
    };
    gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); gl.disable(gl.BLEND); gl.depthMask(true);
    enviar(m.t, gl.TRIANGLES); enviar(m.l, gl.LINES);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    enviar(m.tt, gl.TRIANGLES);
    gl.depthMask(true);
    // rótulos (texto em 2D sobre o 3D)
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0); ctx.clearRect(0, 0, w, hh);
    ctx.font = '11px Segoe UI'; ctx.textBaseline = 'middle';
    for (const t of rotulos) {
      const p = t.p, X = M[0] * p[0] + M[4] * p[1] + M[8] * p[2] + M[12], Y = M[1] * p[0] + M[5] * p[1] + M[9] * p[2] + M[13];
      const sx = (X + 1) / 2 * w, sy = (1 - Y) / 2 * hh;
      ctx.fillStyle = claro && t.cor === '#c9ced6' ? '#555' : t.cor; ctx.fillText(t.t, sx + 4, sy);
    }
    ctx.fillStyle = claro ? '#555' : '#9aa5b1';
    ctx.fillText(dados.legenda || '', 10, hh - 12);
  }

  // ------------------------------------------------------------------ interação (arrastar = girar; Shift ou botão do meio = mover; roda = zoom)
  let arr = null;
  cv.addEventListener('mousedown', e => { arr = { x: e.clientX, y: e.clientY, mover: e.shiftKey || e.button === 1 }; e.preventDefault(); });
  window.addEventListener('mouseup', () => { arr = null; });
  window.addEventListener('mousemove', e => {
    if (!arr || !ativo) return;
    const dx = e.clientX - arr.x, dy = e.clientY - arr.y; arr.x = e.clientX; arr.y = e.clientY;
    if (arr.mover) { const w = cv.clientWidth, h = cv.clientHeight; cam.pan[0] += 2 * dx / w; cam.pan[1] -= 2 * dy / h; }
    else { cam.yaw -= dx * 0.008; cam.pitch = Math.max(-1.55, Math.min(1.55, cam.pitch + dy * 0.008)); }
    desenhar();
  });
  cv.addEventListener('wheel', e => { e.preventDefault(); cam.zoom = Math.max(0.2, Math.min(30, cam.zoom * (e.deltaY < 0 ? 1.15 : 1 / 1.15))); desenhar(); }, { passive: false });
  cv.addEventListener('dblclick', () => { cam.zoom = 1; cam.pan = [0, 0]; desenhar(); });

  const VISTAS = { iso: [-1.05, 0.42], xz: [-Math.PI / 2, 0], yz: [0, 0], topo: [-Math.PI / 2, 1.55] };
  window.PCEB3D = {
    mostrar(d) { dados = d; desenhar(); },
    ativar(on) { ativo = !!on; cv.style.display = tx.style.display = on ? 'block' : 'none'; if (on) desenhar(); },
    vista(nome) { const v = VISTAS[nome]; if (!v) return; cam.yaw = v[0]; cam.pitch = v[1]; cam.zoom = 1; cam.pan = [0, 0]; desenhar(); },
    redesenhar: desenhar,
  };
  window.addEventListener('resize', () => { if (ativo) desenhar(); });
})();
