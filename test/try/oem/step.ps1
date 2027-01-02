$ProgressPreference = 'SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; $share = '\\host.lan\Data'; $k = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
function Say($s) { Add-Content C:\OEM\log.txt "TRY $((Get-Date).ToString('HH:mm:ss')) $s" -Encoding UTF8; try { Copy-Item C:\OEM\log.txt "$share\log.txt" -Force -ErrorAction Stop } catch { } }
function Ver { $v = Get-ItemProperty $k; "$($v.ProductName) $($v.CurrentBuildNumber).$($v.UBR) $($v.InstallationType) NET=$((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release) free=$([math]::Round((Get-PSDrive C).Free/1GB,1))GB pending=$(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')" }
function Why($e) { $e = $e.Exception; while ($e.InnerException) { $e = $e.InnerException }; "$($e.GetType().Name): $($e.Message -replace '\s+', ' ')" }
function Next($n) { Set-Content C:\OEM\phase.txt $n; Say "restarting for phase $n"; Restart-Computer -Force; exit }
$way = (Get-Content C:\OEM\way.txt).Trim(); if ($way -like 'hang-*') { . C:\OEM\hang.ps1; exit }
$ph = if (Test-Path C:\OEM\phase.txt) { [int](Get-Content C:\OEM\phase.txt) } else { 0 }; if ($ph) { Start-Sleep 60 }; Say "way $way phase $ph $(Ver) $((Get-ItemProperty $k).DisplayVersion) $((Get-ItemProperty $k).EditionID)"
try {
  $null = [Reflection.Assembly]::LoadFrom('C:\OEM\ITToolbox.exe'); $U = [ITToolbox.Updates]; $St = [ITToolbox.Store]; $me = New-Object ITToolbox.Target; $x = New-Object ITToolbox.Ctx; $b = (Get-ItemProperty $k).CurrentBuildNumber
  function Hist { $U::History($me, $x).Rows | ForEach-Object { Say "  history $($_['ช่องทาง']) | $($_['รายการ']) | $($_['เปลี่ยนแปลง']) | $($_['ผล']) | undo $($_['ย้อนกลับได้']) | $($_['_undo'])" } }
  function Upds($a) { $r = New-Object 'Collections.Generic.List[ITToolbox.Upd]'; $a | ForEach-Object { if ($_) { $r.Add($_) } }; , $r }
  function Put($l) { $t = Get-Date; $r = $U::Install($me, $l, $x); $r.Rows | ForEach-Object { Say "install: $($_['ผล']) | $($_['รายการ']) | $($_['รายละเอียดผล'] -replace '\s+', ' ')" }; Say "took $([math]::Round(((Get-Date)-$t).TotalMinutes,1)) min $(Ver)" }
  $new5 = $St.GetMethod('Plan').GetParameters().Count -eq 5; function PlanIt($l, $go) { $d = New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'; if ($new5) { $St::Plan($me, $l, $d, $x, [bool]$go) } else { $St::Plan($me, $l, $d, $x) } } # $go = change the Windows version, only in the newer program
  function Diag {
    'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate', 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU', 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings', 'HKLM:\SYSTEM\Setup\LabConfig', 'HKLM:\SYSTEM\Setup\MoSetup' | Where-Object { Test-Path $_ } | ForEach-Object { $v = Get-ItemProperty $_; Say "  reg $_ $(($v.PSObject.Properties | Where-Object Name -notlike 'PS*' | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join ' ')" }
    Say "  secure boot $(try { Confirm-SecureBootUEFI } catch { 'no' }) tpm $((Get-Tpm).TpmReady)"; Get-Service wuauserv, UsoSvc, BITS, WaaSMedicSvc | ForEach-Object { Say "  service $($_.Name) $($_.Status) $($_.StartType)" }
    try { $q = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher(); foreach ($c in 'IsInstalled=0', "IsInstalled=0 and DeploymentAction='OptionalInstallation'") { Say "  ask [$c] $((@($q.Search($c).Updates) | ForEach-Object { $_.Title }) -join ' ; ')" } } catch { Say "  ask: $(Why $_)" }
  }
  function Events { # what Windows itself wrote about the restart and the update
    $since = (Get-Date).AddHours(-3); foreach ($q in @{LogName='Setup';StartTime=$since}, @{LogName='System';ProviderName='Microsoft-Windows-Kernel-Power','Microsoft-Windows-Kernel-Boot','EventLog','User32','Microsoft-Windows-WindowsUpdateClient','Microsoft-Windows-WER-SystemErrorReporting';StartTime=$since}) { Get-WinEvent -FilterHashtable $q -MaxEvents 25 -ErrorAction SilentlyContinue | Where-Object Id -notin 6013, 105, 172 | Sort-Object TimeCreated | ForEach-Object { Say "  event $($_.TimeCreated.ToString('HH:mm:ss')) $($q.LogName) $($_.Id) $((("$($_.Message)" -replace '\s+', ' ') + (' ' * 200)).Substring(0, 200).Trim())" } }
    if (Test-Path C:\Windows\Logs\CBS\CBS.log) { Select-String -Path C:\Windows\Logs\CBS\CBS.log -Pattern ', Error |rollback|Startup: (Changing|Package)' -ErrorAction SilentlyContinue | Select-Object -Last 8 | ForEach-Object { Say "  cbs $($_.Line.Substring(0, [Math]::Min(230, $_.Line.Length)))" } }
  }
  function Inside($f) { # the package's own name, version and what it needs, read from the file
    $d = 'C:\inside'; $null = New-Item "$d\cab" -ItemType Directory -Force; expand.exe -F:* $f $d | Out-Null; Say "  in the msu: $((Get-ChildItem $d -File | ForEach-Object { "$($_.Name) $($_.Length)" }) -join ' ; ')"
    Get-ChildItem $d -Filter *.cab | Where-Object Name -ne 'WSUSSCAN.cab' | ForEach-Object { expand.exe -F:update.mum $_.FullName "$d\cab" | Out-Null }; foreach ($m in @(Get-ChildItem $d -Filter *.xml -File) + @(Get-ChildItem $d -Recurse -Filter update.mum)) { Select-String -Path $m.FullName -Pattern '<assemblyIdentity[^>]*>|<package [^>]*>|<parent[^>]*>' -AllMatches | ForEach-Object { $_.Matches } | Select-Object -First 12 | ForEach-Object { Say "  $($m.Name): $($_.Value)" } }
    dism.exe /online /english /get-packageinfo "/packagepath:$f" | Where-Object { $_ -match 'Identity|Applicable|State|Release Type|Restart|Error' } | ForEach-Object { Say "  dism file: $_" }
  }
  function Packs { dism.exe /online /english /get-packages /format:table | Where-Object { $_ -match 'Package_for' } | ForEach-Object { Say "  dism $($_.Trim() -replace '\s+', ' ')" } }
  if ($way -eq 'plain') { if ($ph) { Get-WinEvent -FilterHashtable @{LogName='System';Id=41,6008,1001;StartTime=(Get-Date).AddHours(-2)} -MaxEvents 3 -ErrorAction SilentlyContinue | ForEach-Object { Say "  event $($_.TimeCreated.ToString('HH:mm:ss')) $($_.Id) $($_.ProviderName)" } }; if ($ph -ge 15) { Say 'ok    15 plain restarts'; throw 'end' }; Next ($ph + 1) } # control: same image, same restart, no update
  if ($way -in 'msu', 'up', 'wu', 'ctl' -and $ph -eq 0 -and $b -eq 26300) { Say 'FAIL the image is 26H2 already: no answer'; throw 'end' }
  if ($ph -eq 0) { # รายเดือนก่อน: 26H2 ต้องมี KB5124010 ขึ้นไป
    Diag; $ux = 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings'; (Get-Item $ux).Property | Where-Object { $_ -like '*Pause*' } | ForEach-Object { Remove-ItemProperty $ux $_ }; Restart-Service UsoSvc, wuauserv -Force -ErrorAction SilentlyContinue; Say 'updates are no longer paused'; Diag; if ($way -eq 'wu') { Next 1 }
    $m = $St::Look($me); $St::Spare = 1; Say $St::Use('C:\store', $true, $x); $all = $St::Newest($St::Search([string[]]@($m.Win), $m.Arch, $x)) | Where-Object Kind -eq $St::Os; foreach ($s in $all) { Say "$($s.Label): $($St::Fetch($s, $x))" }; $t = Get-Date
    if ($way -eq 'dism') { Get-ChildItem C:\store -Recurse -Filter *.msu | Group-Object DirectoryName | ForEach-Object { $null = New-Item C:\p -ItemType Directory -Force; $_.Group | Move-Item -Destination C:\p; $f = Get-ChildItem C:\p | Sort-Object Length -Descending | Select-Object -First 1; Say "dism $($f.Name) of $((Get-ChildItem C:\p).Name -join ' ')"; $o = dism.exe /online /add-package "/packagepath:$($f.FullName)" /norestart /quiet; Say "dism $LASTEXITCODE $($o -join ' ')" } }
    else { $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $St::List($St::Root, $x) | ForEach-Object { $l.Add($_) }; $c = PlanIt $l $false; Say "plan: now $($c.Now) | needs $($c.After)"; Say "install: $([ITToolbox.Installer]::Put($me, (New-Object ITToolbox.Package), $c, $x, $null) -replace "`n", ' ; ')" }
    Say "took $([math]::Round(((Get-Date)-$t).TotalMinutes,1)) min $(Ver)"; Next 1
  }
  if ($way -notin 'up', 'wu', 'msu', 'ctl') { Events; Say "$(if ($b -ge 26100 -and (Get-ItemProperty $k).UBR -gt 9000) { 'ok    started with the new build' } else { 'FAIL old build' })"; throw 'end' }
  function Store1($go) { $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $St::List($St::Root, $x) | ForEach-Object { $l.Add($_) }; $c = PlanIt $l $go; Say "plan: now $($c.Now) | needs $($c.After) | skip $($c.Skip) | note $($c.Note -replace '\s+', ' ')"; if (!$c.Skip) { $t = Get-Date; Say "install: $([ITToolbox.Installer]::Put($me, (New-Object ITToolbox.Package), $c, $x, $null) -replace "`n", ' ; ') in $([math]::Round(((Get-Date)-$t).TotalMinutes,1)) min" }; $c }
  if ($way -eq 'msu' -and !(Test-Path C:\OEM\asked)) { # ไฟล์ 26H2 จากเซิร์ฟเวอร์ของ Microsoft ผ่านปุ่มนำเข้าของคลัง
    $f = 'C:\WindowsFile'; $null = New-Item $f -ItemType Directory -Force; $f += '\Windows11.0-KB5121794-x64_870a6b16d4e0e0eeeaa02b5306df5b4ecb39f563.msu'; (New-Object Net.WebClient).DownloadFile('https://catalog.sf.dl.delivery.mp.microsoft.com/filestreamingservice/files/ad9dbefc-fd26-4e9f-80cf-16743b6c4faa/public/Windows11.0-KB5121794-x64_870a6b16d4e0e0eeeaa02b5306df5b4ecb39f563.msu', $f)
    Say "file $((Get-Item $f).Length) $((Get-AuthenticodeSignature $f).Status) $((Get-FileHash $f).Hash)"; Inside $f; Say $St::Use('C:\ekb', $false, $x); try { Say "import by itself: $($St::Import(@($f), '', $x))" } catch { Say "import by itself: $(Why $_)"; Say "import as 25H2: $($St::Import(@($f), 'Windows 11 25H2', $x))" }
    $St::List($St::Root, $x) | ForEach-Object { Say "stored: $($_.Win) $($_.Kb) $($_.Kind) rev $($_.Rev) $($_.Files[0].Pack) $($_.Files[0].Version)" }; if ($new5) { try { $c = Store1 $false; Say "FAIL the ordinary update offers it: $($c.After)" } catch { Say "ok    the ordinary update does not offer it: $(Why $_)" } }; $c = Store1 $true; Packs; Set-Content C:\OEM\asked 1; Next ($ph + 1)
  }
  if (Test-Path C:\OEM\asked) { # รีสตาร์ตหลังข้ามรุ่น
    Packs; Events
    $e = [Environment]::GetEnvironmentVariable('undone', 'Machine')
    if ($e) { Say "$(if ($b -eq 26200) { 'ok    back to 25H2' } else { 'FAIL still' }) $(Ver)"; Hist; throw 'end' }
    Say "$(if ($b -eq 26300) { 'ok    25H2 is now 26H2' } else { 'FAIL not 26H2' }) $(Ver) $([ITToolbox.Sys]::GetHealth($me).Os) store says $([ITToolbox.Store]::Look($me).Win)"; Hist
    $f = $U::Find($me, $x); $f.Item1 | ForEach-Object { Say "offer after: $($_.Kind) | $($_.Name)" }
    if ($way -eq 'msu' -and $b -eq 26300) {
      if (!(Test-Path C:\OEM\net)) { Set-Content C:\OEM\net 1; Say $St::Use('C:\store26', $false, $x); $St::Newest($St::Search([string[]]@('Windows 11 26H2'), 'x64', $x)) | ForEach-Object { Say "$($_.Label): $($St::Fetch($_, $x))" }; $c = Store1; if (!$c.Skip) { Next ($ph + 1) } }
      else { $c = Store1; Say "$(if ($c.Skip) { 'ok    nothing is missing on 26H2' } else { 'FAIL still missing' }) $(Ver)" }
    }
    $row = $U::History($me, $x).Rows | Where-Object { $_['_undo'] -and "$($_['เปลี่ยนแปลง'])$($_['_undo'])" -match '5121794' } | Select-Object -First 1; if (!$row) { Say 'undo: the program offers none for 26H2'; throw 'end' }
    Say "undo: $($U::Undo($me, $row['_undo'], $x))"; [Environment]::SetEnvironmentVariable('undone', '1', 'Machine'); Next ($ph + 1)
  }
  if ($b -eq 26300) { throw 'the image is 26H2 already' }
  $f = $U::Find($me, $x); $f.Item1 | ForEach-Object { Say "offer: $($_.Kind) | $($_.Need) | $($_.Name) | $($_.From) -> $($_.To) | $($_.SizeMb) MB | restart $($_.Reboot)" }; Say "note: $($f.Item2 -replace '\s+', ' ')"
  $new = Upds @($f.Item1 | Where-Object { $_.Feature }); $rest = Upds @($f.Item1 | Where-Object { !$_.Feature -and $_.Via -eq 'wu' -and $_.Name -match 'Cumulative Update for Windows|Security Update|\(2[56]\d\d\d\.' })
  if ($new.Count) { if ($way -eq 'ctl') { Say "control: 26H2 IS offered without the target policy, look $ph" }; Put $new; Set-Content C:\OEM\asked 1; Next ($ph + 1) }
  if ($ph -ge 3) { Diag }; if ($ph -ge 7) { throw 'FAIL 26H2 was never offered' }
  if ($rest.Count) { Put $rest; Next ($ph + 1) }
  if ($way -eq 'ctl') { Say "control: 26H2 is not offered, no target policy, look $ph, page shows $(@($f.Item1).Count) rows"; if ($ph -ge 5) { Diag; throw 'end' }; Next ($ph + 1) } # what an admin sees who sets nothing
  $w = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate'; $null = New-Item $w -Force; Set-ItemProperty $w TargetReleaseVersion 1 -Type DWord; Set-ItemProperty $w ProductVersion 'Windows 11'; Set-ItemProperty $w TargetReleaseVersionInfo '26H2'; Say 'not offered: policy set to target 26H2'; Next ($ph + 1)
} catch { Say "$(if ("$_" -eq 'end') { 'done' } else { "STOP $(Why $_) $($_.InvocationInfo.PositionMessage -replace '\s+', ' ')" })" }
Say "end $(Ver)"; New-Item "$share\done" -Force | Out-Null
