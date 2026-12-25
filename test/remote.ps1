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
function New-Sess($dom = $d, $a = 'Default') { New-Object Diagnostics.Eventing.Reader.EventLogSession $Computer, $dom, $u, $sec, $a }
function Read-Remote($sess, $xp, $rev, $max, $batch, $log = 'System') { $q = New-Object Diagnostics.Eventing.Reader.EventLogQuery $log, 'LogName', $xp; $q.Session = $sess; $q.ReverseDirection = $rev; $r = New-Object Diagnostics.Eventing.Reader.EventLogReader $q; if ($batch) { $r.BatchSize = $batch }; $n = 0; try { while ($n -lt $max -and ($e = $r.ReadEvent())) { $n++ } } catch { throw "after $n events: $($_.Exception.InnerException.Message)" }; "$n events" }
$lv = '(Level=1 or Level=2 or Level=3)'; $tm = 'TimeCreated[timediff(@SystemTime) <= 2592000000]'
T 'D star 1' { Read-Remote (New-Sess) '*' $true 1 }
T 'D star 1 forward' { Read-Remote (New-Sess) '*' $false 1 }
T 'D star 1 batch1' { Read-Remote (New-Sess) '*' $true 1 1 }
T 'D star 500' { Read-Remote (New-Sess) '*' $true 500 }
T 'D star 500 batch 10' { Read-Remote (New-Sess) '*' $true 500 10 }
T 'D level' { Read-Remote (New-Sess) "*[System[$lv]]" $true 500 }
T 'D time' { Read-Remote (New-Sess) "*[System[$tm]]" $true 500 }
T 'D both' { Read-Remote (New-Sess) "*[System[$lv and $tm]]" $true 500 }
T 'D both batch 10' { Read-Remote (New-Sess) "*[System[$lv and $tm]]" $true 500 10 }
T 'D both forward' { Read-Remote (New-Sess) "*[System[$lv and $tm]]" $false 500 }
T 'D null domain' { Read-Remote (New-Sess $null) '*' $true 1 }
T 'D winevent xpath' { "$(@(Get-WinEvent -LogName System -MaxEvents 500 -FilterXPath "*[System[$lv and $tm]]" -ComputerName $Computer -Credential (New-Object Management.Automation.PSCredential $User, $sec)).Count)" }
T 'D local both' { Read-Remote (New-Object Diagnostics.Eventing.Reader.EventLogSession) "*[System[$lv and $tm]]" $true 500 }
exit $bad
