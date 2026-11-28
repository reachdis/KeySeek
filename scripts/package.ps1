# 打包脚本:编译 -> 组装干净的插件文件夹 -> 生成可分发 zip
#   powershell -ExecutionPolicy Bypass -File scripts/package.ps1 [-Version 0.1.0]
param([string]$Version = "0.1.0")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $root ".dotnet\dotnet.exe"

Write-Host "编译插件..."
& $dotnet build (Join-Path $root "src\AppShortcuts\AppShortcuts.csproj") -c Release -o (Join-Path $root "build\AppShortcuts")
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

$stage = Join-Path $root "build\stage\AppShortcuts"
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $stage | Out-Null

$out = Join-Path $root "build\AppShortcuts"
Copy-Item (Join-Path $out "AppShortcuts.dll"), (Join-Path $out "AppShortcuts.deps.json"), (Join-Path $out "plugin.json") $stage
Copy-Item (Join-Path $out "data") (Join-Path $stage "data") -Recurse
Copy-Item (Join-Path $out "Images") (Join-Path $stage "Images") -Recurse
Copy-Item (Join-Path $root "packaging\install.ps1") $stage

$zip = Join-Path $root ("build\KeySeek-v{0}.zip" -f $Version)
Remove-Item $zip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path $stage -DestinationPath $zip

# 单文件安装器:把载荷 zip 以 base64 注入 installer.ps1 模板
$payloadZip = Join-Path $root "build\stage\payload.zip"
Remove-Item $payloadZip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $payloadZip
$installer = [IO.File]::ReadAllText((Join-Path $root "packaging\installer.ps1"))
$installer = $installer.Replace("__VERSION__", $Version)
$installer = $installer.Replace("__PAYLOAD_BASE64__", [Convert]::ToBase64String([IO.File]::ReadAllBytes($payloadZip)))
$installerPath = Join-Path $root ("build\KeySeek-installer-v{0}.ps1" -f $Version)
# 必须带 UTF-8 BOM:PowerShell 5.1 对无 BOM 文件按 GBK 解析,中文字符串会破坏语法
[IO.File]::WriteAllText($installerPath, $installer, (New-Object System.Text.UTF8Encoding($true)))

# exe 安装器:net48 WinForms(目标机器零依赖),载荷作为内嵌资源(不含 install.ps1,exe 自身即安装器)
$exeStage = Join-Path $root "build\stage\exe-payload"
Remove-Item $exeStage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $exeStage | Out-Null
Copy-Item (Join-Path $stage "*") $exeStage -Recurse
Remove-Item (Join-Path $exeStage "install.ps1") -Force -ErrorAction SilentlyContinue
$exePayloadZip = Join-Path $root "build\stage\payload-exe.zip"
Remove-Item $exePayloadZip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $exeStage "*") -DestinationPath $exePayloadZip
$payloadSrc = Join-Path $root "src\Installer\payload.zip"
Copy-Item $exePayloadZip $payloadSrc -Force
Write-Host "编译安装器 exe..."
& $dotnet publish (Join-Path $root "src\Installer\Installer.csproj") -c Release -o (Join-Path $root "build\stage\installer")
if ($LASTEXITCODE -ne 0) { throw "安装器编译失败" }
$exeOut = Join-Path $root ("build\KeySeek-installer-v{0}.exe" -f $Version)
Copy-Item (Join-Path $root "build\stage\installer\AppShortcutsInstaller.exe") $exeOut -Force
Remove-Item $payloadZip -Force -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "打包完成:"
Write-Host "  exe 安装器:   $exeOut (GUI + 命令行, 目录检测/选择, 安装卸载一体)"
Write-Host "  单文件 ps1:   $installerPath (安装/卸载一体)"
Write-Host "  zip 包:       $zip (手动解压到 RunPlugins)"
