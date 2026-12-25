# ตรวจกับ Windows จริง: จำนวนกฎ Firewall ตรงกับที่ Windows รายงาน และเก็บกวาดสิ่งตกค้างได้ครบทุกชนิด (ใช้ใน CI เท่านั้น)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$null = [Reflection.Assembly]::LoadFrom("$env:ProgramFiles\ITToolbox\ITToolbox.exe")
$me = New-Object ITToolbox.Target; $x = New-Object ITToolbox.Ctx; $bad = 0
function T($n, [scriptblock]$do) { try { "ok    $n  $(& $do)" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)" } }

T 'firewall rules match Windows' {
  $sw = [Diagnostics.Stopwatch]::StartNew(); $r = [ITToolbox.Sys]::FirewallRules($me, [ITToolbox.Sys]::Firewall($me).Item1, $x); $ms = $sw.ElapsedMilliseconds
  $w = @(Get-NetFirewallRule -Enabled True); if ($r.Rows.Count -ne $w.Count) { throw "app $($r.Rows.Count) windows $($w.Count)" }
  $a = @($r.Rows | ForEach-Object { $_['ชื่อกฎ'] } | Sort-Object); $b = @($w.DisplayName | Sort-Object); $d = @(Compare-Object $a $b); if ($d.Count -gt 4) { throw "names differ: $($d[0..5] | Out-String)" }
  $in = @($r.Select("[ทิศทาง]='ขาเข้า' AND [การทำงาน]='อนุญาต'")).Count; $win = @($w | Where-Object { $_.Direction -eq 'Inbound' -and $_.Action -eq 'Allow' }).Count; if ($in -ne $win) { throw "inbound allow app $in windows $win" }
  "$($r.Rows.Count) rules, $in inbound allow, $($d.Count) names differ, $ms ms"
}

$demo = 'ITTB Deep Demo'; $dir = "$env:ProgramFiles\$demo"; $u = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$demo"; $com = '{' + [guid]::NewGuid() + '}'; $other = "$env:SystemDrive\Users\ittbother\AppData\Roaming\$demo"
New-Item -ItemType Directory -Force $dir, $other, "$env:ProgramData\$demo" | Out-Null; Copy-Item "$env:WINDIR\System32\whoami.exe" "$dir\app.exe"
New-Item $u -Force | Out-Null; Set-ItemProperty $u DisplayName "$demo 2.0"; Set-ItemProperty $u DisplayIcon "$dir\app.exe,0"; Set-ItemProperty $u UninstallString 'cmd.exe /c exit' # ไม่ลงทะเบียน InstallLocation เหมือนโปรแกรมจำนวนมาก
New-Service ittbdemo -BinaryPathName "`"$dir\app.exe`"" | Out-Null
Register-ScheduledTask ittbdemo -Action (New-ScheduledTaskAction "$dir\app.exe") | Out-Null
New-NetFirewallRule -DisplayName ittbdemo -Program "$dir\app.exe" -Direction Inbound -Action Allow | Out-Null
$keys = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\ittbdemo.exe", "HKLM:\SOFTWARE\Classes\CLSID\$com\InprocServer32", "HKLM:\SOFTWARE\Classes\WOW6432Node\CLSID\$com\InprocServer32"
foreach ($k in $keys) { New-Item $k -Force -Value "$dir\app.exe" | Out-Null }
Set-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce ittbdemo "`"$dir\app.exe`""
$s = (New-Object -ComObject WScript.Shell).CreateShortcut("$env:ProgramData\Microsoft\Windows\Start Menu\Programs\zz ittb.lnk"); $s.TargetPath = "$dir\app.exe"; $s.Save()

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
  $still = @($dir, $other, "$env:ProgramData\$demo") + $keys | Where-Object { Test-Path -LiteralPath $_ }
  if (Get-NetFirewallRule -DisplayName ittbdemo -ErrorAction SilentlyContinue) { $still += 'firewall rule' }; if (Get-ScheduledTask ittbdemo -ErrorAction SilentlyContinue) { $still += 'task' }; if (Get-Service ittbdemo -ErrorAction SilentlyContinue) { $still += 'service' }
  if ($still) { throw "still there: $still" }
  "`n      removed $($left.Count) in one pass, $(@(Get-ChildItem $bak).Count) backups, scan $ms ms"
}
exit $bad
