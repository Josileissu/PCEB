# Folhas de templates em imagem, para tirar dúvidas com o engenheiro (pedido do usuário, 01/12/2026).
# Uso (na raiz do PCEB):  & tools\folhas\folhas.ps1 -Casos <arquivo.json> [-Saida <pasta>] [-Abrir]
# 1) roda o teste FolhasParaConferirTests com ARM_FOLHAS = casos (SVG, HTML e avisos de cada folha, sem CAD);
# 2) converte cada folha em PNG pelo Edge em modo headless (2600 px de largura);
# 3) recorta e amplia (×3) as caixas pedidas em "recortes" (precisa do Pillow no Python do usuário);
# 4) monta index.html com os recortes, as folhas (SVG, com zoom do navegador) e as legendas — -Abrir abre no navegador.
# Formato do JSON: ver o comentário de tests\DEB.Core.Tests\FolhasParaConferirTests.cs. Exemplo: tools\folhas\exemplo_viga_t.json.
param(
    [Parameter(Mandatory = $true)][string]$Casos,
    [string]$Saida = "",
    [switch]$Abrir
)
$ErrorActionPreference = 'Stop'
$raiz = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$Casos = (Resolve-Path $Casos).Path
if ($Saida -eq '') { $Saida = Join-Path ([IO.Path]::GetTempPath()) ('pceb_folhas_' + [IO.Path]::GetFileNameWithoutExtension($Casos)) }
New-Item -ItemType Directory -Force $Saida | Out-Null

$env:ARM_FOLHAS = $Casos; $env:ARM_FOLHAS_SAIDA = $Saida
try {
    $r = & "C:\Program Files\dotnet\dotnet.exe" test (Join-Path $raiz 'tests\DEB.Core.Tests') -c Release -nologo -v q --filter 'FullyQualifiedName~FolhasParaConferirTests'
    if ($LASTEXITCODE -ne 0) { $r | Select-Object -Last 30; throw 'O teste que gera as folhas falhou.' }
} finally { $env:ARM_FOLHAS = $null; $env:ARM_FOLHAS_SAIDA = $null }

$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
$json = Get-Content $Casos -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($f in $json.folhas) {
    $html = Join-Path $Saida "$($f.nome).html"
    if (-not $edge) { break }
    # Start-Process: o Edge escreve na saída de erro e, com ErrorActionPreference = Stop, o PowerShell 5.1 trataria isso como falha
    Start-Process $edge -ArgumentList '--headless=new', '--disable-gpu', '--hide-scrollbars', '--window-size=2600,2400',
        """--screenshot=$(Join-Path $Saida "$($f.nome).png")""", ("""file:///" + ($html -replace '\\', '/') + """") -Wait -WindowStyle Hidden
}

# recortes (x0, y0, x1, y1 em pixels da PNG de 2600 px)
$py = @"
import json, sys
from PIL import Image
casos, saida = sys.argv[1], sys.argv[2]
for f in json.load(open(casos, encoding='utf-8'))['folhas']:
    for rc in f.get('recortes', []):
        im = Image.open(f"{saida}/{f['nome']}.png").crop(tuple(rc['caixa']))
        im.resize((im.width * 3, im.height * 3), Image.LANCZOS).save(f"{saida}/{f['nome']}_{rc['nome']}.png")
"@
if (($json.folhas | Where-Object { $_.recortes }).Count -gt 0) {
    $tmp = Join-Path $Saida '_recortar.py'; Set-Content $tmp $py -Encoding UTF8
    & python -E -P $tmp $Casos $Saida
}

function Esc([string]$s) { [Net.WebUtility]::HtmlEncode($s) }
$sb = New-Object Text.StringBuilder
[void]$sb.Append("<!doctype html><html lang=pt-br><meta charset=utf-8><title>$(Esc $json.titulo)</title><style>body{font-family:Segoe UI,Arial;margin:24px;background:#f4f4f4;color:#222}" +
    "figure{background:#fff;border:1px solid #ccc;padding:12px;margin:0 0 16px}figcaption{font-size:15px;margin-top:8px;max-width:900px}.lado{display:flex;gap:20px;flex-wrap:wrap}" +
    ".lado img{max-width:640px}details{margin:8px 0 24px}</style><h1>$(Esc $json.titulo)</h1>")
foreach ($f in $json.folhas) {
    [void]$sb.Append("<h2>$(Esc $f.nome)</h2><p>$(Esc $f.legenda)</p><div class=lado>")
    foreach ($rc in $f.recortes) { [void]$sb.Append("<figure><img src=""$($f.nome)_$($rc.nome).png""><figcaption>$(Esc $rc.legenda)</figcaption></figure>") }
    [void]$sb.Append("</div><details><summary>folha inteira (use o zoom do navegador)</summary><iframe src=""$($f.nome).html"" style=""width:100%;height:900px;border:1px solid #ccc;background:#fff""></iframe></details>")
    $av = Join-Path $Saida "$($f.nome).txt"
    if ((Test-Path $av) -and (Get-Item $av).Length -gt 0) { [void]$sb.Append("<details><summary>avisos do template</summary><pre>$(Esc (Get-Content $av -Raw -Encoding UTF8))</pre></details>") }
}
$indice = Join-Path $Saida 'index.html'
[IO.File]::WriteAllText($indice, $sb.ToString(), [Text.UTF8Encoding]::new($false))
"Folhas em $Saida (index.html)"
if ($Abrir) { Start-Process $indice }
