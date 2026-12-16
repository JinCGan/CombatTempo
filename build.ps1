[CmdletBinding()]
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Push-Location -LiteralPath $PSScriptRoot
try {
    $finder = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $compiler = & $finder -latest -products * -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
    if (!$compiler) { throw 'Install Visual Studio Build Tools (Roslyn and .NET Framework 4.8) first.' }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\build")
    $common = @('/nologo','/optimize+','/deterministic+','/platform:x64','/codepage:65001','/warnaserror+')
    & $compiler @common /out:build/IconBuilder.exe tools/Icon.cs
    if ($LASTEXITCODE) { throw 'Icon build failed' }
    & .\build\IconBuilder.exe
    if ($LASTEXITCODE) { throw 'Icon generation failed' }
    & $compiler @common /target:winexe /win32icon:build/CombatTempo.ico /out:build/CombatTempo2.exe src/*.cs
    if ($LASTEXITCODE) { throw 'Application build failed' }
    if (!$SkipTests) {
        & $compiler @common /out:build/Acceptance.exe src/Coop.cs src/Tempo.cs src/ClockPair.cs src/Game.cs tests/Acceptance.cs tests/PairedClocks.cs
        if ($LASTEXITCODE) { throw 'Test build failed' }
        & .\build\Acceptance.exe | Tee-Object -FilePath build/acceptance.txt
        if ($LASTEXITCODE) { throw 'Acceptance failed' }
    }
    Get-FileHash -Algorithm SHA256 -LiteralPath 'build/CombatTempo2.exe' | Format-List
} finally {
    Pop-Location
}
