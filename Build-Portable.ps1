param([string]$PixelPerchArchive, [string]$OutputDirectory)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
if(-not $OutputDirectory){$OutputDirectory=Join-Path $root 'dist\Reon-Notch-Classic-v0.3.1'}
$out=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $out){throw "Output folder already exists. Choose an empty destination: $out"}
New-Item -ItemType Directory -Path $out -Force | Out-Null
if(-not $PixelPerchArchive){
 $PixelPerchArchive=Join-Path (Split-Path -Parent $out) 'PixelPerch-portable-x64-v1.4.2.zip'
 if(-not(Test-Path -LiteralPath $PixelPerchArchive)){
  Invoke-WebRequest -Uri 'https://github.com/Rover1218/PixelPerch/releases/download/v1.4.2/PixelPerch-portable-x64.zip' -OutFile $PixelPerchArchive
 }
}
$expected='0D31B3493ED64EFB7113797CBE6BBBE77140465E1C50123B01CEAB68177B82C7'
if((Get-FileHash -LiteralPath $PixelPerchArchive -Algorithm SHA256).Hash -ne $expected){throw 'Official PixelPerch archive checksum mismatch.'}
Expand-Archive -LiteralPath $PixelPerchArchive -DestinationPath $out
$classic=Join-Path $out 'PixelPerch\pixelperch.exe'
if(-not(Test-Path -LiteralPath $classic)){throw 'Expected PixelPerch executable is absent.'}
if((Get-FileHash -LiteralPath $classic -Algorithm SHA256).Hash -ne '866D2CC7C94BE836D9F7B09148B9714E2EBAF65527D8541CDDE859024D631CA8'){throw 'PixelPerch EXE checksum mismatch.'}
$adv=Join-Path $out 'AdvancedTools'
dotnet publish (Join-Path $root 'src\ReonNotch.csproj') -c Release --no-self-contained -o $adv
if($LASTEXITCODE -ne 0){throw 'Advanced Tools build failed.'}
$cfg=Join-Path $out 'PixelPerch\data';New-Item -ItemType Directory -Path $cfg -Force|Out-Null
Copy-Item -LiteralPath (Join-Path $root 'packaging\config.toml') -Destination $cfg
foreach($name in @('Start-Reon-Notch.cmd','Open-Advanced-Tools.cmd','Edit-Reminders.cmd')){Copy-Item -LiteralPath (Join-Path $root ('packaging\'+$name)) -Destination $out}
Copy-Item -LiteralPath (Join-Path $root 'README.md'),(Join-Path $root 'LICENSE') -Destination $out
Copy-Item -LiteralPath (Join-Path $root 'licenses\PixelPerch-MIT.txt') -Destination (Join-Path $out 'PixelPerch\LICENSE.txt')
$zip=$out+'.zip';if(Test-Path -LiteralPath $zip){throw 'Archive destination already exists.'}
Compress-Archive -LiteralPath $out -DestinationPath $zip -CompressionLevel Optimal
Write-Output "Release archive: $zip"
