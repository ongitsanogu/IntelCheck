param([Parameter(Mandatory=$true)] [string] $Destination)
$ErrorActionPreference = 'Stop'
# Produce a self-contained, publishable notice from the same text embedded in the Windows app.
$notice = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Privacy.txt') -Encoding UTF8
$sections = [System.Collections.Generic.List[string]]::new()
$contents = [System.Collections.Generic.List[string]]::new()
foreach ($line in ($notice | Select-Object -Skip 2)) {
    if (!$line.Trim()) { continue }
    $content = [System.Net.WebUtility]::HtmlEncode($line)
    if ($line -cmatch '^[A-Z -]+$') {
        $slug = $line.ToLowerInvariant().Replace(' ','-')
        $title = $line.Substring(0,1) + $line.Substring(1).ToLowerInvariant()
        $contents.Add("<a href='#$slug'>$title</a>")
        $sections.Add("<h2 id='$slug'>$title</h2>")
    } else {
        $content = [regex]::Replace($content,'https://[a-zA-Z0-9_./-]+[a-zA-Z0-9_/]', '<a href="$0" rel="noreferrer">$0</a>')
        $sections.Add("<p>$content</p>")
    }
}
$version = [System.Net.WebUtility]::HtmlEncode($notice[1])
$html = @"
<!doctype html>
<html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="referrer" content="no-referrer">
<title>Privacy notice | IntelCheck</title>
<style>
:root{color-scheme:dark;--bg:#090b0d;--ink:#f4f6f7;--body:#c9cdd2;--line:#30353a;--link:#9fdfcc}
*{box-sizing:border-box}
body{margin:0 auto;padding:3rem 6vw 6rem;max-width:76rem;color:var(--ink);background:var(--bg);font:1.04rem/1.65 'Segoe UI',system-ui,sans-serif}
header{border-bottom:1px solid var(--line);margin-bottom:2.4rem;padding-bottom:1.7rem}
strong{font-size:1.17rem;letter-spacing:.02em;color:var(--link)}
h1{font-size:clamp(2.4rem,6vw,4.2rem);line-height:1.15;letter-spacing:-.04em;margin:1.6rem 0 .4rem}
h2{font-size:1.45rem;font-weight:600;line-height:1.3;margin:2.5rem 0 .6rem;padding-top:1.2rem;border-top:1px solid var(--line);scroll-margin-top:.5rem}
p{margin:0 0 1rem;color:var(--body);overflow-wrap:anywhere}
main{display:grid;grid-template-columns:14rem minmax(0,1fr);gap:3rem}
a{color:var(--link);text-underline-offset:.2rem}a:focus-visible{outline:2px solid currentColor;outline-offset:3px}
nav{display:flex;flex-direction:column;gap:.8rem;align-self:start;position:sticky;top:2rem;font-size:.95rem}
nav a{text-decoration:none}nav a:hover{text-decoration:underline}
@media(max-width:780px){main{display:block}nav{position:static;margin-bottom:2rem;display:flex;flex-flow:row wrap;gap:.6rem 1rem}body{padding-top:2rem}}
@media print{body{--ink:#000;--bg:white;--link:#143f36;--body:#171717;padding:0;font-size:10pt}nav{display:none}main{display:block}h2{break-after:avoid}a{overflow-wrap:anywhere}}
</style></head>
<body><header><strong>IntelCheck</strong><h1>Privacy notice</h1><p>$version</p></header>
<main><nav aria-label="Contents">$($contents -join [Environment]::NewLine)</nav>
<article>$($sections -join [Environment]::NewLine)</article></main></body></html>
"@
[IO.File]::WriteAllText($Destination, $html, [Text.UTF8Encoding]::new($false))
