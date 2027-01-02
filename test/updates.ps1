# อัปเดตและย้อนกลับจริงบน Windows: แอป (winget), Windows Update และไดรเวอร์ ใช้ใน CI เท่านั้น เพราะเปลี่ยนโปรแกรมในเครื่อง
param($Exe)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$null = [Reflection.Assembly]::LoadFrom($Exe); $me = New-Object ITToolbox.Target; $x = New-Object ITToolbox.Ctx; $bad = 0; $U = [ITToolbox.Updates]
function T($n, [scriptblock]$do) { $sw = [Diagnostics.Stopwatch]::StartNew(); try { "ok    $n  $(& $do)  [$([int]$sw.Elapsed.TotalSeconds)s]" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)`n$($e.StackTrace)" } }
function Pick($l) { $r = New-Object 'Collections.Generic.List[ITToolbox.Upd]'; $l | ForEach-Object { $r.Add($_) }; , $r }
$winget = Test-Path "$env:LOCALAPPDATA\Microsoft\WindowsApps\winget.exe"; $id = '7zip.7zip'; $old = '23.01'
function Seven { (Get-Item "$env:ProgramFiles\7-Zip\7z.exe").VersionInfo.ProductVersion }
if ($winget) { winget install --id $id -e -v $old --force --silent --accept-package-agreements --accept-source-agreements --disable-interactivity | Select-Object -Last 1; "7-Zip $(Seven)" }

$script:list = @()
T 'find updates' {
  for ($i = 0; $i -lt 3 -and ($i -eq 0 -or $wu -ne $s.Count); $i++) { # Defender อัปเดตตัวเองระหว่างค้นสองครั้งได้ จึงเทียบใหม่เมื่อจำนวนไม่ตรง
    $script:f = $f = $U::Find($me, $x); $script:list = $f.Item1; $s = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher().Search("IsInstalled=0 and IsHidden=0 and DeploymentAction=*").Updates; $wu = @($list | Where-Object Via -eq 'wu').Count
  }
  if ($wu -ne $s.Count) { throw "Windows Update: app $wu, windows $($s.Count)" }
  if ($winget) { $say = (winget upgrade --include-unknown --accept-source-agreements --disable-interactivity | Select-String '^(\d+) upgrades available').Matches.Groups[1].Value; $app = @($list | Where-Object Via -eq 'winget').Count; if ($app -ne $say) { throw "winget: app $app, winget $say" } }
  elseif ($f.Item2 -notmatch 'winget') { throw "should say winget is missing: $($f.Item2)" }
  "$wu + $app  $($f.Item2)"; $s | ForEach-Object { "`n      size: $([int]($_.MinDownloadSize / 1MB)) to $([int]($_.MaxDownloadSize / 1MB)) MB  $($_.Title)" }; $list | ForEach-Object { "`n      $($_.Need) | $($_.Kind) | $($_.Name) | $($_.From) -> $($_.To) | $($_.What) | $([int]$_.SizeMb) MB | $($_.Reboot) | $($_.Url)" }
}
T 'says that updates are paused' {
  $k = 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings'; if (!(Test-Path $k)) { $null = New-Item $k -Force }; if ($f.Item2 -match 'หยุดอัปเดต') { throw "paused already: $($f.Item2)" }; Set-ItemProperty $k PauseUpdatesExpiryTime '2035-12-29T12:00:00Z'
  try { $n = $U::Find($me, $x).Item2 } finally { Remove-ItemProperty $k PauseUpdatesExpiryTime }; if ($n -notmatch '2035-12-') { throw $n }; $n -replace '\s+', ' '
}
T 'details' { foreach ($i in @($list | Where-Object Via -eq wu | Select-Object -First 1) + @($list | Where-Object Id -eq $id)) { $r = $U::Detail($me, $i, $x).Rows[0]; foreach ($c in $r.Table.Columns) { $v = "$($r[$c])"; if ($v) { "`n      $c = $($v.Substring(0, [Math]::Min(220, $v.Length)) -replace "`n", ' / ')" } } } }
if ($winget) {
  T 'app: update and roll back' {
    $a = $list | Where-Object Id -eq $id; if (!$a) { throw '7-Zip not offered' }; if ($a.From -notlike "$old*") { throw "from $($a.From)" }; $r = $U::Install($me, (Pick $a), $x).Rows[0]; if ($r['ผล'] -ne 'สำเร็จ') { throw $r['รายละเอียดผล'] }
    if ($a.Log -notmatch 'winget upgrade --id 7zip' -or $a.Log -notmatch 'WinGet-.*\.log') { throw "log: $($a.Log)" }; Write-Host "      log has $($a.Log.Split([char]10).Count) lines"; $new = Seven; if ($new -like "$old*") { throw 'not updated' }; $h = $U::History($me, $x).Select("[ช่องทาง]='แอป (winget)'")[0]; $m = $U::Undo($me, $h['_undo'], $x); $now = Seven; if ($now -ne $old) { throw "after rollback $now" }; $again = [ITToolbox.Winget]::Upgrades($x) | Where-Object Id -eq $id; if (!$again) { throw 'not offered again after rollback' }; "$old -> $new -> $now  $m  offered again: $($again.From) -> $($again.To)"
  }
  T 'app: version that does not exist' { try { $null = [ITToolbox.Winget]::Rollback($id, '7-Zip', '23.01', '1.2.3', $x) } catch { $m = $_.Exception.InnerException.Message; if ($m -notmatch 'ไม่มี') { throw $m }; return $m }; throw 'should fail' }
}
function Defender { $m = Get-MpComputerStatus; "      Defender: signature $($m.AntivirusSignatureVersion) $($m.AntivirusSignatureLastUpdated), platform $($m.AMProductVersion), service $($m.AMServiceEnabled)" }
Defender
T 'Windows Update: install one' {
  $s = $list | Where-Object { $_.Via -eq 'wu' -and $_.SizeMb -lt 120 -and $_.Name -match 'Defender|Malicious' } | Sort-Object SizeMb | Select-Object -First 1; if (!$s) { return 'nothing small enough on this machine' }
  $r = $U::Install($me, (Pick $s), $x).Rows[0]; if ($r['รายละเอียดผล'] -match '80240016') { $r['รายละเอียดผล']; for ($i = 0; $i -lt 30 -and (@($U::Find($me, $x).Item1 | Where-Object Name -eq $s.Name)); $i++) { Start-Sleep 20 }; if ($i -lt 30) { return 'Windows was installing the same update itself' } } # Defender อัปเดตตัวเองพร้อมกัน
  if ($r['ผล'] -ne 'สำเร็จ') { throw $r['รายละเอียดผล'] }; $left = @($U::Find($me, $x).Item1 | Where-Object Name -eq $s.Name); if ($left) { throw 'still offered' }; "$($s.Name)  $($r['รายละเอียดผล'])"
}
if ($bad) { # หาว่าใครทำให้ไม่สำเร็จ: Defender อัปเดตตัวเองพร้อมกัน หรือตัวติดตั้งพัง
  Defender; foreach ($q in @{ LogName = 'Microsoft-Windows-Windows Defender/Operational' }, @{ LogName = 'System'; ProviderName = 'Microsoft-Windows-WindowsUpdateClient' }) { Get-WinEvent -FilterHashtable $q -MaxEvents 12 -ErrorAction SilentlyContinue | ForEach-Object { "      $($_.TimeCreated.ToString('HH:mm:ss')) $($_.Id) $(($_.Message -replace '\s+', ' ') -replace '^(.{400}).*', '$1')" } }
  Get-Content "$env:windir\Temp\MpSigStub.log" -Tail 60 -ErrorAction SilentlyContinue | ForEach-Object { "      stub $_" }
}
T 'Windows Update: new Windows version' {
  "$((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').DisplayVersion)"; $f = @($list | Where-Object Feature); if (!$f) { return 'none offered to this machine' }
  $r = $U::Install($me, (Pick $f[0]), $x).Rows[0]; if ($r['ผล'] -ne 'สำเร็จ') { throw $r['รายละเอียดผล'] }; "$($f[0].Name)  $($f[0].From) -> $($f[0].To)  $($r['รายละเอียดผล'])"
}
T 'install time, whatever the region' { # DISM พิมพ์เวลา UTC ตามภูมิภาคของเครื่อง: ไทยได้ วัน/เดือน/พ.ศ.; เทียบกับข้อความที่แปลด้วยภูมิภาคเดียวกัน
  $tz = tzutil /g; $was = (Get-Culture).Name; tzutil /s 'SE Asia Standard Time'; [TimeZoneInfo]::ClearCachedData()
  try {
    foreach ($c in 'th-TH', 'en-US') {
      Set-Culture $c; $id = ''; $say = @{}; (dism /online /english /get-packages /format:list) -split "`r?`n" | ForEach-Object { if ($_ -match '^Package Identity : (.+)$') { $id = $Matches[1].Trim() } elseif ($_ -match '^Install Time : (.+)$') { $say[$id] = [DateTime]::Parse($Matches[1], [Globalization.CultureInfo]::GetCultureInfo($c), 'AssumeUniversal') } }; $n = 0
      foreach ($r in $U::History($me, $x).Select("[_undo] LIKE 'kb%'")) { $d = $say["$($r['_undo'])".Split("`t")[1]]; $n++; if (!$d -or $r['เมื่อ'] -is [DBNull] -or [Math]::Abs(($d - $r['เมื่อ']).TotalMinutes) -gt 1) { throw "${c}: app $($r['เมื่อ']), dism $d" } }; "`n      $c $n compared, last $d"; if (!$n) { throw 'nothing to compare' }
    }
  } finally { Set-Culture $was; tzutil /s $tz; [TimeZoneInfo]::ClearCachedData() }
}
T 'history' { $h = $U::History($me, $x); $k = $h.Select("[_undo] LIKE 'kb%'"); $k | ForEach-Object { "`n      $($_['เมื่อ']) | $($_['รายการ']) | $($_['เปลี่ยนแปลง'])" }; foreach ($q in Get-HotFix | Where-Object { $_.HotFixID -and $_.Description -ne 'Update' }) { if (!($h.Select("[เปลี่ยนแปลง]='$($q.HotFixID)'"))) { "`n      not removable or not listed: $($q.HotFixID) $($q.Description)" } }; $h.Select("[ช่องทาง]='Windows Update'") | Select-Object -First 8 | ForEach-Object { "`n      $($_['เมื่อ']) | $($_['รายการ']) | $($_['ผล'])" }; "`n      $($h.Rows.Count) rows" }
T 'drivers' {
  $d = $U::Drivers($me); $w = @(Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.DeviceName -and $_.DriverVersion }); $p = @(Get-CimInstance Win32_PnPEntity | Where-Object ConfigManagerErrorCode -ne 0).Count; $h = @{}; $d | ForEach-Object { $h[$_.InstanceId] = "$($_.Version) $('{0:yyyy-MM-dd}' -f $_.Date) $($_.Maker)" }; $diff = $w | ForEach-Object { $e = "$($_.DriverVersion) $(if ($_.DriverDate) { $_.DriverDate.ToUniversalTime().ToString('yyyy-MM-dd') }) $($_.DriverProviderName)"; if ($h[$_.DeviceID] -ne $e) { "$($_.DeviceID): app '$($h[$_.DeviceID])' windows '$e'" } }; if ($diff) { throw "$(@($diff).Count) differ: $($diff | Select-Object -First 5)" }; "$($d.Count) devices, $p with problems"
}
T 'driver without a backup' { $d = $U::Drivers($me) | Where-Object { $_.Maker -eq 'Microsoft' -and $_.InstanceId -like 'ROOT\*' } | Select-Object -First 1; try { $null = $U::RollbackDriver($d.InstanceId) } catch { $m = $_.Exception.InnerException.Message; if ($m -notmatch 'ไม่มีไดรเวอร์ก่อนหน้า') { throw $m }; return $d.Device }; throw 'should fail' }
T 'driver: roll back' {
  $kit = "${env:ProgramFiles(x86)}\Windows Kits\10"; $dev = Get-ChildItem "$kit\Tools" -Recurse -Filter devcon.exe -ErrorAction SilentlyContinue | Where-Object FullName -match '\\x64\\' | Select-Object -Last 1; $cat = Get-ChildItem "$kit\bin" -Recurse -Filter inf2cat.exe -ErrorAction SilentlyContinue | Select-Object -Last 1
  if (@(Get-CimInstance Win32_Processor)[0].Architecture -eq 12) { return 'x64 only, covered on Server 2022' }
  if (!$dev -or !$cat) { if ((Get-CimInstance Win32_OperatingSystem).BuildNumber -ne 20348) { return 'no WDK on this machine, covered on Server 2022' }; throw "no WDK here: devcon=$($dev.FullName) inf2cat=$($cat.FullName)" }
  $c = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=ITTB Test' -CertStoreLocation Cert:\LocalMachine\My; foreach ($s in 'Root', 'TrustedPublisher') { $o = New-Object Security.Cryptography.X509Certificates.X509Store $s, LocalMachine; $o.Open('ReadWrite'); $o.Add($c); $o.Close() }
  foreach ($v in 1, 2) {
    $dir = "$env:TEMP\ittbdrv$v"; New-Item -ItemType Directory -Force $dir | Out-Null
    "[Version]`r`nSignature=`"`$WINDOWS NT`$`"`r`nClass=System`r`nClassGuid={4D36E97D-E325-11CE-BFC1-08002BE10318}`r`nProvider=%P%`r`nCatalogFile=ittb.cat`r`nDriverVer=0$v/01/2024,$v.0.0.0`r`nPnpLockdown=1`r`n[Manufacturer]`r`n%P%=M,NTamd64`r`n[M.NTamd64]`r`n%D%=Inst,Root\ITTBDemo`r`n[Inst.NT]`r`n[Inst.NT.Services]`r`nAddService=,2`r`n[Strings]`r`nP=`"ITTB`"`r`nD=`"ITTB Demo Device`"`r`n" | Set-Content "$dir\ittb.inf" -Encoding ASCII
    $o = & $cat.FullName "/driver:$dir" /os:10_X64; if ($LASTEXITCODE) { throw "inf2cat $o" }; $g = Set-AuthenticodeSignature "$dir\ittb.cat" $c; if ($g.Status -ne 'Valid') { throw "sign $($g.StatusMessage)" }
  }
  # Windows เองบอกเวอร์ชันทันที ส่วน WMI ที่โปรแกรมอ่านอาจตามมาช้า: รอจนตรงกัน
  function Ver { $real = (Get-PnpDevice | Where-Object HardwareID -contains 'Root\ITTBDemo' | Get-PnpDeviceProperty DEVPKEY_Device_DriverVersion).Data; for ($k = 0; $k -lt 20; $k++) { $a = ($U::Drivers($me) | Where-Object HardwareId -eq 'Root\ITTBDemo').Version; if ($a -eq $real) { if ($k) { Write-Host "      WMI caught up after $k s" }; return $real }; Start-Sleep 1 }
    $q = { "$((Get-CimInstance Win32_PnPSignedDriver | Where-Object DeviceID -like 'ROOT\SYSTEM\*' | ForEach-Object { "$($_.DeviceID)=$($_.DeviceName)=$($_.HardwareID)=$($_.DriverVersion)" }) -join '; ')" }
    $e = "$((Get-CimInstance Win32_PnPEntity | Where-Object DeviceID -like 'ROOT\SYSTEM\*' | ForEach-Object { "$($_.DeviceID)=$($_.Name)=$($_.HardwareID)=$($_.ConfigManagerErrorCode)" }) -join '; ')"; $q1 = & $q; Get-Process WmiPrvSE | Stop-Process -Force; Start-Sleep 2; $q2 = & $q
    throw "app '$a' windows '$real' entity[$e] signed[$q1] signed after WMI restart[$q2]" }
  $o = & $dev.FullName install "$env:TEMP\ittbdrv1\ittb.inf" 'Root\ITTBDemo'; if ((Ver) -ne '1.0.0.0') { throw "v1: $(Ver) $o" }; $o = & $dev.FullName update "$env:TEMP\ittbdrv2\ittb.inf" 'Root\ITTBDemo'; if ((Ver) -ne '2.0.0.0') { throw "v2: $(Ver) $o" }
  $i = ($U::Drivers($me) | Where-Object HardwareId -eq 'Root\ITTBDemo').InstanceId; $m = $U::RollbackDriver($i); $now = Ver; $null = & $dev.FullName remove 'Root\ITTBDemo'; if ($now -ne '1.0.0.0') { throw "after rollback $now" }; "1.0 -> 2.0 -> $now  $m"
}
if ($env:UNDO_KB) { T 'Windows Update: remove one' { # ช้าและต้องรีสตาร์ต จึงทำเป็นอย่างสุดท้าย
  $h = $U::History($me, $x).Select("[_undo] LIKE 'kb%'", '[เมื่อ] DESC'); if (!$h) { return 'Windows lists nothing removable' }; 
  foreach ($k in $h) {
    $p = "$($k['_undo'])".Split("`t")[1]; $ok = $true; try { $m = $U::Undo($me, $k['_undo'], $x) } catch { $ok = $false; $m = 'refused: ' + $_.Exception.InnerException.Message }
    $st = (dism /online /english /get-packageinfo "/packagename:$p" | Select-String '^State').Line; "`n      $($k['รายการ']) $($k['เปลี่ยนแปลง'])  $m  $st"; if ($ok) { if ($st -match 'Installed') { throw 'still installed' }; return }
  } } }
exit $bad
