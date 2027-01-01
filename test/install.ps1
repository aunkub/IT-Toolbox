# รันใน container ต่อจาก remote.ps1: ติดตั้ง อัปเดต ย้อนกลับ และ Windows Update ที่เครื่อง host
param([string]$Computer, [string]$User)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; $bad = 0
$null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe'); $Ins = [ITToolbox.Installer]; $x = New-Object ITToolbox.Ctx
function At($h) { $o = New-Object ITToolbox.Target; $o.Host = $h; $o.User = $User; $o.Pass = $env:PW; $o }
$t = At $Computer
function T($n, [scriptblock]$do) { $c = [Diagnostics.Stopwatch]::StartNew(); try { "ok    $n  $(& $do)  [$([int]$c.Elapsed.TotalSeconds) s]" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)`n$($e.StackTrace)" } }
function Fails($part, [scriptblock]$do) { try { $null = & $do } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; if ($e.Message -notlike "*$part*") { throw "wrong message: $($e.Message)" }; return }; throw "should fail: $part" }
function Eq($a, $b, $what) { if ("$a" -ne "$b") { throw "$what`: got '$a', want '$b'" } }
function Ver($name) { @([ITToolbox.Apps]::List($t) | Where-Object Name -eq $name | ForEach-Object Version) -join ',' }
function Pkg($f, $a = '') { [ITToolbox.Package]::Read("C:\w\pkg\$f", $false, $a, $x) }
function Look($p) { $Ins::Look($t, $p, $Ins::History(), $x) }
function Go($p, $on = @($t), $limit = 0) { $c = New-Object 'Collections.Generic.List[ITToolbox.Installer+Check]'; foreach ($o in $on) { $c.Add((New-Object 'ITToolbox.Installer+Check')) }; $r = $Ins::All([ITToolbox.Target[]]@($on), $c, $p, $limit, $x); if (@($on).Count -eq 1 -and $r[0].Item2) { throw $r[0].Item2 }; $r }
function Back($name, $only = $false) { $h = $Ins::History(); $d = $h | Where-Object { $_.Name -eq $name -and !$_.Undone } | Select-Object -First 1; if (!$d) { throw "no $name in history" }; $Ins::Undo($t, $d, $h, $only, $x) }

T 'msi: look then install' { $p = Pkg 'app1.msi'; Eq $p.Product 'ITTB App' 'product'; Eq $p.Version '1.0.0' 'version'; if ($p.Signer -notlike 'ไม่มีลายเซ็น*') { throw $p.Signer }; $k = Look $p; Eq $k.Back 'ถอนออก' 'back'; Eq (Ver 'ITTB App') '' 'looking installs nothing'; $r = Go $p; Eq (Ver 'ITTB App') '1.0.0' 'version'; $r[0].Item1 }
T 'msi: same version is skipped' { $k = Look (Pkg 'app1.msi'); Eq $k.Skip $true 'skip'; $k.After }
T 'msi: upgrade' { $p = Pkg 'app2.msi'; $k = Look $p; Eq $k.Now '1.0.0' 'now'; Eq $k.Back 'ถอนแล้วลง 1.0.0 คืน' 'back'; $r = Go $p; Eq (Ver 'ITTB App') '2.0.0' 'version'; $r[0].Item1 }
T 'msi: older one is refused by the installer' { Fails 'ตัวติดตั้งแจ้งรหัส 1603' { Go (Pkg 'app1.msi') }; Eq (Ver 'ITTB App') '2.0.0' 'version' }
T 'msi: roll back to the old version' { $r = Back 'ITTB App'; Eq (Ver 'ITTB App') '1.0.0' 'version'; $r }
T 'msi: roll back the first install' { $r = Back 'ITTB App'; Eq (Ver 'ITTB App') '' 'version'; Fails 'no ITTB App' { Back 'ITTB App' }; $r }
T 'exe: quiet command is known' { Eq ([ITToolbox.Package]::Guess('C:\w\pkg\exe1.exe')) '/S' 'nsis'; if (Test-Path C:\w\pkg\inno.exe) { Eq ([ITToolbox.Package]::Guess('C:\w\pkg\inno.exe')) '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' 'inno' } else { throw 'no inno file' }; Fails 'คำสั่งติดตั้งแบบเงียบ' { Pkg 'exe1.exe' } }
T 'exe: install, upgrade, roll back, remove' {
  $null = Go (Pkg 'exe1.exe' '/S'); Eq (Ver 'ITTB Exe') '1.0.0' 'first'; $p = Pkg 'exe2.exe' '/S'; $k = Look $p; Eq $k.Now '1.0.0' 'now'; $r = Go $p; Eq (Ver 'ITTB Exe') '2.0.0' 'second'
  $first = $Ins::History() | Where-Object { $_.Name -eq 'ITTB Exe' -and $_.To -eq '1.0.0' }; Fails 'ไม่ใช่ 1.0.0' { $Ins::Undo($t, $first, $Ins::History(), $false, $x) }; $b = Back 'ITTB Exe'; Eq (Ver 'ITTB Exe') '1.0.0' 'back'; $null = Go $p; $only = Back 'ITTB Exe' $true; Eq (Ver 'ITTB Exe') '' 'only remove'; "$($r[0].Item1) / $b / $only"
}
T 'exe: failures are told apart' { Fails 'ตัวติดตั้งแจ้งรหัส 5' { Go (Pkg 'exebad.exe' '/S') }; Fails 'ไม่มีโปรแกรมใดเพิ่ม' { Go (Pkg 'exenone.exe' '/S') } }
T 'no old installer: only removing is offered' { $null = Go (Pkg 'exe1.exe' '/S'); $null = Go (Pkg 'exe2.exe' '/S'); Remove-Item "$env:ProgramData\ITToolbox\Packages\files\*" -Recurse; Fails 'ทำได้เฉพาะถอนออก' { Back 'ITTB Exe' }; Eq (Ver 'ITTB Exe') '2.0.0' 'untouched'; $r = Back 'ITTB Exe' $true; Eq (Ver 'ITTB Exe') '' 'removed'; $r }
T 'folder with companion files' { $p = [ITToolbox.Package]::Read('C:\w\pkg\app1.msi', $true, '', $x); if ($p.Files.Files.Count -lt 5) { throw "$($p.Files.Files.Count) files" }; $null = Go $p; Eq (Ver 'ITTB App') '1.0.0' 'version'; Back 'ITTB App' }
T 'stops after too many failures' { $on = 1..8 | ForEach-Object { At "192.0.2.$_" }; $r = Go (Pkg 'exe1.exe' '/S') $on 1; $not = @($r | Where-Object { $_.Item2.Message -like 'ยังไม่ได้ทำ*' }).Count; if ($not -lt 3 -or $not -gt 7) { throw "$not not started" }; "$not of 8 not started" }
T 'a wrong domain password is tried once, not on every machine' { # บัญชีของเครื่องนี้แทนบัญชีโดเมน เพราะเครื่องทดสอบไม่มีโดเมน
  $pw = 'Aa1!' + [guid]::NewGuid().ToString('N'); $null = New-LocalUser labdom -Password (ConvertTo-SecureString $pw -AsPlainText -Force); [ITToolbox.Target]::Home = $env:COMPUTERNAME
  function Try1($user, $pass) { $on = [ITToolbox.Target[]]@(1..6 | ForEach-Object { $o = At "192.0.2.$_"; $o.User = $user; $o.Pass = $pass; $o }); @((Go (Pkg 'exe1.exe' '/S') $on 0) | ForEach-Object { $_.Item2.Message }) }
  function Wrong { ([adsi]"WinNT://$env:COMPUTERNAME/labdom,user").BadPasswordAttempts.Value }
  try {
    $m = Try1 "$env:COMPUTERNAME\labdom" 'wrong'; if (@($m -like 'โดเมนไม่รับชื่อผู้ใช้*1326*').Count -ne 6) { throw "$m" }; Eq (Wrong) 1 'attempts'
    $m = Try1 "$env:COMPUTERNAME\labdom" $pw; if (@($m -like 'ติดต่อไม่ได้*').Count -ne 6) { throw "$m" }; $m = Try1 'ELSEWHERE\labdom' 'wrong'; if (@($m -like 'ติดต่อไม่ได้*').Count -ne 6) { throw "other domain: $m" }
    Disable-LocalUser labdom; $m = Try1 "$env:COMPUTERNAME\labdom" $pw; if ($m[0] -notlike '*1331*') { throw $m[0] }
  } finally { [ITToolbox.Target]::Home = $null; Remove-LocalUser labdom }; 'one attempt for 6 machines'
}
T 'signatures' {
  $p = [ITToolbox.Package]::Read('C:\w\pkg\signed.exe', $false, '/x', $x); if (!$p.Trusted -or $p.Signer -ne 'ลงลายเซ็นโดย .NET (ตรวจแล้วถูกต้อง)') { throw $p.Signer }
  $b = [IO.File]::ReadAllBytes('C:\w\pkg\signed.exe'); $b[$b.Length / 2] = $b[$b.Length / 2] -bxor 255; [IO.File]::WriteAllBytes('C:\w\changed.exe', $b); Fails 'ถูกแก้ไขหลังจาก' { [ITToolbox.Package]::Read('C:\w\changed.exe', $false, '/x', $x) }; $p.Signer
}
T 'every step is in the log' { $a = [ITToolbox.Audit]::Read($x); Eq $a.Item2 '' 'chain'; $r = @($a.Item1.Rows | Where-Object { $_['ทำอะไร'] -in 'ติดตั้งโปรแกรม', 'ย้อนกลับโปรแกรม' }); if ($r.Count -lt 15) { throw "$($r.Count) rows" }; if (Get-ChildItem "$env:ProgramData\ITToolbox" -Recurse -File | Where-Object Length -lt 1MB | Select-String -SimpleMatch $env:PW -List) { throw 'password on disk' }; "$($r.Count) rows" }
T 'windows update: find, install, history' {
  $f = [ITToolbox.Updates]::Find($t, $x); $l = @($f.Item1); $s = $l | Where-Object Name -like '*Security Intelligence*' | Select-Object -First 1; $n = "$($l.Count) offered; $($f.Item2)"
  if ($s) { $p = New-Object 'Collections.Generic.List[ITToolbox.Upd]'; $p.Add($s); $r = [ITToolbox.Updates]::Install($t, $p, $x).Rows[0]
    if ($r['รายละเอียดผล'] -like '*ไม่เสนอรายการนี้แล้ว*') { $s = @([ITToolbox.Updates]::Find($t, $x).Item1) | Where-Object Name -like '*Security Intelligence*' | Select-Object -First 1; if (!$s) { return "$n; installed by Windows itself meanwhile" }; $p.Clear(); $p.Add($s); $r = [ITToolbox.Updates]::Install($t, $p, $x).Rows[0] } # Defender ออกรุ่นใหม่วันละหลายครั้ง รายการจึงอาจถูกแทนที่ระหว่างสองขั้น
    $n += "; $($r['ผล']) $($r['รายการ']) $($r['รายละเอียดผล'])"; if ($r['ผล'] -ne 'สำเร็จ') { throw $n } } else { $n += '; no definition update to install' }
  $h = [ITToolbox.Updates]::History($t, $x); if (!$h.Rows.Count -or !$h.Rows[0]['เมื่อ'].Year) { throw 'no history' }; "$n; $($h.Rows.Count) in history"
}
function New1($was) { [ITToolbox.Later]::All() | Where-Object { $_.Id -notin $was } } # งานที่เพิ่งตั้ง ไม่ปนกับงานที่ค้างจากข้อที่ไม่ผ่าน
function Plan($p, $from, $minutes, $boot = $false) { $was = @([ITToolbox.Later]::All() | ForEach-Object Id); $w = New-Object ITToolbox.When; $w.From = [DateTime]::UtcNow.AddMinutes($from); $w.Until = $w.From.AddMinutes($minutes); $w.Reboot = $boot; $null = [ITToolbox.Later]::Install($t, $p, (New-Object 'ITToolbox.Installer+Check'), $w, $x); New1 $was }
function RunNow($l) { $null = [ITToolbox.Wmi]::Start($t, "schtasks.exe /run /tn \ITToolbox\later-$($l.Id)"); Start-Sleep 12 }
function Done($l, $max) { for ($i = 0; $i -lt $max -and !$l.Over; $i++) { Start-Sleep 1; $l.Fetch($t, $x) }; if (!$l.Over) { $s = $l.State; try { $l.Cancel($t, $x) } catch { }; throw "still $s after $max s" }; $l.State }
T 'schedule: never starts outside the window, and can be cancelled' {
  $l = Plan (Pkg 'app1.msi') 120 60; RunNow $l; $l.Fetch($t, $x); Eq $l.State 'รอเวลา' 'too early'; Eq (Ver 'ITTB App') '' 'not installed'; $l.Cancel($t, $x)
  $l = Plan (Pkg 'app1.msi') -120 60; RunNow $l; $l.Fetch($t, $x); Eq $l.State 'รอเวลา' 'too late for today'; Eq (Ver 'ITTB App') '' 'not installed'; $l.Cancel($t, $x); if (Get-ChildItem "$($t.Root)\ProgramData\ITToolbox\Planned") { throw 'files left' }
}
T 'schedule: starts by itself, then result and rollback' { $l = Plan (Pkg 'app1.msi') 0.75 30; Eq (Done $l 150) 'สำเร็จ' $l.Text; Eq (Ver 'ITTB App') '1.0.0' 'version'; "$($l.Text) / $(Back 'ITTB App')"; Eq (Ver 'ITTB App') '' 'back' }
T 'schedule: a machine that was off at the start still makes it' { $l = Plan (Pkg 'exe1.exe' '/S') -4 30; Eq (Done $l 200) 'สำเร็จ' $l.Text; Eq (Ver 'ITTB Exe') '1.0.0' 'version'; $l.Text }
T 'schedule: restart is asked for only when needed' { $l = Plan (Pkg 'exeboot.exe' '/S') 0.75 30 $true; $s = Done $l 150; for ($i = 0; $i -lt 20 -and !(Test-Path C:\w\abort.txt); $i++) { $null = [ITToolbox.Wmi]::Start($t, 'cmd.exe /c shutdown /a && echo stopped > C:\w\abort.txt'); Start-Sleep 1 }; Eq $s 'สำเร็จ' $l.Text; if (!(Test-Path C:\w\abort.txt)) { throw "no restart was waiting: $($l.Text)" }; $null = Back 'ITTB Exe' $true; $l.Text }
T 'schedule: a run that was cut off is not repeated' { $l = Plan (Pkg 'app1.msi') -1 30; Set-Content "$($t.Root)\ProgramData\ITToolbox\Planned\$($l.Id)\begun" ''; Fails 'เริ่มทำไปแล้ว' { $l.Cancel($t, $x) }; RunNow $l; Eq (Done $l 30) 'ไม่สำเร็จ' 'state'; Eq (Ver 'ITTB App') '' 'untouched'; $l.Text }
T 'schedule: windows update installs for real' {
  $null = [ITToolbox.Wmi]::Start($t, '"C:\Program Files\Windows Defender\MpCmdRun.exe" -RemoveDefinitions -All'); Start-Sleep 25; $u = @([ITToolbox.Updates]::Find($t, $x).Item1) | Where-Object Name -like '*Security Intelligence*' | Select-Object -First 1; if (!$u) { throw 'no definition update offered' }
  $p = New-Object 'Collections.Generic.List[ITToolbox.Upd]'; $p.Add($u); $w = New-Object ITToolbox.When; $w.From = [DateTime]::UtcNow.AddSeconds(10); $w.Until = $w.From.AddMinutes(30); $was = @([ITToolbox.Later]::All() | ForEach-Object Id); $null = [ITToolbox.Later]::Update($t, $p, $null, $w, $x); $l = New1 $was; Eq (Done $l 600) 'สำเร็จ' $l.Text; $l.Text
}
T 'schedule: windows update that is no longer offered' { $u = New-Object ITToolbox.Upd; $u.Name = 'ittb'; $u.Uid = 'none'; $p = New-Object 'Collections.Generic.List[ITToolbox.Upd]'; $p.Add($u); $w = New-Object ITToolbox.When; $w.From = [DateTime]::UtcNow.AddSeconds(10); $w.Until = $w.From.AddMinutes(30); $was = @([ITToolbox.Later]::All() | ForEach-Object Id); $null = [ITToolbox.Later]::Update($t, $p, $null, $w, $x); $l = New1 $was; Eq (Done $l 400) 'ไม่สำเร็จ' 'state'; if ($l.Text -notlike '*ไม่เสนอรายการนี้แล้ว*') { throw $l.Text }; $l.Text }
T 'update store: this container downloads, the other machine only receives' {
  $St = [ITToolbox.Store]; $St::Spare = 1; $null = $St::Use('C:\w\store', $false, $x); $m = $St::Look($t); Eq $m.Win 'Windows Server 2022' 'read the other machine'; $s = $St::Newest($St::Search([string[]]@($m.Win), $m.Arch, $x)) | Where-Object Kind -eq $St::Net; $null = $St::Fetch($s, $x)
  $all = $St::List($St::Root, $x); $k = $St::Plan($t, $all, (New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'), $x); if (!$k.Skip -and !$k.Pack) { throw 'no plan' }
  $f = New-Object 'ITToolbox.Installer+Check'; $f.Pack = $St::Pack($all, $x); $r = $Ins::Put($t, (New-Object ITToolbox.Package), $f, $x, $null) # ส่งแม้เครื่องอาจมีแล้ว เพื่อทดสอบการส่งและรันจริง
  $w = New-Object ITToolbox.When; $w.From = [DateTime]::UtcNow.AddSeconds(20); $w.Until = $w.From.AddMinutes(30); $was = @([ITToolbox.Later]::All() | ForEach-Object Id); $null = [ITToolbox.Later]::Install($t, (New-Object ITToolbox.Package), $f, $w, $x); $l = New1 $was; Eq (Done $l 600) 'สำเร็จ' $l.Text; "$($m.Build).$($m.Rev) needs: $($k.After) / now: $r / planned: $($l.Text)"
}
T 'old Windows: reported as not supported, not as a failure' {
  $k = 'HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full'; $g = New-Object ITToolbox.Reg $t; $now = $g.Dword($k.Substring(5), 'Release'); function Rel($v) { $null = [ITToolbox.Wmi]::Start($t, "reg add `"$k`" /v Release /t REG_DWORD /d $v /f"); Start-Sleep 3; Eq $g.Dword($k.Substring(5), 'Release') $v 'release' }
  try { Rel 394802; try { $null = Look (Pkg 'app1.msi'); throw 'accepted' } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; Eq $e.GetType().Name 'Unsupported' $e.Message }; $null = [ITToolbox.Sys]::GetHealth($t) } finally { Rel $now }; $null = Look (Pkg 'app1.msi'); $e.Message
}
T 'windows update: a refused rollback says why' { Fails 'DISM' { [ITToolbox.Updates]::Undo($t, "kb`tPackage_for_ittb~0~amd64~~1.0", $x) } }
T 'nothing left on the other machine' { $d = "$($t.Root)\ProgramData\ITToolbox\Deploy"; if ($l = Get-ChildItem $d, "$($t.Root)\ProgramData\ITToolbox\Planned") { throw "left: $l" }; $a = (Get-Acl (Split-Path $d)).Access | ForEach-Object { $_.IdentityReference.Value }; if (@($a | Where-Object { $_ -notmatch 'SYSTEM|Administrators' }).Count) { throw "$a" }; "$a" }
T 'no file share: checked before install, and a planned job is not taken for gone' { # ท้ายสุด เพราะปิดแชร์ C$ ชั่วคราว
  $l = Plan (Pkg 'app1.msi') 120 60
  $null = [ITToolbox.Wmi]::Start($t, 'cmd.exe /c net share C$ /delete /y'); Start-Sleep 3; try { Fails 'เข้าแชร์*รหัส 67' { Look (Pkg 'app1.msi') }; Fails 'เข้าแชร์' { $l.Fetch($t, $x) }; Fails 'เข้าแชร์' { $l.Cancel($t, $x) } } finally { $null = [ITToolbox.Wmi]::Start($t, 'cmd.exe /c net share C$=C:\ /grant:Administrators,FULL') } # ไม่ระบุ =C:\ จะแค่แสดงแชร์, ไม่ระบุ /grant จะได้สิทธิ์แค่อ่าน
  for ($i = 0; $i -lt 30 -and -not (Test-Path $t.Root); $i++) { Start-Sleep 1 }; Eq (Look (Pkg 'app1.msi')).Back 'ถอนออก' 'works again'
  $l = @([ITToolbox.Later]::All() | Where-Object Id -eq $l.Id)[0]; Eq $l.State 'รอเวลา' 'kept'; $l.Fetch($t, $x); Eq $l.State 'รอเวลา' 'still there'; $l.Cancel($t, $x); if (Get-ChildItem "$($t.Root)\ProgramData\ITToolbox\Planned") { throw 'left behind' }
}
exit $bad
