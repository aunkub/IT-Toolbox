# รันที่ dc เป็น LAB\labadmin: ใช้โค้ดของโปรแกรมกับ LAB-PC ในโดเมนจริง
$ErrorActionPreference = 'Stop'; [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; Import-Module ActiveDirectory
function Say($s) { "$s" -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { Add-Content C:\OEM\log.txt "TRY $((Get-Date).ToString('HH:mm:ss')) $($_.TrimEnd())" -Encoding UTF8 } }
function Why($e) { $e = $e.Exception; while ($e.InnerException) { $e = $e.InnerException }; "$($e.GetType().Name): $($e.Message -replace '\s+', ' ')" }
function T($n, [scriptblock]$do) { $c = [Diagnostics.Stopwatch]::StartNew(); try { Say "ok    $n  $(& $do)  [$([int]$c.Elapsed.TotalSeconds) s]" } catch { Say "FAIL  $n  $(Why $_) $($_.ScriptStackTrace -replace '\s+', ' ')" } }
function Fails($part, [scriptblock]$do) { try { $null = & $do } catch { $m = Why $_; if ($m -notlike "*$part*") { throw "wrong message: $m" }; return $m }; throw "should fail: $part" }
$null = [Reflection.Assembly]::LoadFrom("$env:ProgramFiles\ITToolbox\ITToolbox.exe"); $x = New-Object ITToolbox.Ctx; $pw = 'Lab-' + 'Passw0rd!77'; $St = [ITToolbox.Store]; $Ins = [ITToolbox.Installer]
function At($h, $u = '', $p = '') { $o = New-Object ITToolbox.Target; $o.Host = $h; $o.User = $u; $o.Pass = $p; $o }
Say "tests as $(whoami) on $env:COMPUTERNAME"; $t = At 'LAB-PC'
try {
T 'the pc answers by name' { for ($i = 0; $i -lt 40; $i++) { try { [ITToolbox.Groups]::Reach($t, 445); break } catch { Start-Sleep 10 } }; [ITToolbox.Groups]::Reach($t, 445); [ITToolbox.Groups]::Reach($t, 135); ([Net.Dns]::GetHostAddresses('LAB-PC') | ForEach-Object IPAddressToString) -join ' ' }
for ($i = 0; $i -lt 30; $i++) { try { $b = $St::Look($t).Build; break } catch { Start-Sleep 10 } }; Say "build $b"; if ($b -ne 26300) { throw 'not 26H2, stop here' }
T 'scan the network' { $r = [ITToolbox.Net]::Scan([ITToolbox.Net]::ParseRange('10.77.0.0/24'), $true, (New-Object ITToolbox.Target), $x); if ($r.Rows.Count -ne 2) { throw "$($r.Rows.Count) machines" }; ($r.Rows | ForEach-Object { "`n      $($_['IP']) $($_['ชื่อเครื่อง']) | $($_['ระบบปฏิบัติการ']) | $($_['ที่มาของ OS']) | $($_['พอร์ตที่เปิด'])" }) -join '' }
foreach ($w in @('signed-in account'), @('LAB\labadmin'), @('labadmin@lab.test')) { T "read with $w" { $o = if ($w -like 'signed*') { $t } else { At 'LAB-PC' "$w" $pw }; $h = [ITToolbox.Sys]::GetHealth($o); $o.ConnectShare(); if (![IO.Directory]::Exists($o.Root)) { throw 'no share' }; "$($h.Name) $($h.Os)" } }
foreach ($i in [ITToolbox.Sys]::Inventory) { T "inventory $($i.Item1)" { "$($i.Item2.Invoke($t).Rows.Count) rows" } }
T 'firewall rules' { $f = [ITToolbox.Sys]::Firewall($t); $r = [ITToolbox.Sys]::FirewallRules($t, $f.Item1, $x); "$($f.Item1.State -join ',') $($r.Rows.Count) rules" }
T 'machine lost while reading' {
  Say 'cut the pc now'; $f = [ITToolbox.Sys]::Firewall($t).Item1; $end = (Get-Date).AddMinutes(15); $n = 0; $m = ''
  while (!$m -and (Get-Date) -lt $end) { $c = [Diagnostics.Stopwatch]::StartNew(); try { $null = [ITToolbox.Sys]::FirewallRules($t, $f, $x); $n++ } catch { $m = Why $_ } }
  if (!$m) { throw 'never lost' }; $s = [int]$c.Elapsed.TotalSeconds; if ($s -gt 120) { throw "told after $s s: $m" }
  for ($i = 0; $i -lt 60; $i++) { try { [ITToolbox.Groups]::Reach($t, 135); break } catch { Start-Sleep 5 } }; "read $n times, then told after $s s: $m"
}
T 'event log' { $more = $false; $ev = [ITToolbox.EventReader]::Read($t, 'System', [NullString]::Value, 24, $true, $x, [ref]$more); "$($ev.Count) events, $([ITToolbox.Logs]::Analyze($ev).Rows.Count) groups" }
T 'connections' { "$([ITToolbox.Net]::TcpRows($t).Count) rows; drivers $(@([ITToolbox.Updates]::Drivers($t)).Count)" }
T 'account without admin rights is told so' { $a = Fails 'สิทธิ์' { [ITToolbox.Sys]::GetHealth((At 'LAB-PC' 'LAB\labuser' $pw)) }; $o = At 'LAB-PC' 'LAB\labuser' $pw; $b = try { $o.ConnectShare(); "share open: $([IO.Directory]::Exists($o.Root))" } catch { Why $_ }; "$a / $b" }
$t = At 'LAB-PC' 'LAB\labadmin' $pw # หลังใช้บัญชีอื่น โปรแกรมให้ใส่บัญชีให้ชัดเจน
T 'a wrong password counts once in the domain for 6 machines' {
  $on = [ITToolbox.Target[]]@('LAB-PC', '10.77.0.2', '10.77.0.91', '10.77.0.92', '10.77.0.93', '10.77.0.94' | ForEach-Object { At $_ 'LAB\labwrong' 'nope' }); $r = [ITToolbox.Installer]::All($on, $(1..6 | ForEach-Object -Begin { $c = New-Object 'Collections.Generic.List[ITToolbox.Installer+Check]' } -Process { $c.Add((New-Object 'ITToolbox.Installer+Check')) } -End { , $c }), (New-Object ITToolbox.Package), 0, $x)
  $n = (Get-ADUser labwrong -Properties badPwdCount).badPwdCount; if ($n -ne 1) { throw "$n attempts; $($r[0].Item2.Message)" }; if (@($r | Where-Object { $_.Item2.Message -like '*1326*' }).Count -ne 6) { throw "$($r | ForEach-Object { $_.Item2.Message })" }; $r[0].Item2.Message
}
T 'account states are explained' {
  Set-ADDefaultDomainPasswordPolicy lab.test -LockoutThreshold 3 -LockoutDuration 00:30:00 -LockoutObservationWindow 00:30:00; Start-Sleep 2; $none = New-Object 'Collections.Generic.List[ITToolbox.Target]'; 1..4 | ForEach-Object { $null = (At 'LAB-PC' 'LAB\lablocked' 'nope').Refused($none) }
  foreach ($k in @('lablocked', 1909), @('labchange', 1907), @('laboff', 1331), @('labexpired', 1793), @('labhours', 1328)) { $m = (At 'LAB-PC' "LAB\$($k[0])" $pw).Refused($none); if ($m -notlike "*$($k[1])*") { throw "$($k[0]): '$m'" }; "`n      $m" }; if ($m = (At 'LAB-PC' 'LAB\labadmin' $pw).Refused($none)) { throw "good account: $m" }
}
T 'group: one machine off does not stop the others' { $on = [ITToolbox.Target[]]@((At 'LAB-PC'), (At '10.77.0.99'), (At $env:COMPUTERNAME)); $c = [Diagnostics.Stopwatch]::StartNew(); $r = foreach ($o in $on) { try { [ITToolbox.Groups]::Reach($o, 135); ([ITToolbox.Sys]::GetHealth($o)).Os } catch { Why $_ } }; if ($r[1] -notlike '*ติดต่อไม่ได้*') { throw $r[1] }; "$($r -join ' | ') in $($c.ElapsedMilliseconds) ms" }
T 'send files from a domain share' { Set-Content C:\IT-Store\hello.txt 'hi'; $p = [ITToolbox.Parcel]::Read("\\$env:COMPUTERNAME\IT-Store\hello.txt", $x); $r = $p.Deliver($t, 'C:\lab-in', $false, $x, $null); if ((Get-Content "$($t.Root)\lab-in\hello.txt") -ne 'hi') { throw 'not there' }; Remove-Item C:\IT-Store\hello.txt; $r }
T 'windows update without internet says why' { $f = [ITToolbox.Updates]::Find($t, $x); if (!$f.Item2) { throw 'no reason' }; $f.Item2 -replace '\s+', ' ' }
$m = $St::Look($t); Say "pc: $($m.Win) $($m.Arch) $($m.Build).$($m.Rev) pending $($m.Pending)"; function All { $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $St::List($St::Root, $x) | ForEach-Object { $l.Add($_) }; , $l }
function Plan { $c = $St::Plan($t, (All), (New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'), $x); Say "plan: now $($c.Now) | needs $($c.After) | skip $($c.Skip) | note $($c.Note)"; $c }
T 'store on a share for Domain Admins only' { $St::Spare = 1; $null = $St::Use("\\$env:COMPUTERNAME\IT-Store", $false, $x); foreach ($s in $St::Newest($St::Search([string[]]@($m.Win), $m.Arch, $x))) { "`n      $($s.Label): $($St::Fetch($s, $x))" } }
T 'group: check, then install from the store now' {
  $c = Plan; if ($c.Skip) { throw 'nothing to install' }; $f = [double](Get-WmiObject Win32_LogicalDisk -ComputerName LAB-PC -Filter "DeviceID='C:'").FreeSpace; $l = New-Object 'Collections.Generic.List[ITToolbox.Installer+Check]'; $l.Add($c)
  $r = $Ins::All([ITToolbox.Target[]]@($t), $l, $c.Pack, 1, $x)[0]; $a = [double](Get-WmiObject Win32_LogicalDisk -ComputerName LAB-PC -Filter "DeviceID='C:'").FreeSpace; if ($r.Item2) { throw $r.Item2 }; "$($r.Item1 -replace "`n", ' ; ') | disk -$([math]::Round(($f - $a) / 1GB, 1)) GB"
}
T 'asking again before the restart says to restart' { Fails 'รีสตาร์ต' { Plan } }
T 'restart' { $up = Get-Date; (Get-WmiObject Win32_OperatingSystem -ComputerName LAB-PC -EnableAllPrivileges).Win32Shutdown(6).ReturnValue
  $b = $up; for ($i = 0; $i -lt 200; $i++) { Start-Sleep 15; try { $b = [Management.ManagementDateTimeConverter]::ToDateTime((Get-WmiObject Win32_OperatingSystem -ComputerName LAB-PC -ErrorAction Stop).LastBootUpTime); if ($b -gt $up) { break } } catch { } }; if ($b -le $up) { throw 'did not restart' }; "back at $($b.ToString('HH:mm:ss'))"
}
T 'nothing is missing after the restart' { for ($i = 0; $i -lt 60; $i++) { try { $n = $St::Look($t); if (!$n.Pending) { break } } catch { }; Start-Sleep 15 }; $c = Plan; if ($c.After -and !$c.Skip) { throw 'still offers' }; if ($n.Rev -le $m.Rev) { throw "still $($n.Build).$($n.Rev)" }; if ($l = Get-ChildItem "$($t.Root)\ProgramData\ITToolbox" -Recurse -Filter *.msu) { throw "left $($l.FullName)" }; "$($m.Build).$($m.Rev) -> $($n.Build).$($n.Rev)" }
} catch { Say "FAIL tests $(Why $_) $($_.InvocationInfo.PositionMessage -replace '\s+', ' ')" }
New-Item C:\OEM\tests.done -Force | Out-Null
