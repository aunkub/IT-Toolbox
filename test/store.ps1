# คลังอัปเดต: ค้นหาและดาวน์โหลดจริงจาก Microsoft แล้วเก็บ ย้าย และส่งติดตั้ง; ใช้ใน CI เท่านั้น เพราะสร้างแชร์และติดตั้งอัปเดต
param($Exe)
$ErrorActionPreference = 'Stop'; [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$null = [Reflection.Assembly]::LoadFrom($Exe); $me = New-Object ITToolbox.Target; $x = New-Object ITToolbox.Ctx; $bad = 0; $St = [ITToolbox.Store]
function T($n, [scriptblock]$do) { $sw = [Diagnostics.Stopwatch]::StartNew(); try { "ok    $n  $(& $do)  [$([int]$sw.Elapsed.TotalSeconds)s]" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)  $($_.ScriptStackTrace -replace '\s+', ' ')" } }
function Fails($part, [scriptblock]$do) { try { $null = & $do } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; if ($e.Message -notlike "*$part*") { throw "wrong message: $($e.Message)" }; return "`n      refused: $($e.Message -replace '\s+', ' ')" }; throw "should fail: $part" }
function Left($d) { @(Get-ChildItem $d -Recurse -Force -File | ForEach-Object FullName) }
$big = [bool]$env:STORE_OS; $drive = 'C:\ittb store'; $real = 'C:\ittb-share'; $share = "\\$env:COMPUTERNAME\ittb-store"
$null = New-Item -ItemType Directory -Force $real; $null = New-SmbShare -Name ittb-store -Path $real -FullAccess Everyone

T 'location: refused' { Fails 'ของระบบ' { $St::Use('C:\Windows\Temp', $false, $x) }; Fails 'ไม่พบไดรฟ์' { $St::Use('Q:\updates', $false, $x) }; Fails 'ใช้ \\' { $St::Use("\\$env:COMPUTERNAME\no-such-share", $false, $x) }
  $null = New-Item -ItemType Directory C:\ittb-ro; $null = New-SmbShare -Name ittb-ro -Path C:\ittb-ro -ReadAccess Everyone; Fails 'สิทธิ์เขียน' { $St::Use("\\$env:COMPUTERNAME\ittb-ro", $false, $x) }; Remove-SmbShare ittb-ro -Force }
T 'location: folder on a drive' { $St::Spare = 1; $m = $St::Use("$drive\", $false, $x); if ($St::Root -ne $drive) { throw $St::Root }; if (Left $drive) { throw 'test file left' }; $m }
T 'search every Windows version' {
  $script:found = $St::Search($St::Wins, 'x64', $x); $script:best = $St::Newest($found); foreach ($w in $St::Wins) { $b = @($best | Where-Object Win -eq $w); "`n      $w`: $(@($found | Where-Object Win -eq $w).Count) found; $(($b | ForEach-Object { "$($_.Label) $($_.Date.ToString('yyyy-MM-dd')) $([int]($_.Bytes / 1MB)) MB" }) -join '; ')" }
  $none = @($St::Wins | Where-Object { $w = $_; !($best | Where-Object { $_.Win -eq $w -and $_.Kind -eq $St::Os }) }); if ($none) { throw "no monthly update for $($none -join ', ')" }
}
T 'search for arm64' { $r = $St::Search([string[]]@('Windows 11 25H2', 'Windows 11 24H2'), 'arm64', $x); if (@($r | Where-Object Arch -ne arm64) -or !@($r)) { throw 'wrong list' }; "$(@($r).Count) found" }
$net = $best | Where-Object { $_.Win -eq 'Windows Server 2019' -and $_.Kind -eq $St::Net }
T 'download' {
  $m = $St::Fetch($net, $x); $l = @($St::List($St::Root, $x)); if ($l.Count -ne 1) { throw "$($l.Count) in the store" }; foreach ($i in $l[0].Files) { if (!$i.Version -or !$i.Pack) { throw "$($i.Name) has no version" }; "`n      $($i.Name) = $($i.Pack) $($i.Version)" }
  if ($l[0].Files.Count -ne 2) { throw "$($l[0].Files.Count) files, Server 2019 needs one for 4.7.2 and one for 4.8" }; $again = $St::Fetch($net, $x); if ($again -notlike '*มีในคลังแล้ว*') { throw $again }; "$m"
}
T 'same file for another version is not downloaded twice' {
  $o = $best | Where-Object { $_.Win -eq 'Windows 10 1809' -and $_.Kind -eq $St::Net }; $say = New-Object 'Collections.Generic.List[string]'; $y = New-Object ITToolbox.Ctx; $y.Say = { param($m) $say.Add($m) }; $free = (Get-PSDrive C).Free; $null = $St::Fetch($o, $y); if ($say -like 'ดาวน์โหลด*') { throw 'downloaded again' }
  $used = $free - (Get-PSDrive C).Free; $l = @($St::List($St::Root, $x)); if ($l.Count -ne 2) { throw "$($l.Count)" }; $St::Drop(($l | Where-Object Win -eq $o.Win)); $l = @($St::List($St::Root, $x)); if ($l.Count -ne 1) { throw 'the other one is gone' }; "used $([int]($used / 1MB)) MB"
}
T 'stop during a download' {
  $c = New-Object Threading.CancellationTokenSource; $y = New-Object ITToolbox.Ctx; $y.Ct = $c.Token; $c.CancelAfter(4000); $o = $best | Where-Object { $_.Win -eq 'Windows Server 2016' -and $_.Kind -eq $St::Os }; $n = (Left $St::Root).Count
  try { $null = $St::Fetch($o, $y); throw 'finished?' } catch { if ("$($_.Exception.InnerException.GetType().Name)" -ne 'OperationCanceledException') { throw } }; if ((Left $St::Root).Count -ne $n) { throw 'files left' }; 'nothing left'
}
T 'too little free space' { $St::Spare = 9999; try { Fails 'พื้นที่ของคลังไม่พอ' { $St::Fetch(($best | Where-Object { $_.Win -eq 'Windows Server 2022' -and $_.Kind -eq $St::Net }), $x) } } finally { $St::Spare = 1 } }
T 'disk fills up while downloading' { # ดิสก์เสมือน 60 MB และบอกขนาดเป็น 0 เพื่อข้ามการตรวจพื้นที่ก่อน
  "create vdisk file=C:\ittb.vhd maximum=60 type=fixed`nselect vdisk file=C:\ittb.vhd`nattach vdisk`ncreate partition primary`nformat fs=ntfs quick`nassign letter=V" | Set-Content C:\dp.txt -Encoding ascii; $null = diskpart /s C:\dp.txt
  $o = $best | Where-Object { $_.Win -eq 'Windows Server 2022' -and $_.Kind -eq $St::Net }; $size = $o.Bytes
  try { $St::Spare = 0; $null = $St::Use('V:\updates', $false, $x); $o.Bytes = 0; Fails 'เขียนลงคลังไม่ได้' { $St::Fetch($o, $x) }; if ($l = Left V:\updates) { throw "left $l" } } finally { $o.Bytes = $size; $St::Spare = 1; $null = $St::Use($drive, $false, $x); "select vdisk file=C:\ittb.vhd`ndetach vdisk" | Set-Content C:\dp.txt -Encoding ascii; $null = diskpart /s C:\dp.txt }
}
T 'move to a share' { $m = $St::Use($share, $true, $x); $l = @($St::List($St::Root, $x)); if ($l.Count -ne 1 -or !$l[0].Dir.StartsWith($share)) { throw "$($l.Count) $($l.Dir)" }; if (Left $drive) { throw 'old files still there' }; $m }
T 'the same folder by its share name and by its drive: nothing is lost' { $n = (Left $real).Count; $null = $St::Use($real, $true, $x); if ((Left $real).Count -ne $n -or @($St::List($St::Root, $x)).Count -ne 1) { throw 'files lost' }; $null = $St::Use($share, $true, $x); if ((Left $real).Count -ne $n) { throw 'files lost on the way back' }; "$n files stay" }
T 'folder with Thai letters and spaces' { $th = 'C:\คลัง อัปเดต (ทดสอบ)'; $null = $St::Use($th, $true, $x); $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $l.Add(@($St::List($th, $x))[0]); $p = $St::Pack($l, $x); $null = $St::Use($share, $true, $x); if (Left $th) { throw 'files left' }; "$($p.Files.Files.Count) files" }
T 'no internet' { $was = [Net.WebRequest]::DefaultWebProxy; [Net.WebRequest]::DefaultWebProxy = New-Object Net.WebProxy '127.0.0.1:9'; try { Fails 'ต่อคลังของ Microsoft ไม่ได้' { $St::Search([string[]]@('Windows Server 2025'), 'x64', $x) } } finally { [Net.WebRequest]::DefaultWebProxy = $was } }
$proxy = { param($port, $cuts, $after, $dead) # ทางผ่าน https ที่ตัดการเชื่อมต่อหลังส่งไป $after ไบต์ ครบ $cuts ครั้งแล้วปล่อยผ่าน; $dead = ตัดครั้งเดียวแล้วไม่รับอีกเลย
  $l = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback), $port; $l.Start(); $box = [hashtable]::Synchronized(@{ n = $cuts })
  while ($true) { $c = $l.AcceptTcpClient(); if ($dead -and $box.n -lt $cuts) { $c.Close(); continue }; $p = [PowerShell]::Create().AddScript({ param($c, $box, $after)
      $s = $c.GetStream(); $h = ''; while (!$h.EndsWith("`r`n`r`n")) { if (($k = $s.ReadByte()) -lt 0) { return }; $h += [char]$k }; $to = ($h -split ' ')[1] -split ':'; $u = New-Object Net.Sockets.TcpClient $to[0], ([int]$to[1]); $r = $u.GetStream(); $ok = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`n`r`n"); $s.Write($ok, 0, $ok.Length); $null = $s.CopyToAsync($r)
      $b = New-Object byte[] 65536; $sum = 0; while (($n = $r.Read($b, 0, $b.Length)) -gt 0) { $s.Write($b, 0, $n); $sum += $n; if ($sum -gt $after -and $box.n -ne 0) { $box.n--; break } }; $c.Close(); $u.Close() }).AddArgument($c).AddArgument($box).AddArgument($after); $null = $p.BeginInvoke() }
}
function Cut($port, $cuts, $dead, [scriptblock]$do) { $j = Start-Job $proxy -ArgumentList $port, $cuts, 15MB, $dead; $was = [Net.WebRequest]::DefaultWebProxy; try { for ($i = 0; $i -lt 100; $i++) { try { (New-Object Net.Sockets.TcpClient '127.0.0.1', $port).Close(); break } catch { Start-Sleep -Milliseconds 200 } }; [Net.WebRequest]::DefaultWebProxy = New-Object Net.WebProxy "127.0.0.1:$port"; & $do } finally { [Net.WebRequest]::DefaultWebProxy = $was; Stop-Job $j; Remove-Job $j -Force } }
$cut = $best | Where-Object { $_.Win -eq 'Windows Server 2022' -and $_.Kind -eq $St::Net }; $say = New-Object 'Collections.Generic.List[string]'; $y = New-Object ITToolbox.Ctx; $y.Say = { param($m) if ($m -like '*จะต่อจาก*') { $say.Add($m) } }
T 'download cut three times goes on from where it was' { Cut 18081 3 $false { $m = $St::Fetch($cut, $y); if ($say.Count -ne 3) { throw "$($say.Count) cuts: $($say -join ' / ')" }; $St::Drop(($St::List($St::Root, $x) | Where-Object Win -eq $cut.Win)); "$m; $($say -join ' / ')" } }
T 'download cut for good is refused' { $say.Clear(); $n = (Left $real).Count; $r = Cut 18082 1 $true { Fails 'การดาวน์โหลดขาดกลางทาง' { $St::Fetch($cut, $y) } }; if ($say.Count -ne 10) { throw "$($say.Count) tries" }; if ((Left $real).Count -ne $n) { throw 'files left' }; $r }
T 'program killed during a download' {
  $o = 'Windows Server 2022'; $job = Start-Job -ArgumentList $Exe, $o { param($e, $w) [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; $null = [Reflection.Assembly]::LoadFrom($e); $S = [ITToolbox.Store]; $x = New-Object ITToolbox.Ctx; $i = $S::Newest($S::Search([string[]]@($w), 'x64', $x)) | Where-Object { $_.Kind -eq $S::Os }; $null = $S::Fetch($i, $x) }
  $kid = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$PID and Name='powershell.exe'").ProcessId; for ($i = 0; $i -lt 600 -and !(Get-ChildItem $real -Directory -Filter .new-*); $i++) { Start-Sleep -Milliseconds 200 }; $kid | ForEach-Object { Stop-Process $_ -Force -ErrorAction SilentlyContinue }; $said = "$($job.State) $($job.ChildJobs[0].JobStateInfo.Reason)"; Remove-Job $job -Force
  $half = @(Get-ChildItem $real -Directory -Filter .new-*); if (!$half) { throw "was not downloading: $said" }; if (@($St::List($St::Root, $x)).Count -ne 1) { throw 'half an update is listed' }; $half | ForEach-Object { $_.LastWriteTime = (Get-Date).AddDays(-2) }; $null = $St::List($St::Root, $x); if (Get-ChildItem $real -Directory -Filter .new-*) { throw 'half files stay' }; 'cleaned next day'
}
T 'two programs use one store at the same time' {
  $jobs = 1..2 | ForEach-Object { Start-Job -ArgumentList $Exe { param($e) [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; $null = [Reflection.Assembly]::LoadFrom($e); $S = [ITToolbox.Store]; $x = New-Object ITToolbox.Ctx; $i = $S::Newest($S::Search([string[]]@('Windows Server 2022'), 'x64', $x)) | Where-Object { $_.Kind -eq $S::Net }; try { $S::Fetch($i, $x) } catch { "said: $($_.Exception.InnerException.Message)" } } }
  $r = $jobs | Wait-Job | Receive-Job; $jobs | Remove-Job; $l = @($St::List($St::Root, $x) | Where-Object Win -eq 'Windows Server 2022'); if ($l.Count -ne 1) { throw "$($l.Count) listed: $($r -join ' / ')" }; $one = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $one.Add($l[0]); $null = $St::Pack($one, $x); $St::Drop($l[0]); "$($r -join ' / ')"
}
T 'share disappears while downloading' {
  $j = Start-Job { Start-Sleep 3; Remove-SmbShare ittb-store -Force }; $o = $best | Where-Object { $_.Win -eq 'Windows Server 2016' -and $_.Kind -eq $St::Os }; try { Fails 'เขียนลงคลังไม่ได้' { $St::Fetch($o, $x) } } catch { if ("$_" -notlike '*ไม่ตรงกับต้นฉบับ*') { throw }; 'the download was cut short: refused' } finally { $null = Wait-Job $j; Remove-Job $j; $null = New-SmbShare -Name ittb-store -Path $real -FullAccess Everyone }
  $l = @($St::List($St::Root, $x)); if ($l.Count -ne 1) { throw "$($l.Count) in the store" }; Get-ChildItem $real -Directory -Filter .new-* | ForEach-Object { $_.LastWriteTime = (Get-Date).AddDays(-2) }; $null = $St::List($St::Root, $x); if (Get-ChildItem $real -Directory -Filter .new-*) { throw 'half files stay' }; 'half files are cleaned'
}
$s = @($St::List($St::Root, $x))[0]; function Pack($i) { $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $l.Add($i); , $St::Pack($l, $x) }
T 'changed file is refused' { $p = "$($s.Dir)\$($s.Files[0].Name)"; $b = [IO.File]::ReadAllBytes($p); $b[$b.Length - 5000] = $b[$b.Length - 5000] -bxor 1; Copy-Item $p C:\keep.msu; [IO.File]::WriteAllBytes($p, $b); try { Fails 'ลายเซ็น' { Pack $s } } finally { Copy-Item C:\keep.msu $p -Force } }
T 'swapped file is refused' { $p = "$($s.Dir)\$($s.Files[0].Name)"; Copy-Item "$($s.Dir)\$($s.Files[1].Name)" $p -Force; try { Fails 'ไม่ตรงกับตอนที่เก็บ' { Pack $s } } finally { Copy-Item C:\keep.msu $p -Force } } # ลายเซ็นถูกต้องแต่คนละไฟล์
T 'bring in files' {
  $in = 'C:\x-arm64-ndp48'; $null = New-Item -ItemType Directory -Force $in; $l = @($s.Files | ForEach-Object { Copy-Item "$($s.Dir)\$($_.Name)" $in; "$in\$($_.Name)" }); $St::Drop($s); Fails 'เลือกรุ่น Windows เอง' { $St::Import($l, '', $x) }; $m = $St::Import($l, 'Windows Server 2019', $x); $n = @($St::List($St::Root, $x)); if ($n[0].Kind -ne $St::Net -or $n[0].Files.Count -ne 2 -or $n[0].Arch -ne 'x64') { throw "$($n[0].Kind) $($n[0].Files.Count) $($n[0].Arch)" }; $bare = Fails 'ใช้ได้เฉพาะไฟล์' { $St::Import(@('C:\kb5143899-x64\mine.msu'), 'Windows 11 25H2', $x) }
  Set-Content C:\windows10.0-kb9999999-x64_a.msu 'not an update'; Fails 'ลายเซ็น' { $St::Import(@('C:\windows10.0-kb9999999-x64_a.msu'), 'Windows Server 2019', $x) }; Fails 'ใช้ได้เฉพาะไฟล์' { $St::Import(@('C:\keep.msu'), '', $x) }; $m
}
T 'a file that changes the Windows version is refused, and one kept by 1.6.0 is not installed' {
  $f = 'C:\Windows11.0-KB5121794-x64_a.msu'; Set-Content $f 'x'; $r = Fails 'เปลี่ยน Windows เป็นรุ่นใหม่' { $St::Import(@($f), 'Windows 11 25H2', $x) }; Fails 'เปลี่ยน Windows เป็นรุ่นใหม่' { $St::Import(@('C:\windows11.0-kb5143899-x64_a.msu', $f), 'Windows 11 25H2', $x) }
  $n = @($St::List($St::Root, $x))[0]; $d = "$($St::Root)\Windows 11 25H2 x64\KB5121794"; $null = New-Item -ItemType Directory -Force $d; Get-ChildItem $n.Dir -Filter *.msu | ForEach-Object { Copy-Item $_.FullName "$d\$($_.Name -replace 'kb\d+-', 'KB5121794-')" }; $i = [IO.File]::ReadAllText("$($n.Dir)\info.xml") -replace 'kb\d+-(?=x64)', 'KB5121794-'; foreach ($p in @('Kb', 'KB5121794'), @('Win', 'Windows 11 25H2'), @('Kind', $St::Os)) { $i = $i -replace "<$($p[0])>[^<]*<", "<$($p[0])>$($p[1])<" }; [IO.File]::WriteAllText("$d\info.xml", $i)
  $all = $St::List($St::Root, $x); $o = $all | Where-Object Kb -eq 'KB5121794'; if (!$o -or $o.Kind -ne $St::Jump) { throw "listed as $($o.Kind)" }; $w = New-Object 'ITToolbox.Store+Machine'; $w.Win = 'Windows 11 25H2'; $w.Arch = 'x64'; $w.Build = 26200; $w.Rev = 8000; if (@($St::Need($w, $all)).Count) { throw 'offered' }; $St::Drop($o); if (Test-Path $d) { throw 'not deleted' }; $r
}
T 'other Windows versions are left alone' { if ([Environment]::OSVersion.Version.Build -eq 17763) { return 'the stored update is for this machine: not asked' }; $all = $St::List($St::Root, $x); $d = New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'; Fails 'คลังยังไม่มีอัปเดตของ' { $St::Plan($me, $all, $d, $x) } }
$m = $St::Look($me); "this machine: $($m.Win) $($m.Arch) $($m.Build).$($m.Rev) .NET $($m.Net) pending $($m.Pending) $($m.Packs -join ' ')"
T 'install on this machine' {
  $r = $St::Newest($St::Search([string[]]@($m.Win), $m.Arch, $x)); $r | Where-Object { $big -or $_.Kind -ne $St::Os } | ForEach-Object { "`n      $($_.Label): $($St::Fetch($_, $x))" }
  $all = $St::List($St::Root, $x); $d = New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'; $c = $St::Plan($me, $all, $d, $x); "`n      now $($c.Now); needs: $($c.After); skip $($c.Skip)"; $o = $all | Where-Object { $_.Win -eq $m.Win -and $_.Kind -eq $St::Os }; if ($o -and !$o.Rev) { throw "no build number for $($o.Kb)" }; if ($o -and $m.Rev -ge $o.Rev -and $c.After -like "*$($o.Kb)*") { throw "offers $($o.Kb), which this machine has" }
  $mine = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $all | Where-Object Win -eq $m.Win | Sort-Object { $_.Kind -eq $St::Os } | ForEach-Object { $mine.Add($_) }; $c = New-Object 'ITToolbox.Installer+Check'; $c.Pack = $St::Pack($mine, $x) # ส่งทุกตัวแม้เครื่องมีแล้ว เพื่อทดสอบการส่งและการแปลผล
  "`n      $([ITToolbox.Installer]::Put($me, (New-Object ITToolbox.Package), $c, $x, $null) -replace "`n", '; ')"; if ($l = Get-ChildItem C:\ProgramData\ITToolbox -Recurse -Filter *.msu) { throw "left on the machine: $($l.FullName)" }
}
T 'delete' { $St::List($St::Root, $x) | ForEach-Object { $St::Drop($_) }; if (@($St::List($St::Root, $x)).Count) { throw 'still listed' }; if ($l = Left $real) { throw "left $l" } }
if ($bad) { "$bad failed"; exit 1 }
