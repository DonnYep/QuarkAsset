<#
.SYNOPSIS
  QuarkAsset v2 一键打包脚本（Jenkins / 本地命令行通用）。

.DESCRIPTION
  调用 Unity 批处理执行 Quark.Editor.QuarkAssetCI.Build。
  构建配置来自工程里已提交的 Assets/QuarkAsset/QuarkAssetData/QuarkAssetSettings.asset，
  本脚本只做“命令行覆盖”，不会把覆盖值写回配置资产。

  成功：退出码 0，日志含 QUARK_BUILD_SUCCESS
  失败：退出码对应 Unity 返回码（1 配置/参数错误，2 平台模块缺失，3 构建失败，4 异常），日志含 QUARK_BUILD_FAILED

.EXAMPLE
  ./Tools/QuarkAssetBuild.ps1 -UnityPath "C:\Program Files\Unity\Hub\Editor\2019.4.16f1\Editor\Unity.exe" -Target Android -Version 1.0.5

.EXAMPLE
  $env:UNITY_PATH="C:\Program Files\Unity\Hub\Editor\2019.4.16f1\Editor\Unity.exe"; ./Tools/QuarkAssetBuild.ps1 -Target StandaloneWindows64
#>
param(
    # Unity 可执行文件；不传则读环境变量 UNITY_PATH
    [string]$UnityPath = $env:UNITY_PATH,
    # 工程目录；默认脚本所在目录的上一级
    [string]$ProjectPath = '',
    # 目标平台（StandaloneWindows64 / Android / iOS / WebGL ...），不传则用配置里的值
    [string]$Target = '',
    [string]$Version = '',
    [string]$InternalVersion = '',
    [string]$RemoteUrl = '',
    [string]$RemoteBuildPath = '',
    [string]$StreamingRelative = '',
    # None / LZMA / LZ4 / LZ4HC
    [string]$Compression = '',
    # true / false
    [string]$Clean = '',
    # 配置资产路径，默认 Assets/QuarkAsset/QuarkAssetData/QuarkAssetSettings.asset
    [string]$Settings = '',
    # 把构建报告复制到指定文件（便于 Jenkins 归档）
    [string]$ReportPath = '',
    [string]$LogFile = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($ProjectPath)) {
    $ProjectPath = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}
if (-not (Test-Path -LiteralPath $ProjectPath)) {
    throw "工程目录不存在：$ProjectPath"
}
if ([string]::IsNullOrWhiteSpace($UnityPath)) {
    throw '未指定 UnityPath，也没有设置环境变量 UNITY_PATH。'
}
if (-not (Test-Path -LiteralPath $UnityPath)) {
    throw "Unity 可执行文件不存在：$UnityPath"
}
if ([string]::IsNullOrWhiteSpace($LogFile)) {
    $LogFile = Join-Path $ProjectPath 'quark-build.log'
}

$unityArgs = @(
    '-batchmode',
    '-nographics',
    '-quit',
    '-projectPath', $ProjectPath,
    '-executeMethod', 'Quark.Editor.QuarkAssetCI.Build',
    '-logFile', $LogFile
)
if ($Target) { $unityArgs += @('-quarkTarget', $Target) }
if ($Version) { $unityArgs += @('-quarkVersion', $Version) }
if ($InternalVersion) { $unityArgs += @('-quarkInternalVersion', $InternalVersion) }
if ($RemoteUrl) { $unityArgs += @('-quarkRemoteUrl', $RemoteUrl) }
if ($RemoteBuildPath) { $unityArgs += @('-quarkRemoteBuildPath', $RemoteBuildPath) }
if ($StreamingRelative) { $unityArgs += @('-quarkStreamingRelative', $StreamingRelative) }
if ($Compression) { $unityArgs += @('-quarkCompression', $Compression) }
if ($Clean) { $unityArgs += @('-quarkClean', $Clean) }
if ($Settings) { $unityArgs += @('-quarkSettings', $Settings) }
if ($ReportPath) { $unityArgs += @('-quarkReportPath', $ReportPath) }

Write-Host "Unity   : $UnityPath"
Write-Host "Project : $ProjectPath"
Write-Host "Log     : $LogFile"
Write-Host "Target  : $(if ($Target) { $Target } else { '<settings>' })"
Write-Host "Version : $(if ($Version) { $Version } else { '<settings>' })"

$process = Start-Process -FilePath $UnityPath -ArgumentList $unityArgs -Wait -PassThru -NoNewWindow
$exitCode = $process.ExitCode
Write-Host "Unity exit code: $exitCode"

if (Test-Path -LiteralPath $LogFile) {
    $summary = Select-String -Path $LogFile -Pattern '\[QuarkCI\]|QUARK_BUILD_(SUCCESS|FAILED)' |
        ForEach-Object { $_.Line.Trim() }
    if ($summary) {
        Write-Host '--- QuarkCI log ---'
        $summary | ForEach-Object { Write-Host $_ }
    }
    $succeeded = Select-String -Path $LogFile -Pattern 'QUARK_BUILD_SUCCESS' -Quiet
} else {
    $succeeded = $false
    Write-Warning "没有找到日志文件：$LogFile"
}

if ($exitCode -ne 0) { exit $exitCode }
if (-not $succeeded) {
    Write-Error 'Unity 返回 0，但日志中没有 QUARK_BUILD_SUCCESS（构建可能未执行成功）。'
    exit 3
}
Write-Host 'QuarkAsset v2 build succeeded.'
exit 0
