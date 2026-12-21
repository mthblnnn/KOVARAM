param(
    [Parameter(Mandatory = $true)][string]$OutFile,
    [string]$Arguments = '',
    [int]$WaitMs = 2500,
    [string]$Exe = 'C:\Users\mathe\Downloads\RAMMap\Kovaram\bin\Debug\net11.0-windows\Kovaram.exe'
)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class WinCap2 {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int x1,int y1,int x2,int y2);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] public static extern int GetWindowRgn(IntPtr window, IntPtr region);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
}
"@

$exe = $Exe
$proc = if ([string]::IsNullOrWhiteSpace($Arguments)) {
    Start-Process -FilePath $exe -PassThru
} else {
    Start-Process -FilePath $exe -ArgumentList $Arguments -PassThru
}
try {
    $deadline = (Get-Date).AddMilliseconds($WaitMs + 5000)
    while ($proc.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 150
        $proc.Refresh()
    }
    if ($proc.MainWindowHandle -eq 0) { throw "Fenêtre introuvable" }
    Start-Sleep -Milliseconds $WaitMs

    # L'écran de lancement a pu se fermer entre-temps : on reprend le handle courant.
    $rect = New-Object WinCap2+RECT
    $deadline = (Get-Date).AddSeconds(8)
    while ($true) {
        $proc.Refresh()
        $hwnd = $proc.MainWindowHandle
        if ($hwnd -ne 0 -and [WinCap2]::GetWindowRect($hwnd, [ref]$rect)) {
            if (($rect.Right - $rect.Left) -gt 0 -and ($rect.Bottom - $rect.Top) -gt 0) { break }
        }
        if ((Get-Date) -gt $deadline) { throw "Fenêtre principale introuvable" }
        Start-Sleep -Milliseconds 200
    }
    $w = $rect.Right - $rect.Left
    $h = $rect.Bottom - $rect.Top
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $gfx = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $gfx.GetHdc()
    # PW_RENDERFULLCONTENT = 2 : capture même si la fenêtre est recouverte.
    $ok = [WinCap2]::PrintWindow($hwnd, $hdc, 2)
    $gfx.ReleaseHdc($hdc)
    $gfx.Dispose()
    if (-not $ok) {
        $gfx2 = [System.Drawing.Graphics]::FromImage($bmp)
        $gfx2.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bmp.Size)
        $gfx2.Dispose()
    }
    $regionHandle = [WinCap2]::CreateRectRgn(0,0,0,0)
    $framed = [Drawing.Bitmap]::new(($w+64),($h+64))
    $canvas = [Drawing.Graphics]::FromImage($framed)
    $canvas.Clear([Drawing.Color]::FromArgb(42,43,53))
    $canvas.TranslateTransform(32,32)
    if ([WinCap2]::GetWindowRgn($hwnd,$regionHandle) -gt 0) {
        $region = [Drawing.Region]::FromHrgn($regionHandle)
        $canvas.Clip = $region
        $region.Dispose()
    }
    $canvas.DrawImageUnscaled($bmp,0,0)
    $canvas.Dispose()
    [void][WinCap2]::DeleteObject($regionHandle)
    $framed.Save($OutFile,[Drawing.Imaging.ImageFormat]::Png)
    $framed.Dispose()
    $bmp.Dispose()
    "capture=$OutFile size=${w}x${h} printWindow=$ok"
}
finally {
    if (-not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 500 }
    if (-not $proc.HasExited) { $proc.Kill() }
}

