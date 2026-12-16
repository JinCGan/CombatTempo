[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidateSet('Install','Check','Uninstall')][string]$Action,
    [string]$TestDocuments
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$pakName='CombatTempo2_715df446-b9fc-478f-be96-184cbd675912.pak'
$pakSha='7774177c4c64a8496643306327d2cd55d10e2d9d88dc98a5fa0ae068c43d2290'
$exeSha='46c9759251058c3482401c7ad02564227c8b1e9f2bcf7ef3e43d4875746860f0'
function Get-TempoDigest([string]$path) {
    $file=[IO.File]::OpenRead($path)
    $sha=[Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($file)).Replace('-','') }
    finally { $file.Dispose(); $sha.Dispose() }
}
$docs=[Environment]::GetFolderPath('MyDocuments')
if ($TestDocuments) {
    $docs=[IO.Path]::GetFullPath($TestDocuments)
    if (![IO.File]::Exists([IO.Path]::Combine($docs,'.ct2-fixture'))) { throw '缺少测试目录标记。' }
}
if (!$docs) { throw '未找到文档目录，请按说明手动安装。' }
$dir=[IO.Path]::Combine($docs,'Larian Studios','Divinity Original Sin Enhanced Edition','Mods')
$file=[IO.Path]::Combine($dir,$pakName)
if ($Action -ne 'Check' -and (Get-Process -Name EoCApp,CombatTempo,CombatTempo2 -ErrorAction SilentlyContinue)) {
    throw '请先正常退出游戏和控制器。'
}
if ($Action -ne 'Uninstall') {
    $source=[IO.Path]::Combine($PSScriptRoot,$pakName)
    if ((Get-TempoDigest $source) -ne $pakSha -or (Get-TempoDigest ([IO.Path]::Combine($PSScriptRoot,'CombatTempo2.exe'))) -ne $exeSha) {
        throw '分享包文件不一致，请重新完整解压同一版本。'
    }
}
if ([IO.File]::Exists($file)) {
    if (([IO.File]::GetAttributes($file) -band [IO.FileAttributes]::ReparsePoint) -or (Get-TempoDigest $file) -ne $pakSha) {
        throw '目标位置已有不同版本或链接，未修改该文件。请先核实来源。'
    }
    if ($Action -eq 'Uninstall') {
        [IO.File]::Delete($file)
        Write-Host '只移除了与本包一致的 CombatTempo 2 模组。'
    } else { Write-Host '已安装，文件与本包完全一致。' }
} elseif ($Action -eq 'Install') {
    [void][IO.Directory]::CreateDirectory($dir)
    [IO.File]::Copy($source,$file,$false)
    if ((Get-TempoDigest $file) -ne $pakSha) { throw '写入后验证失败。' }
    Write-Host '安装并校验成功。在游戏附加组件里勾选 CombatTempo 2，再运行 CombatTempo2.exe。'
} elseif ($Action -eq 'Check') { throw '未在文档的 Mods 目录找到本版本。' }
else { Write-Host '未找到需要移除的文件。' }
Write-Host $file
