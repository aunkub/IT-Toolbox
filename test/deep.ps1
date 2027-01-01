# ตรวจกับ Windows จริง: จำนวนกฎ Firewall ตรงกับที่ Windows รายงาน และเก็บกวาดสิ่งตกค้างได้ครบทุกชนิด (ใช้ใน CI เท่านั้น)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { cmd /v /c "start /b /wait /machine amd64 powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" & exit !errorlevel!"; exit $LASTEXITCODE } # โปรแกรมเป็น x64
$null = [Reflection.Assembly]::LoadFrom("$env:ProgramFiles\ITToolbox\ITToolbox.exe")
$me = New-Object ITToolbox.Target; $x = New-Object ITToolbox.Ctx; $bad = 0
function T($n, [scriptblock]$do) { try { "ok    $n  $(& $do)" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)" } }

T 'firewall rules match Windows' {
  for ($i = 0; $i -lt 3; $i++) { # Windows เพิ่มกฎเองระหว่างอ่านสองครั้งได้: ต่างจริงต้องต่างทุกครั้ง
    $sw = [Diagnostics.Stopwatch]::StartNew(); $r = [ITToolbox.Sys]::FirewallRules($me, [ITToolbox.Sys]::Firewall($me).Item1, $x); $ms = $sw.ElapsedMilliseconds; $w = @(Get-NetFirewallRule -Enabled True); if ($r.Rows.Count -eq $w.Count) { break }
  }
  if ($r.Rows.Count -ne $w.Count) { throw "app $($r.Rows.Count) windows $($w.Count)" }
  $a = @($r.Rows | ForEach-Object { $_['ชื่อกฎ'] } | Sort-Object); $b = @($w.DisplayName | ForEach-Object { if ($_ -match '^@\{([^_?]+)_') { $Matches[1] } else { $_ } } | Sort-Object); <# Windows คืน @{แพ็กเกจ?ms-resource} เมื่อแอปนั้นไม่อยู่แล้ว ส่วนโปรแกรมแสดงชื่อแพ็กเกจแทน #> $d = @(Compare-Object $a $b); if ($d.Count -gt 4) { throw "names differ: $($d[0..5] | Out-String)" }
  $in = @($r.Select("[ทิศทาง]='ขาเข้า' AND [การทำงาน]='อนุญาต'")).Count; $win = @($w | Where-Object { $_.Direction -eq 'Inbound' -and $_.Action -eq 'Allow' }).Count; if ($in -ne $win) { throw "inbound allow app $in windows $win" }
  "$($r.Rows.Count) rules, $in inbound allow, $($d.Count) names differ, $ms ms"
}

T 'every IP address is shown' {
  $t = ([ITToolbox.Sys]::Inventory | Where-Object { $_.Item1 -eq 'เครือข่าย' }).Item2.Invoke($me); $a = @($t.Rows | ForEach-Object { $_['IP'] -split ', ' } | Where-Object { $_ -like '*.*' } | Sort-Object); $w = @(Get-NetIPAddress -AddressFamily IPv4 -AddressState Preferred | Where-Object IPAddress -notlike '127.*' | ForEach-Object IPAddress | Sort-Object)
  if ("$a" -ne "$w") { throw "app $a | Windows $w" }; ($t.Rows | ForEach-Object { "$($_['การ์ด']) $($_['Subnet'])" }) -join ' · '
}

foreach ($root in 'C:', '\\localhost\C$') { T "junk cleaning does not follow a folder swapped for a link ($root)" {
  $d = 'C:\ittbjunk'; $v = 'C:\ittbvictim'; New-Item -ItemType Directory -Force "$d\tmp\sub\empty", $v | Out-Null; $old = [datetime]'2020-01-01'
  1..800 | ForEach-Object { foreach ($p in "$d\tmp\sub\$_.dat", "$v\$_.dat") { [IO.File]::WriteAllText($p, 'x'); [IO.File]::SetLastWriteTime($p, $old); [IO.File]::SetCreationTime($p, $old) } }; [IO.File]::WriteAllText("$d\tmp\ro.dat", 'x'); [IO.File]::SetLastWriteTime("$d\tmp\ro.dat", $old); [IO.File]::SetCreationTime("$d\tmp\ro.dat", $old); [IO.File]::SetAttributes("$d\tmp\ro.dat", 'ReadOnly')
  $y = New-Object ITToolbox.Ctx; $script:swap = $true; $y.Say = [Action[string]] { if ($script:swap) { $script:swap = $false; Rename-Item "$d\tmp\sub" gone; cmd /c mklink /J "$d\tmp\sub" $v | Out-Null } } # โปรแกรมเรียก Say เมื่อลบครบ 500 ไฟล์
  $i = New-Object ITToolbox.CleanItem 't', $true, '', 'ittbjunk\tmp'; $r = [ITToolbox.Disk]::Clean($root, $i, 1, $true, $y); $n = @(Get-ChildItem $v).Count; $s = $script:swap; cmd /c rmdir "$d\tmp\sub"
  $r2 = [ITToolbox.Disk]::Clean($root, $i, 1, $true, $x); $left = @(Get-ChildItem "$d\tmp" -Recurse -File).Count; Remove-Item $d, $v -Recurse -Force # ครั้งที่สองไม่มีใครสลับ: ต้องลบได้หมด
  if ($s) { throw 'the folder was never swapped' }; if ($n -ne 800) { throw "$(800 - $n) files outside were deleted" }; if ($left -or $r2.Item3) { throw "$left files left, $($r2.Item3) skipped in a normal run" }; "first run $($r.Item2) deleted $($r.Item3) skipped, second $($r2.Item2)"
} }

T 'monthly task runs in every month' {
  foreach ($day in 15, 28, 29, 30, 31) {
    $p = New-Object ITToolbox.Plan; $p.Name = 'ittbmonth'; $p.Exe = 'cmd.exe'; $p.Args = '/c exit'; $p.Kind = 3; $p.AsSystem = $true; $p.Start = [datetime]::new((Get-Date).Year + 1, 1, $day, 8, 0, 0); [ITToolbox.Sched]::Create($p)
    $s = New-Object -ComObject Schedule.Service; $s.Connect(); $months = @(); foreach ($t in $s.GetFolder('\ITToolbox').GetTask('ittbmonth').Definition.Triggers) { foreach ($m in 1..12) { if ($t.MonthsOfYear -band (1 -shl ($m - 1))) { $months += $m; $last = [datetime]::DaysInMonth(2027, $m); if ($t.RunOnLastDayOfMonth -ne ($day -gt $last) -or !$t.RunOnLastDayOfMonth -and $t.DaysOfMonth -ne (1 -shl ($day - 1))) { throw "day $day month $m" } } } }
    [ITToolbox.Sched]::Delete('ittbmonth'); if ("$($months | Sort-Object)" -ne "$(1..12)") { throw "day $day runs in months $months" }
  }; 'days 15, 28, 29, 30, 31'
}

T 'a cancelled tool lets go of its file' { $f = "$env:TEMP\ittb-held.bin"; Set-Content $f 1; $c = New-Object Threading.CancellationTokenSource; $y = New-Object ITToolbox.Ctx; $y.Ct = $c.Token; $c.CancelAfter(15000); $said = ''
  try { $null = [ITToolbox.Updates].GetMethod('Tool', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, [object[]]@('WindowsPowerShell\v1.0\powershell.exe', "-NoProfile -Command `"`$h=[IO.File]::Open('$f','Open','Read','None'); Set-Content '$f.on' 1; Start-Sleep 60`"", $y.PSObject.BaseObject)) } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; $said = $e.GetType().Name }; [IO.File]::Delete($f); if (!(Test-Path "$f.on")) { throw 'the tool never held the file' }; Remove-Item "$f.on"; if ($said -ne 'OperationCanceledException') { throw "said $said" } }
