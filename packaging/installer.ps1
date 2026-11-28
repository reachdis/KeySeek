# =====================================================================
#  键搜 KeySeek (KeySeek) for PowerToys Run - 单文件安装器
#  插件载荷(编译产物)已内嵌于本文件,无需其他附件。
#
#  用法:
#    powershell -ExecutionPolicy Bypass -File KeySeek-installer.ps1            # 安装
#    powershell -ExecutionPolicy Bypass -File KeySeek-installer.ps1 uninstall # 卸载
#    powershell -ExecutionPolicy Bypass -File KeySeek-installer.ps1 check     # 仅检测
# =====================================================================
param(
    [Parameter(Position = 0)][string]$Action = "install",
    [string]$PowerToysDir = ""
)

$ErrorActionPreference = "Stop"
$Version = "__VERSION__"
$PluginId = "KeySeek"

# 插件载荷(zip 的 base64;由 package.ps1 在打包时注入)
$PayloadB64 = "__PAYLOAD_BASE64__"

function Find-PowerToysDir {
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($PowerToysDir) { $candidates.Add($PowerToysDir) }
    $candidates.Add((Join-Path $env:LOCALAPPDATA "PowerToys"))
    if ($env:ProgramFiles) { $candidates.Add((Join-Path $env:ProgramFiles "PowerToys")) }
    if (${env:ProgramFiles(x86)}) { $candidates.Add((Join-Path ${env:ProgramFiles(x86)} "PowerToys")) }

    # 注册表卸载信息兜底(机器级/用户级安装的 InstallLocation 或 DisplayIcon 推导)
    foreach ($hive in @("HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                        "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) {
        try {
            Get-ChildItem $hive -ErrorAction SilentlyContinue |
                Where-Object { $_.PSChildName -like "*PowerToys*" } | ForEach-Object {
                    $p = Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue
                    if ($p.InstallLocation) { $candidates.Add($p.InstallLocation) }
                    elseif ($p.DisplayIcon) { $candidates.Add((Split-Path $p.DisplayIcon)) }
                }
        } catch { }
    }

    foreach ($c in $candidates) {
        if ($c -and (Test-Path (Join-Path $c "PowerToys.PowerLauncher.exe"))) { return $c }
    }
    return $null
}

function Stop-Run {
    $proc = Get-Process PowerToys.PowerLauncher -ErrorAction SilentlyContinue
    if ($proc) {
        $proc | Stop-Process -Force
        Start-Sleep -Seconds 2
        return $true
    }
    return $false
}

function Start-Run($pt) {
    Start-Process (Join-Path $pt "PowerToys.PowerLauncher.exe")
}

$pt = Find-PowerToysDir
$dest = if ($pt) { Join-Path $pt "RunPlugins\$PluginId" } else { $null }

switch ($Action.ToLowerInvariant()) {
    "check" {
        Write-Host "PowerToys 目录: $(if ($pt) { $pt } else { '未检测到' })"
        Write-Host "插件状态: $(if ($dest -and (Test-Path $dest)) { '已安装' } else { '未安装' })"
        if ($pt) { Write-Host "版本兼容: 本安装器按 PowerToys 0.102 (net10) 构建,其他大版本需重新编译" }
        exit 0
    }
    "uninstall" {
        if (-not $pt) { Write-Host "未检测到 PowerToys,无需卸载"; exit 0 }
        $wasRunning = [bool](Get-Process PowerToys.PowerLauncher -ErrorAction SilentlyContinue)
        Stop-Run | Out-Null
        if (Test-Path $dest) {
            Remove-Item $dest -Recurse -Force
            Write-Host "已移除插件: $dest"
        } else {
            Write-Host "插件本就未安装: $dest"
        }
        if ($wasRunning) { Start-Run $pt; Write-Host "PowerToys Run 已重启" }
        Write-Host "卸载完成。"
        exit 0
    }
    "install" {
        if (-not $pt) {
            throw "未检测到 PowerToys 安装。请用 -PowerToysDir 参数指定安装目录(需包含 PowerToys.PowerLauncher.exe)"
        }
        Write-Host "检测到 PowerToys: $pt"
        Stop-Run | Out-Null

        # 载荷解码:base64 -> 临时 zip -> 解压到 RunPlugins\KeySeek
        $legacy = Join-Path (Split-Path -Parent $dest) "AppShortcuts"
        if (Test-Path $legacy) { Remove-Item $legacy -Recurse -Force; Write-Host "已清理旧版目录: $legacy" }
        $tmpZip = Join-Path $env:TEMP ("$PluginId-payload-{0}.zip" -f [Guid]::NewGuid().ToString("N"))
        try {
            [IO.File]::WriteAllBytes($tmpZip, [Convert]::FromBase64String($PayloadB64))
            New-Item -ItemType Directory -Force -Path $dest | Out-Null
            if (Get-Command Expand-Archive -ErrorAction SilentlyContinue) {
                Expand-Archive -Path $tmpZip -DestinationPath $dest -Force
            } else {
                Add-Type -AssemblyName System.IO.Compression.FileSystem
                [IO.Compression.ZipFile]::ExtractToDirectory($tmpZip, $dest, $true)
            }
        } finally {
            Remove-Item $tmpZip -Force -ErrorAction SilentlyContinue
        }
        Write-Host "已安装插件: $dest"

        Start-Run $pt
        Write-Host "PowerToys Run 已重启。"
        Write-Host "验证: 聚焦目标应用 -> 激活搜索栏 -> 输入 hk 回车可浏览快捷键。"
        Write-Host "插件日志: $env:TEMP\appshortcuts-plugin.log"
        exit 0
    }
    default {
        throw "未知操作: $Action (可用: install / uninstall / check)"
    }
}
