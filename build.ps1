param([string]$HarperArchive, [switch]$Test)
$ErrorActionPreference = 'Stop'
$cache = Join-Path $PSScriptRoot '.build'
$output = Join-Path $PSScriptRoot 'dist/WritingPet'
$engine = Join-Path $output 'engine'
New-Item -ItemType Directory -Force -Path $cache,$engine | Out-Null
if (!$HarperArchive) {
    $HarperArchive = Join-Path $cache 'harper-3.2.0.tgz'
    if (!(Test-Path -LiteralPath $HarperArchive)) {
        $download = "$HarperArchive.download"
        Invoke-WebRequest -UseBasicParsing 'https://registry.npmjs.org/harper.js/-/harper.js-3.2.0.tgz' -OutFile $download
        if ((Get-FileHash $download -Algorithm SHA512).Hash -ne '4C3B2F1806AFC351B4B43373024CC392FD90FD9D244525E00387097A97628AA27D0091F676BEBC0F8D16ED6E6E2A2B246444BFBB79A37E021D3845D5642761B4') { throw 'Download failed integrity check.' }
        Move-Item -LiteralPath $download -Destination $HarperArchive -Force
    }
}
$expected = '4C3B2F1806AFC351B4B43373024CC392FD90FD9D244525E00387097A97628AA27D0091F676BEBC0F8D16ED6E6E2A2B246444BFBB79A37E021D3845D5642761B4'
if ((Get-FileHash -LiteralPath $HarperArchive -Algorithm SHA512).Hash -ne $expected) { throw 'Invalid Harper archive.' }
$modules = @('index.js','BinaryModule-DMhzYB6c.js','harper_wasm_bg.wasm')
$members = @($modules | ForEach-Object { "package/dist/$_" }) + @('package/LICENSE','package/README.md')
& tar.exe -xf $HarperArchive -C $cache @members
if ($LASTEXITCODE) { throw 'Could not extract Harper.' }
foreach ($module in $modules) { Copy-Item -LiteralPath (Join-Path $cache "package/dist/$module") -Destination $engine -Force }
Copy-Item -LiteralPath (Join-Path $cache 'package/LICENSE') -Destination (Join-Path $engine 'Harper-LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $cache 'package/README.md') -Destination (Join-Path $engine 'Harper-README.md') -Force
foreach ($name in @('check.mjs','polish.schema.json','package.json')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "engine/$name") -Destination $engine -Force
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$flags = @('/nologo','/optimize+','/codepage:65001','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll')
foreach ($dll in @('UIAutomationClient','UIAutomationTypes','WindowsBase')) { $flags += "/r:$wpf\$dll.dll" }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName)
& $compiler @flags /target:winexe "/out:$output\WritingPet.exe" @sources
if ($LASTEXITCODE) { throw 'Compilation failed.' }
if ($Test) {
    $testFile = Join-Path $cache 'PetTests.exe'
    $testSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'tests') -Filter '*.cs' | Select-Object -ExpandProperty FullName)
    & $compiler @flags /target:exe /main:PetTests "/out:$testFile" @sources @testSources
    if ($LASTEXITCODE) { throw 'Test compilation failed.' }
    & $testFile
    if ($LASTEXITCODE) { throw 'Profile tests failed.' }
    & node (Join-Path $PSScriptRoot 'tests/engine.mjs') (Join-Path $engine 'check.mjs')
    if ($LASTEXITCODE) { throw 'Engine tests failed.' }
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $output -Force
$zip=Join-Path $PSScriptRoot 'dist/WritingPet-Windows.zip'
Compress-Archive -LiteralPath $output -DestinationPath $zip -Force
Write-Output $zip
