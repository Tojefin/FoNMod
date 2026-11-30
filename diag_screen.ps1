Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class Win {
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
}
"@

# screenshot
$bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
$bmp = New-Object System.Drawing.Bitmap($bounds.Width, $bounds.Height)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $bmp.Size)
$out = Join-Path $env:TEMP 'fon_screen.png'
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Host "SCREENSHOT: $out  ($($bounds.Width)x$($bounds.Height))"

$fg = [Win]::GetForegroundWindow()
Write-Host ("FOREGROUND: 0x{0:X}" -f $fg.ToInt64())

Write-Host "=== TOP-LEVEL VISIBLE WINDOWS ==="
$list = New-Object System.Collections.ArrayList
$cb = [Win+EnumWindowsProc]{
  param($h, $l)
  if ([Win]::IsWindowVisible($h)) {
    $sb = New-Object System.Text.StringBuilder 512
    [Win]::GetWindowText($h, $sb, 512) | Out-Null
    $title = $sb.ToString()
    $cb2 = New-Object System.Text.StringBuilder 512
    [Win]::GetClassName($h, $cb2, 512) | Out-Null
    $cls = $cb2.ToString()
    $r = New-Object Win+RECT
    [Win]::GetWindowRect($h, [ref]$r) | Out-Null
    $ex = [Win]::GetWindowLong($h, -20)
    if ($title.Length -gt 0 -or $cls -match 'Render|Form|DirectX|SlimDX') {
      [void]$list.Add(("hwnd=0x{0:X} title='{1}' class='{2}' rect=({3},{4})-({5},{6}) ex=0x{7:X8}" -f $h.ToInt64(), $title, $cls, $r.Left, $r.Top, $r.Right, $r.Bottom, $ex))
    }
  }
  return $true
}
[Win]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
$list | ForEach-Object { Write-Host $_ }
