# Consolos — El Debs (2017)

- **Fonte**: EL DEBS, M.K. *Concreto pré-moldado: fundamentos e aplicações*, 2ª ed., Oficina de Textos, 2017 —
  `livros/ElDebs_2017_Concreto_PreMoldado_completo.pdf` (seção 3.5.1 nas págs. 370–378 do PDF; exemplo A.3 na pág. 1092).
- Modelo simplificado de biela e tirante (Leonhardt e Mönnig), eq. 3.18–3.25; recomendação para **0,4 ≤ a/d ≤ 1,0** (Quadro 3.2):
  - Vd = γn·(γg·Vg + γq·Vq); Hd ≥ 0,2·Vd; a = ¾ do comprimento do consolo na falta de cálculo (seção 3.4.3);
  - concreto: τwd = Vd/(b·d) < 0,2·fcd (base ACI 318);
  - tirante: As,tir = (Vd·a/(0,9d) + 1,2·Hd)/fyd, fyd ≤ 435 MPa;
  - costura (PCI): Ash ≥ 0,5·Vd·a/(0,9d·fyd), em 2/3 d a partir do tirante;
  - estribos verticais: mínimo de viga e total ≥ 0,2·As,tir;
  - tirante a até h/5 do topo; ancoragem por laço ou barra transversal soldada de mesmo diâmetro.
- **Exemplo A.3 (teste)**: C40, CA-50, pré-fabricado (γc = 1,3), consolo b = 400, h = 350, c = 300 mm, d = 300, a = 225 mm,
  Vd = 691 kN, Hd = 138,2 kN → As,tir = 17,05 cm²; Ash = 6,62 cm²; Asv = 3,41 cm² (adotado 4ø25 / 10ø10 / 6ø10).
- Diferenças da NBR 9062 (7.3): tirante (0,1 + a/d)·Fd/fyd + Hd/fyd; costura 0,4·Asv/d; biela sem limite explícito de tensão de
  referência para o consolo curto.
