# รันใน container: ใช้โค้ดของโปรแกรมอ่านข้อมูลจากเครื่อง host ผ่านเครือข่ายจริง
param([string]$Computer, [string]$User)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; $bad = 0
$null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe')
$t = New-Object ITToolbox.Target; $t.Host = $Computer; $t.User = $User; $t.Pass = $env:PW; $x = New-Object ITToolbox.Ctx
function T($n, [scriptblock]$do) { try { "ok    $n  $(& $do)" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)" } }
"local=$env:COMPUTERNAME remote=$Computer $([Threading.Thread]::CurrentThread.GetApartmentState())" # MTA เหมือนงานเบื้องหลังของโปรแกรม
foreach ($i in [ITToolbox.Sys]::Inventory) { T "inventory $($i.Item1)" { $c = [Diagnostics.Stopwatch]::StartNew(); "$($i.Item2.Invoke($t).Rows.Count) rows, $($c.ElapsedMilliseconds) ms" } }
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
T 'firewall rules' { $c = [Diagnostics.Stopwatch]::StartNew(); $r = [ITToolbox.Sys]::FirewallRules($t, [ITToolbox.Sys]::Firewall($t).Item1, $x); if ($r.Select("[ชื่อกฎ]='IT Toolbox remote'").Count -ne 4) { throw 'our 4 rules not listed' }; $odd = $r.Select("[ชื่อกฎ] LIKE '@*'"); if ($odd.Count) { throw "$($odd.Count) names not readable: $($odd[0][0])" }; "$($r.Rows.Count) rules, $($c.ElapsedMilliseconds) ms" }
T 'compare services' { $g = ([ITToolbox.Sys]::Inventory | Where-Object Item1 -eq Services).Item2; $r = [ITToolbox.Sys]::CompareServices($g.Invoke((New-Object ITToolbox.Target)), $g.Invoke($t), 'container', 'host'); $r.Item2 }
T 'share' { $t.ConnectShare(); $s = [ITToolbox.Disk]::Scan("$($t.Root)\lab", $x); if ($s.Files -ne 1) { throw "$($s.Files) files" }; $t.Root }
T 'share follows the account' { # บัญชีที่ไม่ใช่ผู้ดูแลต้องไม่ได้ใช้ session ของบัญชีก่อนหน้า
  $o = New-Object ITToolbox.Target; $o.Host = $Computer; $o.Pass = $env:PW; $o.User = $User -replace 'labadmin', 'labother'
  $o.ConnectShare(); if ([IO.Directory]::Exists($t.Root)) { throw 'still the old account' }; $t.ConnectShare(); if (![IO.Directory]::Exists($t.Root)) { throw 'not back' }; 
  $o.User = ''; $said = ''; try { $o.ConnectShare() } catch { $said = $_.Exception.InnerException.Message }; if ($said -notlike '*ที่ใส่ไว้ก่อนหน้า*') { throw "blank: $said" }; $t.ConnectShare(); if (![IO.Directory]::Exists($t.Root)) { throw 'not back after blank' }
  # หน้าตั้งเวลาลองใหม่เองเฉพาะปัญหาเครือข่าย รหัสผิดต้องไม่ถูกลองซ้ำ
  $kind = { param($o, $do) try { & $do $o; 'none' } catch { $_.Exception.InnerException.GetType().Name } }; $o.User = $User; $o.Pass = 'wrong'; $a = & $kind $o { param($o) $o.ConnectShare() }; $o.Host = '192.0.2.1'; $b = & $kind $o { param($o) [ITToolbox.Groups]::Reach($o, 445) }
  if ("$a $b" -ne 'UserError Offline') { throw "kinds: $a $b" }; $cut, $denied = 0x80070040, 0x8007052E | ForEach-Object { [ITToolbox.Offline]::Is([Exception](New-Object IO.IOException 'x', $_)) }; if (!$cut -or $denied) { throw "dropped: $cut, denied: $denied" }; $t.ConnectShare(); if (![IO.Directory]::Exists($t.Root)) { throw 'not back after wrong password' }
}
T 'machine lost while reading: told soon, not after 15 minutes' {
  $try = { param($m, $wait) $f = [Delegate]::CreateDelegate([Func[bool]], $wait, 'WaitOne'); try { [ITToolbox.Wmi].GetMethod('Watch').MakeGenericMethod([bool]).Invoke($null, [object[]]@($m.PSObject.BaseObject, $f.PSObject.BaseObject, 200)) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "$($e.GetType().Name): $($e.Message)" } }
  $o = New-Object ITToolbox.Target; $o.Host = '192.0.2.1'; $c = [Diagnostics.Stopwatch]::StartNew(); $s = & $try $o (New-Object Threading.ManualResetEvent $false); $n = [int]$c.Elapsed.TotalSeconds; if ($s -notlike 'Offline:*ขาดการติดต่อ*' -or $n -gt 30) { throw "$s $n s" }
  $c.Restart(); $a = & $try $t (New-Object Threading.CancellationTokenSource 3000).Token.WaitHandle; if ($a -ne $true -or $c.ElapsedMilliseconds -lt 2500) { throw "slow but alive: $a $($c.ElapsedMilliseconds) ms" }; "$s ($n s)" # เครื่องที่ช้าแต่ยังตอบต้องรอจนได้ผล
}
T 'one registry value costs one question to the machine' { # โปรแกรมเคยอ่านการ์ดเครือข่ายใหม่ทุกค่า ทำให้ช้า 7 เท่า จึงเทียบกับการถามตรงบนเครื่องเดียวกัน
  $f = [ITToolbox.Wmi].GetField('_in', 'NonPublic,Static'); $r = New-Object ITToolbox.Reg $t; $p = $r.GetType().GetField('_p', 'NonPublic,Instance').GetValue($r); $k = 'SOFTWARE\Microsoft\Windows NT\CurrentVersion'; $v = $r.Str($k, 'ProductName'); $c = [Diagnostics.Stopwatch]::StartNew()
  1..100 | ForEach-Object { $a = $p.GetMethodParameters('GetStringValue'); $a['hDefKey'] = [uint32]2147483650; $a['sSubKeyName'] = $k; $a['sValueName'] = 'ProductName'; $raw = $p.InvokeMethod('GetStringValue', $a, $null)['sValue'] }; $one = $c.ElapsedMilliseconds
  $f.SetValue($null, $true); $c.Restart(); 1..100 | ForEach-Object { $null = $r.Str($k, 'ProductName') }; $ours = $c.ElapsedMilliseconds; $f.SetValue($null, $false); if (!$v -or $v -ne $raw -or $ours -gt 2 * $one + 200) { throw "'$v' '$raw' ours $ours ms, direct $one ms" }; "ours $ours ms, direct $one ms for 100 values"
}
T 'wrong password stops at the first machine' { # เครื่องนี้อยู่นอกโดเมน จึงถามโดเมนไม่ได้: ต้องลองเครื่องเดียว ไม่ใช่ทุกเครื่อง
  $l = New-Object 'Collections.Generic.List[ITToolbox.Target]'; $d = New-Object ITToolbox.Target; $d.Host = '192.0.2.1'; $d.User = $User; $d.Pass = $env:PW; $l.Add($d); 1..5 | ForEach-Object { $l.Add($t) }; if ($m = $t.Refused($l)) { throw "right password: $m" }
  $w = New-Object 'Collections.Generic.List[ITToolbox.Target]'; 1..5 | ForEach-Object { $o = New-Object ITToolbox.Target; $o.Host = $Computer; $o.User = $User -replace 'labadmin', 'labother'; $o.Pass = 'wrong'; $w.Add($o) }; $m = $w[0].Refused($w); if ($m -notlike '*รหัส 1326*หยุดที่เครื่องแรก*') { throw "wrong password: $m" }; $w[0].User = 'labother'; if ($w[0].Refused($w)) { throw 'local account must not be stopped' }; $t.ConnectShare(); $m
}
T 'scan with a wrong password stops at the first machine' {
  $o = New-Object ITToolbox.Target; $o.User = $User -replace 'labadmin', 'labother'; $o.Pass = 'wrong'; $ip = [ITToolbox.Net]::ParseRange("$Computer, 192.0.2.1"); $m = ''; try { $null = [ITToolbox.Net]::Scan($ip, $true, $o, $x) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $m = $e.Message }; if ($m -notlike '*รหัส 1326*') { throw "wrong password: '$m'" }
  $o.User = $User; $o.Pass = $env:PW; $r = [ITToolbox.Net]::Scan($ip, $true, $o, $x); if ($r.Rows.Count -ne 1 -or $r.Rows[0]['ที่มาของ OS'] -ne 'WMI (แม่นยำ)') { throw "right password: $($r.Rows.Count) $($r.Rows[0]['ที่มาของ OS'])" }; $t.ConnectShare(); "$m | $($r.Rows[0]['ระบบปฏิบัติการ'])"
}
function Fails($part, [scriptblock]$do) { try { $null = & $do } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; if ($e.Message -notlike "*$part*") { throw "wrong message: $($e.Message)" }; return }; throw "should fail: $part" }
T 'send a folder' {
  $null = New-Item -ItemType Directory -Force 'C:\src\งาน 1\ว่าง', 'C:\src\งาน 1\sub'; $b = New-Object byte[] 30000001; (New-Object Random 7).NextBytes($b); [IO.File]::WriteAllBytes('C:\src\งาน 1\sub\big.bin', $b); Set-Content 'C:\src\งาน 1\a.txt' 'new'
  $script:p = [ITToolbox.Parcel]::Read('C:\src\งาน 1', $x); $r = $p.Deliver($t, 'C:\lab-in\new', $false, $x, $null); $to = "$($t.Root)\lab-in\new\งาน 1"
  foreach ($f in 'a.txt', 'sub\big.bin') { if ((Get-FileHash "$to\$f").Hash -ne (Get-FileHash "C:\src\งาน 1\$f").Hash) { throw $f } }; if (!(Test-Path "$to\ว่าง")) { throw 'empty folder' }; $r
}
T 'send asks before it overwrites' {
  $f = "$($t.Root)\lab-in\new\งาน 1\a.txt"; Set-Content $f 'mine'; Fails 'a.txt' { $p.Send($t, 'C:\lab-in\new', $false, $x, $null) }; if ((Get-Content $f) -ne 'mine') { throw 'written before it was agreed' }
  $null = $p.Send($t, 'C:\lab-in\new', $true, $x, $null); if ((Get-Content $f) -ne 'new') { throw 'not replaced' }; if (Get-ChildItem "$($t.Root)\lab-in" -Recurse -Force -Filter .ittb-*) { throw 'temporary files left' }
}
T 'send refuses' { Fails 'ของระบบ' { $p.Send($t, 'C:\Windows\Temp', $true, $x, $null) }; Fails 'เป็นลิงก์' { $p.Send($t, 'C:\lab-link\x', $true, $x, $null) }; Fails 'ไดรฟ์ Q:' { $p.Send($t, 'Q:\x', $true, $x, $null) } }
T 'machine that is off is known quickly' { $o = New-Object ITToolbox.Target; $o.Host = '192.0.2.1'; $c = [Diagnostics.Stopwatch]::StartNew(); Fails 'ติดต่อไม่ได้' { $p.Send($o, 'C:\x', $true, $x, $null) }; if ($c.Elapsed.TotalSeconds -gt 10) { throw "$($c.Elapsed)" }; "$($c.ElapsedMilliseconds) ms" }
function App($n) { $a = [ITToolbox.Apps]::List($t) | Where-Object Name -eq $n; if (!$a) { throw "no $n" }; $a }
foreach ($q in 'ITTB Msi', 'ITTB Quiet') { T "uninstall $q" { $a = App $q; $r = [ITToolbox.Apps]::RemoteUninstall($t, $a, $x); if ([ITToolbox.Apps]::List($t) | Where-Object Name -eq $q) { throw 'still installed' }; $r } }
T 'uninstall that the installer refuses' { $a = App 'ITTB Stuck'; Fails '1603' { [ITToolbox.Apps]::RemoteUninstall($t, $a, $x) }; $null = App 'ITTB Stuck' }
T 'uninstall without a quiet command' { Fails 'ไม่มีคำสั่งถอนแบบเงียบ' { [ITToolbox.Apps]::RemoteUninstall($t, (App 'ITTB Loud'), $x) } }
T 'nothing left behind' { if (Get-ChildItem "$($t.Root)\Windows\Temp" -Filter ittb-*) { throw 'log files left' } }
exit $bad
