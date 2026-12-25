# รันใน container: ใช้โค้ดของโปรแกรมอ่านข้อมูลจากเครื่อง host ผ่านเครือข่ายจริง
param([string]$Computer, [string]$User)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; $bad = 0
$null = [Reflection.Assembly]::LoadFrom('C:\w\ITToolbox.exe')
$t = New-Object ITToolbox.Target; $t.Host = $Computer; $t.User = $User; $t.Pass = $env:PW; $x = New-Object ITToolbox.Ctx
function T($n, [scriptblock]$do) { try { "ok    $n  $(& $do)" } catch { $script:bad++; $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; "FAIL  $n  $($e.Message)" } }
"local=$env:COMPUTERNAME remote=$Computer"
foreach ($i in [ITToolbox.Sys]::Inventory) { T "inventory $($i.Item1)" { "$($i.Item2.Invoke($t).Rows.Count) rows" } }
T 'name differs from this machine' { $n = [ITToolbox.Sys]::Inventory[0].Item2.Invoke($t).Rows[0][1]; if ($n -eq $env:COMPUTERNAME) { throw 'read the wrong machine' }; $n }
T 'connections' { "$([ITToolbox.Net]::TcpRows($t).Count) rows" }
T 'used ports' { "$([ITToolbox.Net]::UsedPorts($t, $x).Rows.Count) rows" }
T 'firewall' { $r = [ITToolbox.Sys]::Firewall($t); "$($r.Item1.State -join ',') $($r.Item2)" }
T 'event log' { $more = $false; "$([ITToolbox.EventReader]::Read($t, 'System', $null, 720, $true, $x, [ref]$more).Count) events" }
T 'share' { $t.ConnectShare(); $s = [ITToolbox.Disk]::Scan("$($t.Root)\lab", $x); if ($s.Files -ne 1) { throw "$($s.Files) files" }; $t.Root }
# DIAG
$sec = ConvertTo-SecureString $env:PW -AsPlainText -Force; $d, $u = $User -split '\\', 2
function RD($sess, $xp, $rev) { $q = New-Object Diagnostics.Eventing.Reader.EventLogQuery 'System', LogName, $xp; $q.Session = $sess; $q.ReverseDirection = $rev; $r = New-Object Diagnostics.Eventing.Reader.EventLogReader $q; $e = $r.ReadEvent(); "id $($e.Id) $($e.FormatDescription())".Substring(0, 30) }
foreach ($a in 'Default', 'Negotiate', 'Ntlm', 'Kerberos') { foreach ($dom in $d, $null, '', '.', $Computer) { T "D $a [$dom]" { RD (New-Object Diagnostics.Eventing.Reader.EventLogSession $Computer, $dom, $u, $sec, $a) '*' $true } } }
$full = New-Object Diagnostics.Eventing.Reader.EventLogSession $Computer, $d, $u, $sec, 'Default'
T 'D names' { "$(@($full.GetLogNames()).Count) logs" }
T 'D norev' { RD $full '*' $false }
T 'D xpath level' { RD $full '*[System[(Level=1 or Level=2 or Level=3)]]' $true }
T 'D xpath time' { RD $full '*[System[TimeCreated[timediff(@SystemTime) <= 2592000000]]]' $true }
T 'D winevent' { "$(@(Get-WinEvent -LogName System -MaxEvents 3 -ComputerName $Computer -Credential (New-Object Management.Automation.PSCredential $User, $sec)).Count)" }
T 'D after share' { RD (New-Object Diagnostics.Eventing.Reader.EventLogSession $Computer) '*' $true }
exit $bad
