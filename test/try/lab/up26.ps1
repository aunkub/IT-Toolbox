# รันที่ dc เป็น LAB\labadmin: ใช้โค้ดของโปรแกรมกับ LAB-PC ในโดเมนจริง
$ErrorActionPreference = 'Stop'; [Net.ServicePointManager]::SecurityProtocol = 'Tls12'; Import-Module ActiveDirectory
function Say($s) { "$s" -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { Add-Content C:\OEM\log.txt "TRY $((Get-Date).ToString('HH:mm:ss')) $($_.TrimEnd())" -Encoding UTF8 } }
function Why($e) { $e = $e.Exception; while ($e.InnerException) { $e = $e.InnerException }; "$($e.GetType().Name): $($e.Message -replace '\s+', ' ')" }
function T($n, [scriptblock]$do) { $c = [Diagnostics.Stopwatch]::StartNew(); try { Say "ok    $n  $(& $do)  [$([int]$c.Elapsed.TotalSeconds) s]" } catch { Say "FAIL  $n  $(Why $_) $($_.ScriptStackTrace -replace '\s+', ' ')"; throw 'stopped at the first failure' } }
function Fails($part, [scriptblock]$do) { try { $null = & $do } catch { $m = Why $_; if ($m -notlike "*$part*") { throw "wrong message: $m" }; return $m }; throw "should fail: $part" }
$null = [Reflection.Assembly]::LoadFrom("$env:ProgramFiles\ITToolbox\ITToolbox.exe"); $x = New-Object ITToolbox.Ctx; $pw = 'Lab-' + 'Passw0rd!77'; $St = [ITToolbox.Store]; $Ins = [ITToolbox.Installer]; $U = [ITToolbox.Updates]
function At($h, $u = '', $p = '') { $o = New-Object ITToolbox.Target; $o.Host = $h; $o.User = $u; $o.Pass = $p; $o }
$t = At 'LAB-PC' 'LAB\labadmin' $pw; $share = "\\$env:COMPUTERNAME\IT-Store"; $msu = 'Windows11.0-KB5121794-x64_870a6b16d4e0e0eeeaa02b5306df5b4ecb39f563.msu'
function All { $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; $St::List($St::Root, $x) | ForEach-Object { $l.Add($_) }; , $l }
function Again([scriptblock]$do) { for ($i = 1; ; $i++) { try { return & $do } catch { $w = Why $_; if ($i -ge 10 -or $w -match '9546') { throw }; Say "try $i`: $w"; Start-Sleep 30 } } } # a computer that has just started, or a slow catalogue
function Plan($go) { $c = Again { $St::Plan($t, (All), (New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'), $x, [bool]$go) }; Say "plan (change version $([bool]$go)): now $($c.Now) | needs $($c.After) | skip $($c.Skip) | note $($c.Note)"; $c }
function Send($c) { if ($c.Skip) { throw 'nothing to install' }; $l = New-Object 'Collections.Generic.List[ITToolbox.Installer+Check]'; $l.Add($c); $w = [Diagnostics.Stopwatch]::StartNew(); $r = $Ins::All([ITToolbox.Target[]]@($t), $l, $c.Pack, 1, $x)[0]; if ($r.Item2) { throw $r.Item2 }; "$($r.Item1 -replace "`n", ' ; ') in $([math]::Round($w.Elapsed.TotalMinutes, 1)) min" }
function Ask { try { $null = $St::Plan($t, (All), (New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'), $x, $true); $r = 'plan ok' } catch { $r = "plan says $(Why $_)"; if ($r -match 'COMException') { $r += " STACK $("$($_.Exception)" -replace '\s+', ' ')" } }; if ($r -ne $script:said) { Say "  just started: $r"; $script:said = $r } }
function Restart { $script:said = ''; $up = Get-Date; $null = (Get-WmiObject Win32_OperatingSystem -ComputerName LAB-PC -EnableAllPrivileges).Win32Shutdown(6)
  for ($i = 0; $i -lt 240; $i++) { Start-Sleep 15; try { $b = [Management.ManagementDateTimeConverter]::ToDateTime((Get-WmiObject Win32_OperatingSystem -ComputerName LAB-PC -ErrorAction Stop).LastBootUpTime); if ($b -gt $up) { if ($b -ne $last) { if ($last) { Say "Windows restarted once more by itself at $($b.ToString('HH:mm:ss'))" }; $last = $b; $calm = Get-Date }; Ask; $n = $St::Look($t); if (!$n.Pending -and ((Get-Date) - $calm).TotalMinutes -ge 3) { Say "restarted in $([math]::Round(((Get-Date) - $up).TotalMinutes, 1)) min: $($n.Win) $($n.Build).$($n.Rev)"; return $n } } } catch { } }; throw 'did not come back in an hour' }
Say "tests as $(whoami) on $env:COMPUTERNAME"
try {
  for ($i = 0; $i -lt 60; $i++) { try { $m = $St::Look($t); break } catch { if ($i -eq 59) { throw }; Start-Sleep 10 } }; Say "pc: $($m.Win) $($m.Arch) $($m.Build).$($m.Rev) $($m.Edition) pending $($m.Pending)"; if ($m.Build -ne 26200) { throw 'the image is not 25H2: no answer' }
  $St::Spare = 1; $null = $St::Use($share, $false, $x); foreach ($s in (Again { $St::Newest($St::Search([string[]]@($m.Win), $m.Arch, $x)) })) { Say "stored $($s.Label): $($St::Fetch($s, $x))" }
  T 'group: 26H2 is refused before the monthly update' { $null = New-Item C:\in -ItemType Directory -Force; (New-Object Net.WebClient).DownloadFile("https://catalog.sf.dl.delivery.mp.microsoft.com/filestreamingservice/files/ad9dbefc-fd26-4e9f-80cf-16743b6c4faa/public/$msu", "C:\in\$msu"); Say "import: $($St::Import(@("C:\in\$msu"), '', $x))"; Fails '9546' { Plan $true } }
  T 'group: monthly update over the network' { $c = Plan $false; if ($c.After -match '5121794') { throw 'the monthly plan holds 26H2' }; Send $c }
  T 'restart after the monthly update' { $n = Restart; if ($n.Build -ne 26200 -or $n.Rev -lt 9546) { throw "$($n.Build).$($n.Rev)" }; "$($n.Build).$($n.Rev)" }
  T 'group: 26H2 over the network' { $c = Plan $true; if ($c.After -notmatch '5121794') { throw $c.After }; Send $c }
  T 'restart: 25H2 is now 26H2' { $n = Restart; if ($n.Build -ne 26300) { throw "$($n.Build).$($n.Rev)" }; if ($l = Get-ChildItem "$($t.Root)\ProgramData\ITToolbox" -Recurse -Filter *.msu) { throw "left $($l.FullName)" }; "$($n.Build).$($n.Rev) $([ITToolbox.Sys]::GetHealth($t).Os)" }
  T 'still in the domain' { if (!(Get-WmiObject Win32_ComputerSystem -ComputerName LAB-PC).PartOfDomain) { throw 'not in the domain' }; 'yes' }
  T 'undo over the network' { $r = $U::History($t, $x).Rows | Where-Object { "$($_['_undo'])" -match '5121794' } | Select-Object -First 1; if (!$r) { throw 'no undo row' }; $U::Undo($t, $r['_undo'], $x) }
  T 'restart: back to 25H2' { $n = Restart; if ($n.Build -ne 26200) { throw "$($n.Build).$($n.Rev)" }; "$($n.Build).$($n.Rev)" }
} catch { $fail = $_
  try { $c = "$($t.Root)\Windows\Logs\CBS\CBS.log"; $d = "$($t.Root)\Windows\Logs\DISM\dism.log"; Copy-Item $c C:\cbs.txt; Copy-Item $d C:\dism.txt; Select-String C:\cbs.txt, C:\dism.txt -Pattern ', Error ' | Select-Object -Last 25 | ForEach-Object { Say "  pc log $($_.Line.Substring(0, [Math]::Min(260, $_.Line.Length)))" }
    Get-WinEvent -ComputerName LAB-PC -FilterHashtable @{ LogName = 'Application', 'System', 'Setup'; Level = 1, 2; StartTime = (Get-Date).AddHours(-1) } -MaxEvents 15 | ForEach-Object { Say "  pc event $($_.TimeCreated.ToString('HH:mm:ss')) $($_.ProviderName) $($_.Id) $((("$($_.Message)" -replace '\s+', ' ') + (' ' * 220)).Substring(0, 220).Trim())" } } catch { Say "  pc logs: $(Why $_)" }
  try { $n = Restart; Say "after the failure and a restart: $($n.Build).$($n.Rev)" } catch { Say "after the failure: $(Why $_)" }
  Say "FAIL tests $(Why $fail) $($fail.InvocationInfo.PositionMessage -replace '\s+', ' ')" }
New-Item C:\OEM\tests.done -Force | Out-Null
