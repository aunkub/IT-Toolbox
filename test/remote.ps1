# รันใน container: ใช้โค้ดของโปรแกรมอ่านข้อมูลจากเครื่อง host ผ่านเครือข่ายจริง
param([string]$Computer, [string]$User)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; $bad = 0
$null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe')
$t = New-Object ITToolbox.Target; $t.Host = $Computer; $t.User = $User; $t.Pass = $env:PW; $x = New-Object ITToolbox.Ctx
function T($n, [scriptblock]$do) { try { "ok    $n  $(& $do)" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)" } }
"local=$env:COMPUTERNAME remote=$Computer"
foreach ($i in [ITToolbox.Sys]::Inventory) { T "inventory $($i.Item1)" { "$($i.Item2.Invoke($t).Rows.Count) rows" } }
T 'name differs from this machine' { $n = [ITToolbox.Sys]::Inventory[0].Item2.Invoke($t).Rows[0][1]; if ($n -eq $env:COMPUTERNAME) { throw 'read the wrong machine' }; $n }
T 'connections' { "$([ITToolbox.Net]::TcpRows($t).Count) rows" }
T 'used ports' { "$([ITToolbox.Net]::UsedPorts($t, $x).Rows.Count) rows" }
T 'drivers' { $c = [Diagnostics.Stopwatch]::StartNew(); $r = [ITToolbox.Updates]::Drivers($t); $v = @($r | Where-Object Version).Count; if ($v -lt 20) { throw "$v with a version" }; "$v with a version, $($c.ElapsedMilliseconds) ms" }
T 'windows version' { $v = [ITToolbox.Sys]::Inventory[0].Item2.Invoke($t).Select("[รายการ]='เวอร์ชัน'")[0][1]; if ($v -ne '21H2 (10.0.20348)') { throw $v }; $v }
T 'firewall' { $r = [ITToolbox.Sys]::Firewall($t); "$($r.Item1.State -join ',') $($r.Item2)" }
T 'event log' { # [NullString]: PowerShell แปลง $null เป็น "" เมื่อส่งให้พารามิเตอร์ string
  $more = $false; $ev = [ITToolbox.EventReader]::Read($t, 'System', [NullString]::Value, 720, $true, $x, [ref]$more); $a = [ITToolbox.Logs]::Analyze($ev)
  if (!$ev.Count -or $a.Rows[0]['ข้อความล่าสุด'].Length -lt 10) { throw 'no message text' }; "$($ev.Count) events, $($a.Rows.Count) groups: $($a.Rows[0]['ข้อความล่าสุด'].Split("`n")[0])"
}
T 'firewall rules' { $r = [ITToolbox.Sys]::FirewallRules($t, [ITToolbox.Sys]::Firewall($t).Item1, $x); if ($r.Select("[ชื่อกฎ]='IT Toolbox remote'").Count -ne 4) { throw 'our 4 rules not listed' }; "$($r.Rows.Count) rules" }
T 'compare services' { $g = ([ITToolbox.Sys]::Inventory | Where-Object Item1 -eq Services).Item2; $r = [ITToolbox.Sys]::CompareServices($g.Invoke((New-Object ITToolbox.Target)), $g.Invoke($t), 'container', 'host'); $r.Item2 }
T 'share' { $t.ConnectShare(); $s = [ITToolbox.Disk]::Scan("$($t.Root)\lab", $x); if ($s.Files -ne 1) { throw "$($s.Files) files" }; $t.Root }
exit $bad
