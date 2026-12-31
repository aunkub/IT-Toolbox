# container: กดแต่ละอย่างหนึ่งครั้งด้วยรหัสผิด บัญชีละหนึ่งอย่าง
param($Computer, $Machine)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe'); $x = New-Object ITToolbox.Ctx; $Y = [ITToolbox.Sys]; $n = 0
function Try-It($name, [scriptblock]$do) {
  $script:n++; $u = 'p{0:00}' -f $n; $t = New-Object ITToolbox.Target; $t.Host = $Computer; $t.User = "$Machine\$u"; $t.Pass = 'Wrong-1234'; $c = [Diagnostics.Stopwatch]::StartNew()
  try { $null = & $do $t; $m = 'NO ERROR' } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $m = $e.GetType().Name + ' ' + $e.Message }
  "$u|$name|$([Math]::Round($c.Elapsed.TotalSeconds, 1))|$($m -replace '\s+', ' ')"
}
Try-It 'inventory: one section' { param($t) $Y::Inventory[0].Item2.Invoke($t) }
Try-It 'inventory: full report' { param($t) $Y::Report($t, $x) }
Try-It 'inventory: programs' { param($t) [ITToolbox.Apps]::List($t) }
Try-It 'inventory: processes' { param($t) ($Y::Inventory | Where-Object Item1 -eq 'โปรแกรมที่ทำงาน').Item2.Invoke($t) }
Try-It 'health (dashboard, group status)' { param($t) $Y::GetHealth($t) }
Try-It 'connections' { param($t) [ITToolbox.Net]::TcpRows($t) }
Try-It 'used ports' { param($t) [ITToolbox.Net]::UsedPorts($t, $x) }
Try-It 'firewall' { param($t) $Y::Firewall($t) }
Try-It 'firewall rules' { param($t) $Y::FirewallRules($t, (New-Object 'Collections.Generic.List[ITToolbox.Sys+Profile]'), $x) }
Try-It 'event log' { param($t) $c = $false; [ITToolbox.EventReader]::Read($t, 'System', [NullString]::Value, 1, $true, $x, [ref]$c) }
Try-It 'share' { param($t) $t.ConnectShare() }
Try-It 'share, checked before install' { param($t) [ITToolbox.Remote]::Ready($t) }
Try-It 'updates: find' { param($t) [ITToolbox.Updates]::Find($t, $x) }
Try-It 'updates: history' { param($t) [ITToolbox.Updates]::History($t, $x) }
Try-It 'updates: drivers' { param($t) [ITToolbox.Updates]::DriverTable($t) }
Try-It 'scheduled job: result' { param($t) [ITToolbox.Remote]::Planned($t, 'none') }
Try-It 'compare services' { param($t) $g = ($Y::Inventory | Where-Object Item1 -eq Services).Item2; $g.Invoke($t) }
