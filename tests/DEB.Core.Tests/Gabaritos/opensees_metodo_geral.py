"""Referência independente do método geral (MetodoGeralTests): pilar em balanço no OpenSees (openseespy 3.8).

Seção 40 x 40 cm, 12 barras de 16 mm (4 por face), fck 40 MPa, gama_c 1,4, CA-50 com gama_s 1,15, Es = 210 GPa.
Concreto: Concrete01 com pico 1,10 fcd em 2 por mil e patamar até 3,5 por mil (= parábola-retângulo da NBR 6118 com n = 2),
sem tração. Aço: Steel01 elastoplástico; nas barras o concreto deslocado é descontado (Parallel com fator -1).
Barra: 40 elementos forceBeamColumn (5 pontos de Lobatto), transformação P-Delta, carga proporcional em 200 passos.
Unidades: kN e cm. Rodar: py -3.12 opensees_metodo_geral.py
"""
import openseespy.opensees as ops

FCK, GC, FYK, GS, ES = 40.0, 1.4, 500.0, 1.15, 21000.0
FC = 1.10 * FCK / GC / 10      # kN/cm²
FY = FYK / GS / 10
B = H = 40.0
BARRAS = [(-15.1, 4), (-5.03, 2), (5.03, 2), (15.1, 4)]   # (posição na altura da seção, quantidade)
AS1 = 3.141592653589793 * 1.6 ** 2 / 4


def balanco(L, P, Hz, transf="PDelta", nel=40):
    ops.wipe()
    ops.model("basic", "-ndm", 2, "-ndf", 3)
    for i in range(nel + 1):
        ops.node(i + 1, 0.0, L * i / nel)
    ops.fix(1, 1, 1, 1)
    ops.uniaxialMaterial("Concrete01", 1, -FC, -0.002, -FC, -0.0035)
    ops.uniaxialMaterial("Steel01", 2, FY, ES, 1e-9)
    ops.uniaxialMaterial("Parallel", 3, 2, 1, "-factors", 1.0, -1.0)
    ops.section("Fiber", 1)
    ops.patch("rect", 1, 160, 1, -H / 2, -B / 2, H / 2, B / 2)
    for y, n in BARRAS:
        for _ in range(n):
            ops.fiber(y, 0.0, AS1, 3)
    ops.geomTransf(transf, 1)
    ops.beamIntegration("Lobatto", 1, 1, 5)
    for i in range(nel):
        ops.element("forceBeamColumn", i + 1, i + 1, i + 2, 1, 1)
    ops.timeSeries("Linear", 1)
    ops.pattern("Plain", 1, 1)
    ops.load(nel + 1, Hz, -P, 0.0)
    ops.system("BandGeneral"); ops.numberer("RCM"); ops.constraints("Plain")
    ops.test("NormDispIncr", 1e-10, 100); ops.algorithm("Newton")
    passos = 200
    ops.integrator("LoadControl", 1.0 / passos)
    ops.analysis("Static")
    if ops.analyze(passos) != 0:
        return None
    u = ops.nodeDisp(nel + 1, 1)
    ops.reactions()
    m = ops.nodeReaction(1, 3)
    return u, abs(m)


def pilar(L, P, cargas, apoios, nel=40, transf="PDelta"):
    """Pilar com apoios: cargas = [(x, Hz)], apoios = {x: (trava_deslocamento, trava_giro)}; P no topo."""
    ops.wipe()
    ops.model("basic", "-ndm", 2, "-ndf", 3)
    for i in range(nel + 1):
        ops.node(i + 1, 0.0, L * i / nel)
    for x, (d, g) in apoios.items():
        ops.fix(round(x / L * nel) + 1, 1 if d else 0, 1 if x == 0 else 0, 1 if g else 0)
    ops.uniaxialMaterial("Concrete01", 1, -FC, -0.002, -FC, -0.0035)
    ops.uniaxialMaterial("Steel01", 2, FY, ES, 1e-9)
    ops.uniaxialMaterial("Parallel", 3, 2, 1, "-factors", 1.0, -1.0)
    ops.section("Fiber", 1)
    ops.patch("rect", 1, 160, 1, -H / 2, -B / 2, H / 2, B / 2)
    for y, n in BARRAS:
        for _ in range(n):
            ops.fiber(y, 0.0, AS1, 3)
    ops.geomTransf(transf, 1)
    ops.beamIntegration("Lobatto", 1, 1, 5)
    for i in range(nel):
        ops.element("forceBeamColumn", i + 1, i + 1, i + 2, 1, 1)
    ops.timeSeries("Linear", 1)
    ops.pattern("Plain", 1, 1)
    ops.load(nel + 1, 0.0, -P, 0.0)
    for x, h in cargas:
        ops.load(round(x / L * nel) + 1, h, 0.0, 0.0)
    ops.system("BandGeneral"); ops.numberer("RCM"); ops.constraints("Plain")
    ops.test("NormDispIncr", 1e-10, 100); ops.algorithm("Newton")
    ops.integrator("LoadControl", 1 / 200)
    ops.analysis("Static")
    if ops.analyze(200) != 0:
        return None
    ops.reactions()
    out = {"u_meio": ops.nodeDisp(nel // 2 + 1, 1), "u_topo": ops.nodeDisp(nel + 1, 1), "M_base": abs(ops.nodeReaction(1, 3)),
           "M_meio": abs(ops.eleForce(nel // 2 + 1)[2])}
    for x in apoios:
        out["R%g" % x] = ops.nodeReaction(round(x / L * nel) + 1, 1)
    return out

if __name__ == "__main__":
    # o terceiro caso perde a estabilidade (também com dispBeamColumn e 80 elementos): referência de falha
    for L, P, Hz in [(600.0, 800.0, 10.0), (1000.0, 300.0, 6.0), (1000.0, 400.0, 8.0)]:
        r = balanco(L, P, Hz)
        if r is None:
            print(f"L={L} P={P} H={Hz}: sem convergência")
        else:
            print(f"L={L:.0f} P={P:.0f} H={Hz:.0f}: topo = {r[0]:.4f} cm, M base = {r[1]:.2f} kN.cm")
    # pilares com apoios (D75, vinculações): Hz no meio ou no topo
    print("biapoiado      ", pilar(1000.0, 1500.0, [(500.0, 10.0)], {0: (1, 0), 1000: (1, 0)}))
    print("engaste-apoio  ", pilar(1200.0, 1500.0, [(600.0, 10.0)], {0: (1, 1), 1200: (1, 0)}))
    print("balanço travado", pilar(1000.0, 500.0, [(1000.0, 6.0)], {0: (1, 1), 500: (1, 0)}))
