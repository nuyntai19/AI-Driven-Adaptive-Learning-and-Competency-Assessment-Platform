param(
    [Parameter(Mandatory = $true)][string]$VhdPath,
    [Parameter(Mandatory = $true)][string]$ResultDirectory
)
$ErrorActionPreference = 'Stop'
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Windows Administrator permission is required.' }
$resolvedDisk = (Resolve-Path -LiteralPath $VhdPath).Path
$expectedDisk = Join-Path $env:LOCALAPPDATA 'Docker\wsl\disk\docker_data.vhdx'
if (![string]::Equals($resolvedDisk, $expectedDisk, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected Docker disk path.' }
if (!(Test-Path -LiteralPath $ResultDirectory -PathType Container)) { throw 'Result directory must already exist.' }
$logPath = Join-Path $ResultDirectory 'docker-compaction.log'
$resultPath = Join-Path $ResultDirectory 'docker-compaction-result.json'
$commandsPath = Join-Path $ResultDirectory 'docker-compaction.diskpart.txt'
try {
    $before = (Get-Item -LiteralPath $resolvedDisk).Length
    $freeBefore = (Get-PSDrive C).Free
    # Compact only the selected, detached VHDX. No volume deletion or formatting.
    @("select vdisk file=`"$resolvedDisk`"", 'compact vdisk', 'exit') | Set-Content -LiteralPath $commandsPath -Encoding ASCII
    $output = & "$env:SystemRoot\System32\diskpart.exe" /s $commandsPath 2>&1
    $output | Set-Content -LiteralPath $logPath -Encoding UTF8
    $after = (Get-Item -LiteralPath $resolvedDisk).Length
    $freeAfter = (Get-PSDrive C).Free
    @{ BeforeBytes = $before; AfterBytes = $after; FreedBytes = $before - $after; FreeBeforeBytes = $freeBefore; FreeAfterBytes = $freeAfter; ExitCode = $LASTEXITCODE } |
        ConvertTo-Json | Set-Content -LiteralPath $resultPath -Encoding UTF8
} catch {
    $_ | Out-String | Set-Content -LiteralPath $logPath -Encoding UTF8
    @{ Error = $_.Exception.Message } | ConvertTo-Json | Set-Content -LiteralPath $resultPath -Encoding UTF8
    exit 1
}
