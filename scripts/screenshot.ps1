# Capture PowerToys Run search results screenshot.
# Flow: focus PowerPoint -> Alt+Space -> paste query -> capture launcher window -> Esc.
param([string]$Query = "hk replace", [string]$OutPath = "docs\screenshot.png")

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Win32Cap {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern void keybd_event(byte b, byte s, uint f, UIntPtr e);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
}
"@

[Win32Cap]::SetProcessDPIAware() | Out-Null
Set-Clipboard -Value $Query

function Get-LauncherHwnd {
    $plPid = (Get-Process PowerToys.PowerLauncher -ErrorAction SilentlyContinue | Select-Object -First 1).Id
    if (-not $plPid) { return [IntPtr]::Zero }
    $script:found = [IntPtr]::Zero
    $cb = {
        param($h, $l)
        $p2 = 0
        [Win32Cap]::GetWindowThreadProcessId($h, [ref]$p2) | Out-Null
        if ($p2 -eq $l.ToInt32() -and [Win32Cap]::IsWindowVisible($h)) {
            $c = New-Object System.Text.StringBuilder 128
            [Win32Cap]::GetClassName($h, $c, 128) | Out-Null
            if ($c.ToString().StartsWith("HwndWrapper[PowerToys.PowerLauncher")) { $script:found = $h; return $false }
        }
        return $true
    }
    [Win32Cap]::EnumWindows($cb, [IntPtr]$plPid) | Out-Null
    return $script:found
}

function Send-AltSpace {
    [Win32Cap]::keybd_event(0x12,0,0,[UIntPtr]::Zero)
    [Win32Cap]::keybd_event(0x20,0,0,[UIntPtr]::Zero)
    [Win32Cap]::keybd_event(0x20,0,2,[UIntPtr]::Zero)
    [Win32Cap]::keybd_event(0x12,0,2,[UIntPtr]::Zero)
}

function Send-Esc {
    [Win32Cap]::keybd_event(0x1B,0,0,[UIntPtr]::Zero)
    [Win32Cap]::keybd_event(0x1B,0,2,[UIntPtr]::Zero)
}

# 1. focus PowerPoint
$ppt = Get-Process POWERPNT -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $ppt) { Write-Error "PowerPoint not running"; exit 1 }
[Win32Cap]::SetForegroundWindow($ppt.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 800

# 2. open launcher
Send-Esc; Start-Sleep -Milliseconds 400
Send-AltSpace
$hwnd = [IntPtr]::Zero
for ($i = 0; $i -lt 10 -and $hwnd -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 500; $hwnd = Get-LauncherHwnd }
if ($hwnd -eq [IntPtr]::Zero) { Write-Error "launcher window not found"; exit 1 }
Write-Host "launcher hwnd: $hwnd"

# 3. paste query and wait for results
[System.Windows.Forms.SendKeys]::SendWait("^v")
Start-Sleep -Milliseconds 2000

# 4. capture launcher window
$rect = New-Object Win32Cap+RECT
[Win32Cap]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
$w = $rect.Right - $rect.Left; $h2 = $rect.Bottom - $rect.Top
Write-Host "window: ${w}x${h2} @ ($($rect.Left),$($rect.Top))"
$bmp = New-Object System.Drawing.Bitmap $w, $h2
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($w, $h2)))
$g.Dispose()
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $OutPath) | Out-Null
$bmp.Save($OutPath, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "saved: $OutPath"

# 5. close launcher
Send-Esc
