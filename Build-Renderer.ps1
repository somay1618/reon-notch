param([Parameter(Mandatory=$true)][string]$UpstreamCheckout)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$src=(Resolve-Path -LiteralPath $UpstreamCheckout).Path
if((git -C $src rev-parse HEAD) -ne '43b836d2cf57cd50b733c6d3b17c8612c81a295d'){throw 'Use official PixelPerch tag v1.4.2 at the pinned commit.'}
if(git -C $src status --porcelain){throw 'Use a clean upstream checkout to avoid overwriting local changes.'}
git -C $src apply (Join-Path $root 'patches\pixelperch-v1.4.2-reon-files.patch')
if($LASTEXITCODE){throw 'Patch failed'}
Push-Location -LiteralPath $src
try{cargo build --release --locked;if($LASTEXITCODE){throw 'Renderer build failed'}}finally{Pop-Location}