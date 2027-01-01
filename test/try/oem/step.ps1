$ProgressPreference = 'SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; $share = '\\host.lan\Data'; $k = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
function Say($s) { Add-Content C:\OEM\log.txt "TRY $((Get-Date).ToString('HH:mm:ss')) $s" -Encoding UTF8; try { Copy-Item C:\OEM\log.txt "$share\log.txt" -Force -ErrorAction Stop } catch { } }
function Ver { $v = Get-ItemProperty $k; "$($v.ProductName) $($v.CurrentBuildNumber).$($v.UBR) $($v.InstallationType) NET=$((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release) free=$([math]::Round((Get-PSDrive C).Free/1GB,1))GB pending=$(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')" }
function Why($e) { $e = $e.Exception; while ($e.InnerException) { $e = $e.InnerException }; "$($e.GetType().Name): $($e.Message -replace '\s+', ' ')" }
function Next($n) { Set-Content C:\OEM\phase.txt $n; Say "restarting for phase $n"; Restart-Computer -Force; exit }
$ph = if (Test-Path C:\OEM\phase.txt) { [int](Get-Content C:\OEM\phase.txt) } else { 0 }; if ($ph) { Start-Sleep 60 }; Say "phase $ph $(Ver)"
$way = (Get-Content C:\OEM\way.txt).Trim(); Say "way $way"
if ($ph -ge 2) {
  Get-WinEvent -FilterHashtable @{ LogName = 'Setup' } -MaxEvents 12 -ErrorAction SilentlyContinue | ForEach-Object { Say "  setup $($_.TimeCreated.ToString('HH:mm:ss')) $($_.Id) $(($_.Message -replace '\s+', ' '))" }
  Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = 41, 1001, 1074, 6008, 6006, 6005, 7000, 7009, 7031, 7043 } -MaxEvents 14 -ErrorAction SilentlyContinue | ForEach-Object { $m = $_.Message -replace '\s+', ' '; Say "  system $($_.TimeCreated.ToString('HH:mm:ss')) $($_.Id) $($m.Substring(0, [math]::Min(200, $m.Length)))" }
  Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages' | Where-Object PSChildName -match '^Package_for_(DotNet|Rollup|KB5137295)' | ForEach-Object { $v = Get-ItemProperty $_.PSPath; Say "  reg $($_.PSChildName) state=$($v.CurrentState) lasterror=$($v.LastError) $(($v.PSObject.Properties | Where-Object Name -notmatch '^PS|CurrentState|LastError' | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join ' ')" }
  $n = 0; $all = Get-Content C:\Windows\Logs\CBS\CBS.log; 0..($all.Count - 1) | Where-Object { $all[$_] -match ' CSI ' -and $all[$_] -match 'Error|fail|exit code|Generic|HRESULT_FROM|c0000|8007' -and $all[$_] -notmatch 'Performing|Info.*0 components' } | Select-Object -Last 40 | ForEach-Object { $all[$_..([math]::Min($_ + 2, $all.Count - 1))] | ForEach-Object { Say "  csi $($_.Substring(0, [math]::Min(420, $_.Length)))" } }
}
try {
  if ($ph -eq 0 -and (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release -lt 461808) {
    (New-Object Net.WebClient).DownloadFile('https://go.microsoft.com/fwlink/?linkid=2088631', 'C:\ndp48.exe'); $p = Start-Process C:\ndp48.exe '/q /norestart' -Wait -PassThru; Say ".NET 4.8 setup $($p.ExitCode)"; Next 1
  }
  $null = [Reflection.Assembly]::LoadFrom('C:\OEM\ITToolbox.exe'); $St = [ITToolbox.Store]; $me = New-Object ITToolbox.Target; $x = New-Object ITToolbox.Ctx; $script:last = ''
  function Plan { $all = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $St::List($St::Root, $x) | Where-Object { $true } | ForEach-Object { $all.Add($_) }; $c = $St::Plan($me, $all, (New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'), $x); Say "plan: now $($c.Now) | needs $($c.After) | skip $($c.Skip) | note $($c.Note)"; $c }
  function Put($c) { $t = Get-Date; $f = (Get-PSDrive C).Free; $r = try { [ITToolbox.Installer]::Put($me, (New-Object ITToolbox.Package), $c, $x, $null) } catch { 'FAILED ' + (Why $_) }; Say "install: $($r -replace "`n", ' ; ') | $([math]::Round(((Get-Date)-$t).TotalMinutes,1)) min, disk -$([math]::Round(($f-(Get-PSDrive C).Free)/1GB,1)) GB" }
  function Offer { try { $f = [ITToolbox.Updates]::Find($me, $x); Say "health os: $([ITToolbox.Sys]::GetHealth($me).Os)"; $f.Item1 | ForEach-Object { Say "offer: $($_.Need) | $($_.Name) | warn $($_.Warn)" }; Say "offer note: $($f.Item2 -replace '\s+', ' ')" } catch { Say "offer failed: $(Why $_)" } }
  Offer
  if ($ph -le 1) {
    $m = $St::Look($me); $St::Spare = 1; Say $St::Use("$share\store", $false, $x); $best = $St::Newest($St::Search([string[]]@($m.Win), $m.Arch, $x)); foreach ($s in $best) { $t = Get-Date; Say "$($s.Kind) $($s.Label): $($St::Fetch($s, $x)) in $([int]((Get-Date)-$t).TotalSeconds) s" }
    if ($m.Build -ne 20348) { Say $St::Use('C:\store', $true, $x) } # Server 2022 ติดตั้งจากแชร์ ที่เหลือจากไดรฟ์
    $o = $St::Search([string[]]@($(if ($m.Build -eq 17763) { 'Windows Server 2022' } else { 'Windows Server 2019' })), 'x64', $x); $wrong = $St::Newest($o) | Where-Object { $_.Kind -eq $St::Net }; Say "other version: $($St::Fetch($wrong, $x))"
    New-NetFirewallRule -DisplayName cut -Direction Outbound -Action Block -Enabled $(if ($way -eq 'online') { 'False' } else { 'True' }) -RemoteAddress '1.0.0.0-9.255.255.255', '11.0.0.0-126.255.255.255', '128.0.0.0-172.15.255.255', '172.33.0.0-192.167.255.255', '192.169.0.0-223.255.255.255' | Out-Null
    try { Invoke-WebRequest 'https://www.microsoft.com' -UseBasicParsing -TimeoutSec 15 | Out-Null; Say 'INTERNET STILL OPEN' } catch { Say 'internet is cut' }
    $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $St::List($St::Root, $x) | Where-Object Win -ne $m.Win | ForEach-Object { $l.Add($_) }; $c = New-Object 'ITToolbox.Installer+Check'; $c.Pack = $St::Pack($l, $x); Say 'forcing the update of another version'; Put $c
    $c = Plan; if (!$c.Skip) { Put $c }; Say (Ver); try { $null = Plan } catch { Say "before restart: $(Why $_)" }; Next 2
  }
  $c = Plan; if (!$c.Skip) { Put $c; if ($ph -lt 3) { Next 3 } }
  if ($l = Get-ChildItem C:\ProgramData\ITToolbox -Recurse -Filter *.msu) { Say "LEFT $($l.FullName)" }; Get-HotFix | ForEach-Object { Say "  hotfix $($_.HotFixID)" }
} catch { Say "FAIL $(Why $_) $($_.InvocationInfo.PositionMessage -replace '\s+', ' ')" }
Say "end $(Ver)"; New-Item "$share\done" -Force | Out-Null
