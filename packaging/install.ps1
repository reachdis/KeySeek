# 安装脚本:随 zip 分发,解压后在 AppShortcuts 文件夹里运行
#   powershell -ExecutionPolicy Bypass -File install.ps1 [-PowerToysDir <PowerToys 安装目录>]
param([string]$PowerToysDir = "$env:LOCALAPPDATA\PowerToys")

$ErrorActionPreference = "Stop"
$src = $PSScriptRoot
if (-not (Test-Path (Join-Path $PowerToysDir "PowerToys.PowerLauncher.exe"))) {
    throw "未找到 PowerToys: $PowerToysDir (请用 -PowerToysDir 指定实际安装目录)"
}

$dest = Join-Path $PowerToysDir "RunPlugins\AppShortcuts"
Write-Host "停止 PowerToys Run..."
Get-Process PowerToys.PowerLauncher -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 2

if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
Copy-Item $src $dest -Recurse
Write-Host "已安装到: $dest"
Start-Process (Join-Path $PowerToysDir "PowerToys.PowerLauncher.exe")
Write-Host "PowerToys Run 已重启。按激活快捷键(默认 Alt+Space)验证:hk + 空格可浏览当前应用快捷键。"
Write-Host "插件日志: $env:TEMP\appshortcuts-plugin.log"
