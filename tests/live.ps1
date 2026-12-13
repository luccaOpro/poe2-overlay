# Prueba el circuito real fuera del juego: copiar un item -> aparece el cuadro -> se cierra.
# Usa el portapapeles unos segundos y después repone el texto que había.
param([Parameter(Mandatory)][string]$ItemFile)
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class W {
  delegate bool E(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(E e, IntPtr l);
  [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
  public struct R { public int L, T, Ri, B; }
  public static string[] Visible(uint pid) { var o = new List<string>(); EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { R r; GetWindowRect(h, out r); o.Add((r.Ri - r.L) + "x" + (r.B - r.T) + " en " + r.L + "," + r.T); } return true; }, IntPtr.Zero); return o.ToArray(); }
}
'@
$data = [System.Windows.Forms.Clipboard]::GetDataObject()
if ($data -and $data.GetFormats().Count -and -not [System.Windows.Forms.Clipboard]::ContainsText()) { 'El portapapeles tiene algo que no es texto: no se toca.'; exit 2 }
$previous = [System.Windows.Forms.Clipboard]::GetText()
$exe = Join-Path $PSScriptRoot '..\dist\app\PobOverlay.exe'
$p = Start-Process $exe -ArgumentList '--any-window' -PassThru
try {
  Start-Sleep 11
  "ventanas al abrir: $([W]::Visible($p.Id) -join ' | ')"
  $front = [W]::GetForegroundWindow()
  [System.Windows.Forms.Clipboard]::SetText((Get-Content $ItemFile -Raw))
  $t = [Diagnostics.Stopwatch]::StartNew()
  while ($t.ElapsedMilliseconds -lt 3000 -and [W]::Visible($p.Id).Count -lt 2) { Start-Sleep -Milliseconds 10 }
  "con item copiado, a los $($t.ElapsedMilliseconds) ms: $([W]::Visible($p.Id) -join ' | ')"
  "no robó el foco: $($front -eq [W]::GetForegroundWindow())"
  $p.Refresh(); $c = $p.TotalProcessorTime; Start-Sleep 5; $p.Refresh()
  "ventana: $([int]($p.PrivateMemorySize64/1MB)) MB privada, CPU en 5 s: $(($p.TotalProcessorTime - $c).TotalMilliseconds) ms"
  $e = Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.Id)"
  "motor: $([int]((Get-Process -Id $e.ProcessId).PrivateMemorySize64/1MB)) MB privada"
} finally {
  if ($previous) { [System.Windows.Forms.Clipboard]::SetText($previous) } else { [System.Windows.Forms.Clipboard]::Clear() }
  Stop-Process -Id $p.Id -Force
  Start-Sleep 2
  if ($e) { "el motor se cerró solo: $(-not (Get-Process -Id $e.ProcessId -ErrorAction SilentlyContinue))" }
}
