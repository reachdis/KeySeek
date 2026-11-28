Add-Type -AssemblyName System.Drawing

function New-Icon {
    param([string]$Path, [string]$ColorHex)

    $bmp = New-Object System.Drawing.Bitmap 48, 48
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $color = [System.Drawing.ColorTranslator]::FromHtml($ColorHex)
    $pen = New-Object System.Drawing.Pen $color, 3
    $brush = New-Object System.Drawing.SolidBrush $color

    # 键盘外框
    $g.DrawRectangle($pen, 3, 13, 42, 22)
    # 两排按键
    for ($r = 0; $r -lt 2; $r++) {
        for ($c = 0; $c -lt 4; $c++) {
            $g.FillRectangle($brush, (9 + $c * 9), (18 + $r * 8), 5, 5)
        }
    }
    # 空格键
    $g.FillRectangle($brush, 17, 33, 14, 3)

    $g.Dispose()
    $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "生成 $Path"
}

New-Item -ItemType Directory -Force -Path "$PSScriptRoot\..\src\AppShortcuts\Images" | Out-Null
New-Icon -Path "$PSScriptRoot\..\src\AppShortcuts\Images\app.dark.png"  -ColorHex '#E0E0E0'
New-Icon -Path "$PSScriptRoot\..\src\AppShortcuts\Images\app.light.png" -ColorHex '#333333'
