# ใช้กับทั้งสองเครื่อง: role.txt = dc หรือ pc; ครั้งแรกรันในหน้าจอจริง หลังรีสตาร์ตรันเป็น SYSTEM
$ProgressPreference = 'SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; $share = '\\host.lan\Data'; $role = (Get-Content C:\OEM\role.txt).Trim(); $log = 'C:\OEM\log.txt'
function Push { try { Copy-Item $log "$share\log-$role.txt" -Force -ErrorAction Stop } catch { } }
function Say($s) { "$s" -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { Add-Content $log "TRY $((Get-Date).ToString('HH:mm:ss')) $($_.TrimEnd())" -Encoding UTF8 }; Push }
function Ver { $v = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'; "$($v.ProductName) $($v.CurrentBuildNumber).$($v.UBR) NET=$((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release) pending=$(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')" }
function Next($n) { Set-Content C:\OEM\phase.txt $n; Say "restarting for phase $n"; Restart-Computer -Force; exit }
function Until($what, $max, [scriptblock]$ok) { for ($i = 0; $i -lt $max; $i += 10) { if (& $ok) { return }; Start-Sleep 10 }; Say "FAIL waited $max s for $what"; New-Item "$share\done" -Force | Out-Null; exit }
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }
function Run1($name, $file, [string[]]$a = @()) { $t = Get-Date; $o = powershell -NoProfile -ExecutionPolicy Bypass -File $file @a 2>&1 | Out-String -Width 400; Say "--- $name ($([int]((Get-Date) - $t).TotalSeconds) s)"; Say $o }
function Whole {
    $p = Start-Process C:\OEM\setup.exe /S -Wait -PassThru; Say "setup $($p.ExitCode) $((Get-Item "$env:ProgramFiles\ITToolbox\ITToolbox.exe").VersionInfo.FileVersion)"; Set-Location C:\OEM; $null = New-Item -ItemType Directory -Force out
    $p = Start-Process "$env:ProgramFiles\ITToolbox\ITToolbox.exe" '/selftest C:\OEM\out\selftest.html' -Wait -PassThru; $h = [Net.WebUtility]::HtmlDecode(([regex]::Replace([IO.File]::ReadAllText('C:\OEM\out\selftest.html'), '(?s)<style.*?</style>', '') -replace '</tr>', "`n" -replace '</t[dh]>', ' | ' -replace '<[^>]+>', '')); Say "--- self-test exit $($p.ExitCode)$(if ($p.ExitCode) { ' FAIL' })"; Say $h
    if ($role -ne 'old') { Run1 'deep' C:\OEM\test\deep.ps1; Run1 'screens' C:\OEM\test\ui.ps1 }; if ($role -eq 'old') { Run1 'warnings' C:\OEM\old.ps1 }; Get-Process ITToolbox -ErrorAction SilentlyContinue | Stop-Process -Force; try { Copy-Item C:\OEM\out "$share\out-$role" -Recurse -Force } catch { Say "screens not copied: $_" }
    Run1 'update store' C:\OEM\test\store.ps1 "$env:ProgramFiles\ITToolbox\ITToolbox.exe"
}
$pw = 'Lab-' + 'Passw0rd!77'; $sec = ConvertTo-SecureString $pw -AsPlainText -Force # โดเมนชั่วคราวใน VM ที่ถูกทิ้งหลังทดสอบ
$ph = if (Test-Path C:\OEM\phase.txt) { [int](Get-Content C:\OEM\phase.txt) } else { 0 }; if ($ph) { Start-Sleep 30 }; Say "phase $ph $env:COMPUTERNAME $(Ver) as $(whoami)"
trap { Say "FAIL step $($_.Exception.Message) $($_.InvocationInfo.PositionMessage -replace '\s+', ' ')"; New-Item "$share\done" -Force | Out-Null; exit }
if ($ph -eq 0) {
  powercfg /change monitor-timeout-ac 0; powercfg /change standby-timeout-ac 0
  New-Item -ItemType Directory -Force C:\lab | Out-Null; Copy-Item C:\OEM\ittb-app.exe C:\lab\
  $hostIp = ([Net.Dns]::GetHostAddresses('host.lan') | Select-Object -First 1).IPAddressToString; $lab = Get-NetAdapter | Where-Object MacAddress -match '^52-54-00-77-00-0[12]'; $nat = Get-NetAdapter | Where-Object MacAddress -notlike '52-54-00-77-*' | Select-Object -First 1
  $dns = (Get-DnsClientServerAddress -InterfaceIndex $nat.ifIndex -AddressFamily IPv4).ServerAddresses; Set-Content C:\OEM\dns.txt $dns; Say "host $hostIp dns $dns lab $($lab.Name) $($lab.Status) nat $($nat.Name)"
  Add-Content "$env:windir\System32\drivers\etc\hosts" "`r`n$hostIp host.lan"; if ($lab) { $null = New-NetIPAddress -InterfaceIndex $lab.ifIndex -IPAddress $(if ($role -eq 'dc') { '10.77.0.1' } else { '10.77.0.2' }) -PrefixLength 24
  Set-DnsClient -InterfaceIndex $nat.ifIndex -RegisterThisConnectionsAddress $false }
}
if ($role -eq 'ask') { # ถาม Windows Update ตรง ๆ ว่ารุ่นนี้รับเงื่อนไขใด แล้วถามผ่านโปรแกรม
  $q = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher(); $b = 'IsInstalled=0 and IsHidden=0'
  foreach ($c in $b, "$b and DeploymentAction='Installation'", "$b and DeploymentAction='OptionalInstallation'", "$b and DeploymentAction='Installation' or $b and DeploymentAction='OptionalInstallation'") { try { $r = $q.Search($c).Updates; Say "ask [$c]: $($r.Count) $((@($r) | ForEach-Object { $_.Title }) -join ' ; ')" } catch { Say "ask [$c]: $($_.Exception.Message)" } }
  try { $null = [Reflection.Assembly]::LoadFrom('C:\OEM\ITToolbox.exe'); $f = [ITToolbox.Updates]::Find((New-Object ITToolbox.Target), (New-Object ITToolbox.Ctx)); $f.Item1 | ForEach-Object { Say "offer: $($_.Kind) | $($_.Need) | $($_.Name) | warn $($_.Warn)" }; Say "note: $($f.Item2 -replace '\s+', ' ')" } catch { Say "find: $($_.Exception.Message)" }
  Say 'end'; New-Item "$share\done" -Force | Out-Null; exit
}
if ($role -eq 'old') { # Server 2016: หลัง .NET 4.8 รีสตาร์ตแล้วต้องรันในหน้าจอจริง ไม่ใช่เป็น SYSTEM
  if ($ph -eq 0) { schtasks /create /tn desk /sc onlogon /rl highest /f /tr 'powershell -WindowStyle Hidden -NoProfile -ExecutionPolicy Bypass -File C:\OEM\step.ps1' | Out-Null; schtasks /change /tn step /disable | Out-Null; (New-Object Net.WebClient).DownloadFile('https://go.microsoft.com/fwlink/?linkid=2088631', 'C:\ndp48.exe'); $p = Start-Process C:\ndp48.exe '/q /norestart' -Wait -PassThru; Say ".NET 4.8 setup $($p.ExitCode)"; Next 1 }
  Whole; Say 'end'; New-Item "$share\done" -Force | Out-Null; exit
}
if ($role -eq 'dc') {
  if ($ph -eq 0) {
    $null = Install-WindowsFeature AD-Domain-Services, DNS -IncludeManagementTools; net user Administrator $pw /active:yes | Out-Null; Import-Module ADDSDeployment
    $null = Install-ADDSForest -DomainName lab.test -DomainNetbiosName LAB -SafeModeAdministratorPassword $sec -InstallDns -NoRebootOnCompletion -Force -WarningAction SilentlyContinue; Next 1
  }
  if ($ph -eq 1) {
    Until 'the domain' 900 { try { [bool](Get-ADDomain -ErrorAction Stop) } catch { $false } }
    Set-ItemProperty HKLM:\SYSTEM\CurrentControlSet\Services\DNS\Parameters PublishAddresses '10.77.0.1'; Set-DnsServerForwarder -IPAddress (Get-Content C:\OEM\dns.txt) -ErrorAction SilentlyContinue; Restart-Service DNS
    $u = @{ AccountPassword = $sec; Enabled = $true }; New-ADUser labadmin @u; Add-ADGroupMember 'Domain Admins' labadmin; foreach ($n in 'labuser', 'labwrong', 'lablocked', 'labchange', 'labexpired', 'labhours') { New-ADUser $n @u }; New-ADUser laboff -AccountPassword $sec -Enabled $false
    Set-ADUser labchange -ChangePasswordAtLogon $true; Set-ADAccountExpiration labexpired (Get-Date).AddDays(-2); Set-ADUser labhours -Replace @{ logonHours = [byte[]](@(0) * 21) }
    New-Item -ItemType Directory C:\IT-Store | Out-Null; icacls C:\IT-Store /inheritance:r /grant 'LAB\Domain Admins:(OI)(CI)F' 'SYSTEM:(OI)(CI)F' | Out-Null; $null = New-SmbShare -Name IT-Store -Path C:\IT-Store -FullAccess 'LAB\Domain Admins'
    $p = Start-Process C:\OEM\setup.exe /S -Wait -PassThru; Say "setup on the dc $($p.ExitCode)"; Set-Content "$share\dc-ready" "$env:COMPUTERNAME"; Say "domain is ready"
    Until 'the pc to join' 5400 { Test-Path "$share\pc-ready" }
    schtasks /create /tn tests /sc once /st 00:00 /ru LAB\labadmin /rp $pw /rl highest /f /tr 'powershell -MTA -NoProfile -ExecutionPolicy Bypass -File C:\OEM\up26.ps1' | Out-Null; schtasks /run /tn tests | Out-Null
    for ($i = 0; $i -lt 780 -and !(Test-Path C:\OEM\tests.done); $i++) { Start-Sleep 10; Push }; if (!(Test-Path C:\OEM\tests.done)) { Say 'FAIL tests did not finish' }; Say "end"; Start-Sleep 20; New-Item "$share\done" -Force | Out-Null
  }
} else {
  if ($ph -eq 0) {
    if ($role -eq 'srv') { Whole; Say 'end'; New-Item "$share\done" -Force | Out-Null; exit }
    $p = Start-Process C:\OEM\setup.exe /S -Wait -PassThru; Say "setup $($p.ExitCode)"
    Until 'the domain controller' 5400 { Test-Path "$share\dc-ready" }; $dc = (Get-Content "$share\dc-ready").Trim(); Add-Content "$env:windir\System32\drivers\etc\hosts" "`r`n10.77.0.1 $dc.lab.test $dc lab.test"; Get-NetAdapter | Set-DnsClientServerAddress -ServerAddresses 10.77.0.1
    New-NetFirewallRule -DisplayName cut -Direction Outbound -Action Block -RemoteAddress '1.0.0.0-9.255.255.255', '11.0.0.0-126.255.255.255', '128.0.0.0-172.15.255.255', '172.33.0.0-192.167.255.255', '192.169.0.0-223.255.255.255' | Out-Null
    try { Invoke-WebRequest 'https://www.microsoft.com' -UseBasicParsing -TimeoutSec 15 | Out-Null; Say 'FAIL internet still open' } catch { Say 'internet is cut' }
    $c = New-Object Management.Automation.PSCredential 'LAB\Administrator', $sec; for ($i = 0; $i -lt 20; $i++) { try { Add-Computer -DomainName lab.test -NewName LAB-PC -Credential $c -Force -ErrorAction Stop; Say 'joined'; Next 1 } catch { Say "join: $($_.Exception.Message)"; Start-Sleep 30 } }; throw 'could not join'
  }
  Say "network $((Get-NetConnectionProfile | ForEach-Object { "$($_.InterfaceAlias)=$($_.NetworkCategory)" }) -join ' ')"; Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = 1074 } -MaxEvents 2 -ErrorAction SilentlyContinue | ForEach-Object { Say "  restart asked by: $($_.Message -replace '\s+', ' ')" }
  for ($i = 0; $i -lt 8 -and !(Get-NetConnectionProfile | Where-Object NetworkCategory -eq 'DomainAuthenticated'); $i++) { Start-Sleep 30; Get-NetAdapter | Where-Object MacAddress -match '^52-54-00-77-00-0' | Restart-NetAdapter; Start-Sleep 15; Say "network again $((Get-NetConnectionProfile | ForEach-Object { "$($_.InterfaceAlias)=$($_.NetworkCategory)" }) -join ' ')" } # Windows sometimes looks for the domain too early and keeps the public profile
  New-Item "$share\pc-ready" -Force | Out-Null
  for ($i = 0; $i -lt 60; $i++) { Start-Sleep 120; Say "alive cpu=$((Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average) ping dc=$(Test-Connection 10.77.0.1 -Count 1 -Quiet)" }
}