T 'this machine does not sleep while a job runs' { $in = [ITToolbox.Util]::Awake([Func[string]]{ (powercfg /requests | Out-String) }); $out = powercfg /requests | Out-String; $me = [Diagnostics.Process]::GetCurrentProcess().MainModule.ModuleName; if ($in -notlike "*$me*") { throw "not asked: $in" }; if ($out -like "*$me*") { throw "still asked: $out" } }
T 'events that cannot be read are skipped and counted' {
  $f = "$env:TEMP\ittb.evtx"; 1..3 | ForEach-Object { for ($i = 0; $i -lt 5; $i++) { cmd /c "eventcreate /L Application /T ERROR /SO ittbtest /ID $_ /D `"test $_`" >nul 2>&1"; if (!$LASTEXITCODE) { break }; Start-Sleep 1 } }; $global:LASTEXITCODE = 0 <# Windows ปฏิเสธเป็นบางครั้งตอนสร้าง source ใหม่ #>; wevtutil epl Application $f "/q:*[System[Provider[@Name='ittbtest']]]" /ow:true; $more = $false
  $h = [ITToolbox.EventReader].GetField('TestBad', 'NonPublic,Static'); $script:n = 0; $h.SetValue($null, [Func[bool]] { $script:n++; $script:n -in 1, 3, 4, 5 }) # รายการแรกพลาดครั้งเดียวแล้วอ่านได้ รายการที่สองอ่านไม่ได้เลย
  try { $e = [ITToolbox.EventReader]::Read($me, 'Application', $f, 0, $true, $x, [ref]$more) } finally { $h.SetValue($null, $null); Remove-Item $f }
  if ("$($e.Id)" -ne '3 1 0') { throw "ids $($e.Id)" }; $m = $e[2].Message.Invoke(); if ($m -notlike 'อ่านไม่ได้ 1 รายการ*') { throw $m }; $m
}

T 'changed files: folders that cannot be read are counted' {
  $d = 'C:\ittbdeny'; New-Item -ItemType Directory -Force "$d\no" | Out-Null; Set-Content "$d\a.txt" x; Set-Content "$d\no\b.txt" x; icacls "$d\no" /deny '*S-1-1-0:(RD)' | Out-Null
  try { $r = [ITToolbox.Disk]::Changes($d, (Get-Date).AddHours(-1), (Get-Date).AddMinutes(1), '', $x) } finally { icacls "$d\no" /remove:d '*S-1-1-0' | Out-Null; Remove-Item $d -Recurse }; if ($r.Item1.Rows.Count -ne 1 -or $r.Item3 -ne 1) { throw "$($r.Item1.Rows.Count) files, $($r.Item3) skipped" }; '1 file, 1 folder skipped'
}

T 'previous versions' {
  $d = 'C:\ittbver'; $f = "$d\doc.txt"; New-Item -ItemType Directory -Force $d | Out-Null; Set-Content $f 'good'; (Get-Item $f).LastWriteTime = '2026-01-02 03:04:05'
  $s = Invoke-CimMethod Win32_ShadowCopy -MethodName Create -Arguments @{ Volume = 'C:\'; Context = 'ClientAccessible' }; if ($s.ReturnValue) { throw "shadow copy $($s.ReturnValue)" }
  Set-Content $f 'broken'; $v = [ITToolbox.Disk]::Versions($f); if ($v.Item1.Rows.Count -ne 1) { throw "$($v.Item1.Rows.Count) versions, $($v.Item2) snapshots" }
  $r = $v.Item1.Rows[0]; $side = [ITToolbox.Disk]::Restore($r['_src'], $f, $r['แก้ไขเมื่อ'], $false, ''); if ((Get-Content $side) -ne 'good' -or (Get-Content $f) -ne 'broken') { throw 'copy beside is wrong' }
  $bak = "$d\bak"; New-Item -ItemType Directory $bak | Out-Null; $null = [ITToolbox.Disk]::Restore($r['_src'], $f, $r['แก้ไขเมื่อ'], $true, $bak); if ((Get-Content $f) -ne 'good' -or (Get-Content "$bak\doc.txt") -ne 'broken') { throw 'overwrite is wrong' }
  Remove-Item $f; if ([ITToolbox.Disk]::Versions($f).Item1.Rows.Count -ne 1) { throw 'deleted file has no version' }
  Get-CimInstance Win32_ShadowCopy | Where-Object ID -eq $s.ShadowID | Remove-CimInstance; "$side"
}

$demo = 'ITTB Deep Demo'; $dir = "$env:ProgramFiles\$demo"; $u = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$demo"; $com = '{' + [guid]::NewGuid() + '}'; $other = "$env:SystemDrive\Users\ittbother\AppData\Roaming\$demo"
New-Item -ItemType Directory -Force $dir, $other, "$env:ProgramData\$demo" | Out-Null; Copy-Item "$env:WINDIR\System32\whoami.exe" "$dir\app.exe"
New-Item $u -Force | Out-Null; Set-ItemProperty $u DisplayName "$demo 2.0"; Set-ItemProperty $u DisplayIcon "$dir\app.exe,0"; Set-ItemProperty $u UninstallString 'cmd.exe /c exit' # ไม่ลงทะเบียน InstallLocation เหมือนโปรแกรมจำนวนมาก
New-Service ittbdemo -BinaryPathName "`"$dir\app.exe`"" | Out-Null
Register-ScheduledTask ittbdemo -Action (New-ScheduledTaskAction "$dir\app.exe") | Out-Null
foreach ($d in 'Inbound', 'Outbound') { New-NetFirewallRule -DisplayName ittbdemo -Program "$dir\app.exe" -Direction $d -Action Allow | Out-Null }
$keys = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\ittbdemo.exe", "HKLM:\SOFTWARE\Classes\CLSID\$com\InprocServer32", "HKLM:\SOFTWARE\Classes\WOW6432Node\CLSID\$com\InprocServer32"
foreach ($k in $keys) { New-Item $k -Force -Value "$dir\app.exe" | Out-Null }
Set-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce ittbdemo "`"$dir\app.exe`""; Set-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce ittbdemo2 "`"$dir\app.exe`""
$menu = "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\$demo"; New-Item -ItemType Directory -Force $menu | Out-Null; $s = (New-Object -ComObject WScript.Shell).CreateShortcut("$menu\zz ittb.lnk"); $s.TargetPath = "$dir\app.exe"; $s.Save()

T 'uninstall leftovers' {
  $all = [ITToolbox.Apps]::List($me); $a = $all | Where-Object Name -eq "$demo 2.0"; $rest = New-Object 'Collections.Generic.List[ITToolbox.App]'; $all | Where-Object Name -ne "$demo 2.0" | ForEach-Object { $rest.Add($_) }
  Remove-Item $u # ตัวถอนของโปรแกรมลบแค่รายการนี้
  $sw = [Diagnostics.Stopwatch]::StartNew(); $left = [ITToolbox.Apps]::Leftovers($a, $rest, $x); $ms = $sw.ElapsedMilliseconds
  $left | ForEach-Object { "`n      [$(if ($_.Sure) { 'x' } else { ' ' })] $($_.Kind)  $($_.Path)" }
  $foreign = @($left | Where-Object { "$($_.Path)" -notmatch 'ittb' -and $_.Path -notlike "*$com*" -and $_.Kind -ne 'กฎ Firewall' }); if ($foreign) { throw "not ours: $($foreign.Path)" }
  foreach ($k in 'โฟลเดอร์', 'Registry', 'เริ่มอัตโนมัติ', 'Service', 'งานตามเวลา', 'กฎ Firewall', 'Shortcut') { if (!($left | Where-Object Kind -eq $k)) { throw "missed $k" } }
  if (!($left | Where-Object Path -eq $other)) { throw 'missed the other user profile' }
  $bak = "$env:TEMP\ittbbak"; New-Item -ItemType Directory -Force $bak | Out-Null
  foreach ($l in $left) { try { [ITToolbox.Apps]::Remove($l, $bak) } catch { throw "$($l.Kind) $($l.Path): $($_.Exception.InnerException.Message)" } }
  $saved = (Get-ChildItem $bak -Filter *.reg | Get-Content -Raw) -join ''; $rules = @($left | Where-Object Kind -eq 'กฎ Firewall'); if ($rules.Count -lt 2) { throw "$($rules.Count) firewall rules" }
  foreach ($n in @($rules.Path) + 'ittbdemo', 'ittbdemo2') { if (!$saved.Contains("`"$n`"=")) { throw "no backup of $n" } }
  $still = @($dir, $other, "$env:ProgramData\$demo", $menu) + $keys | Where-Object { Test-Path -LiteralPath $_ }
  if (Get-NetFirewallRule -DisplayName ittbdemo -ErrorAction SilentlyContinue) { $still += 'firewall rule' }; if (Get-ScheduledTask ittbdemo -ErrorAction SilentlyContinue) { $still += 'task' }; if (Get-Service ittbdemo -ErrorAction SilentlyContinue) { $still += 'service' }
  if ($still) { throw "still there: $still" }
  "`n      removed $($left.Count) in one pass, $(@(Get-ChildItem $bak).Count) backups, scan $ms ms"
}
exit $bad
