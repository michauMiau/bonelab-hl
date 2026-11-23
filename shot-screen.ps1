Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class W3 {
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
"@
foreach ($p in Get-Process powershell, pwsh, WindowsTerminal -ErrorAction SilentlyContinue) {
  if ($p.MainWindowHandle -ne 0) { [W3]::ShowWindow($p.MainWindowHandle, 6) | Out-Null }
}
Start-Sleep -Seconds 2
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
"screen $($b.Width)x$($b.Height) at $($b.X),$($b.Y)" | Set-Content 'C:\Users\vm\screen.txt'
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
$bmp.Save('C:\Users\vm\screen.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
(Get-Item 'C:\Users\vm\screen.png').Length | Add-Content 'C:\Users\vm\screen.txt'
Get-Content 'C:\Users\vm\screen.txt'
