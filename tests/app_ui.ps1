# Presses the app's real buttons for app_test.py. One order a line, one answer a line.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
# asks Windows for this app's own windows only: searching all windows would wait for the frozen ones
Add-Type 'using System; using System.Collections.Generic; using System.Runtime.InteropServices; public static class Tops { delegate bool F(IntPtr w, IntPtr l); [DllImport("user32")] static extern bool EnumWindows(F f, IntPtr l); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr w, out int p); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w); public static IntPtr[] Of(int pid) { var r = new List<IntPtr>(); EnumWindows((w, l) => { int p; GetWindowThreadProcessId(w, out p); if (p == pid && IsWindowVisible(w)) r.Add(w); return true; }, IntPtr.Zero); return r.ToArray(); } }'
$A = [Windows.Automation.AutomationElement]; $S = [Windows.Automation.TreeScope]; $app = 0
function Find-It($prop, $v) { foreach ($h in [Tops]::Of($app)) { $w = $A::FromHandle($h); $e = $w.FindFirst($S::Subtree, (New-Object Windows.Automation.PropertyCondition($prop, $v))); if ($e) { return $e } } }
[Console]::Out.WriteLine('ready')
while ($null -ne ($l = [Console]::In.ReadLine())) {
  $q = $l.Split('|'); $r = 'none'
  try {
    if ($q[0] -eq 'app') { $app = [int]$q[1]; $r = 'ok' }
    elseif ($q[0] -eq 'shot') { $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $m = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($m); $g.CopyFromScreen(0, 0, 0, 0, $m.Size); $m.Save($q[1]); $g.Dispose(); $m.Dispose(); $r = "$($b.Width)x$($b.Height)" }
    elseif ($q[0] -eq 'max') { $e = Find-It $A::NameProperty 'VH Janitor'; $e.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState('Maximized'); $r = 'ok' }
    elseif ($q[0] -eq 'pick') { $e = Find-It $A::NameProperty $q[1]; if ($e) { $e.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 300; $i = $e.FindFirst($S::Descendants, (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $q[2]))); $i.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); $e.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); $r = 'ok' } }
    elseif ($q[0] -eq 'where') { $e = Find-It $A::NameProperty $q[1]; if ($e) { $b = $e.Current.BoundingRectangle; $r = "$([int]($b.X + $b.Width / 2)) $([int]($b.Y + $b.Height / 2))" } }      # the middle of a button in one of Windows' own windows
    elseif ($q[0] -eq 'chosen') { $e = Find-It $A::NameProperty $q[1]; $r = $e.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name }
    else {
      $e = Find-It $A::AutomationIdProperty $q[1]
      if ($e) {
        if ($q[0] -eq 'name') { $r = $e.Current.Name -replace "`r|`n", ' ' }
        if ($q[0] -eq 'state') { $r = "$($e.Current.IsEnabled)"; $t = $null; if ($e.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern, [ref]$t)) { $r += " $($t.Current.ToggleState)" } }
        if ($q[0] -eq 'tick') { $e.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); $r = 'ok' }
        if ($q[0] -eq 'click') { if ($e.Current.IsEnabled) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); $r = 'ok' } else { $r = 'disabled' } }
      }
    }
  } catch { $r = 'error ' + ($_.Exception.Message -replace "`r|`n", ' ') }
  [Console]::Out.WriteLine($r)
}
