[CmdletBinding()]
param([string]$GameDirectory = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
$gameRoot = [IO.Path]::GetFullPath($GameDirectory)
if (-not (Test-Path -LiteralPath (Join-Path $gameRoot 'GraveyardKeeper2.exe'))) { throw 'Choose the Graveyard Keeper 2 game directory.' }
if (@(Get-Process -Name GraveyardKeeper2 -ErrorAction SilentlyContinue).Count) { throw 'Close the games normally before applying the overlay workaround.' }
$file = Join-Path $gameRoot 'GraveyardKeeper2_Data\StreamingAssets\EOS\eos_windows_config.json'
$text = [IO.File]::ReadAllText($file)
$settings = $text | ConvertFrom-Json
$flags = [string]$settings.platformOptionsFlags
if (($flags -split ',\s*') -contains 'DisableOverlay') { Write-Output 'The Epic overlay is already disabled for this game.'; return }
if ([string]::IsNullOrWhiteSpace($flags)) { throw 'The EOS platform flags are missing; no changes made.' }
$newFlags = if ($flags -eq 'None') { 'DisableOverlay' } else { $flags + ', DisableOverlay' }
$pattern = [regex]'("platformOptionsFlags"\s*:\s*)"[^"\r\n]*"'
if ($pattern.Matches($text).Count -ne 1) { throw 'Unexpected EOS configuration; no changes made.' }
$updated = $pattern.Replace($text, [Text.RegularExpressions.MatchEvaluator]{param($match) $match.Groups[1].Value + ($newFlags | ConvertTo-Json -Compress)})
if (($updated | ConvertFrom-Json).platformOptionsFlags -ne $newFlags) { throw 'EOS configuration validation failed; no changes made.' }
$backup = $file + '.before-coop-overlay-' + (Get-Date -Format yyyyMMdd-HHmmss-fff) + '.bak'
Copy-Item -LiteralPath $file -Destination $backup
[IO.File]::WriteAllText($file, $updated, [Text.UTF8Encoding]::new($false))
Write-Output 'Disabled the Epic overlay for this game only. Other games and the global Epic installation are unchanged.'
Write-Output "Original configuration: $backup"
