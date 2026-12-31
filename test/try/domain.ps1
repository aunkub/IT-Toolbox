# Windows เครื่องนี้เข้าโดเมนจำลองจริง แล้วนับที่ Domain Controller ว่ากดหนึ่งครั้งด้วยรหัสผิด ถูกนับกี่ครั้ง (ล็อกเมื่อครบ 5)
param($Dc)
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; $env:WSL_UTF8 = 1; $bad = 0; $P = 'Right-1234'
Add-DnsClientNrptRule -Namespace '.lab.test' -NameServers $Dc; Add-DnsClientNrptRule -Namespace 'lab.test' -NameServers $Dc; Clear-DnsClientCache
nslookup -timeout=5 dc1.lab.test $Dc 2>&1 | Out-String; (Resolve-DnsName _ldap._tcp.dc._msdcs.lab.test -Type SRV | Select-Object -First 1 | Out-String).Trim()
Add-Computer -DomainName lab.test -Credential (New-Object PSCredential 'LAB\Administrator', (ConvertTo-SecureString $P -AsPlainText -Force)) -Force -WarningAction SilentlyContinue
Set-Service Netlogon -StartupType Manual; Start-Service Netlogon; Start-Sleep 5; nltest /sc_verify:lab.test; 'reboot not possible here; joined without one'
$null = [Reflection.Assembly]::LoadFrom((Resolve-Path src\bin\Release\net472\ITToolbox.exe)); $null = [Reflection.Assembly]::LoadFrom((Resolve-Path test\try\bin\Release\net472\many.dll))
function Count($u) { [int]((wsl -d dc -u root -- samba-tool user show $u --attributes=badPwdCount | Select-String 'badPwdCount: (\d+)').Matches.Groups[1].Value) }
function T($n, [scriptblock]$do) { try { "ok    $n  $(& $do)" } catch { $script:bad++; "FAIL  $n  $($_.Exception.Message)" } }
function Ask($user, $pass) { $t = New-Object ITToolbox.Target; $t.Host = '127.0.0.9'; $t.User = $user; $t.Pass = $pass; $l = New-Object 'Collections.Generic.List[ITToolbox.Target]'; $l.Add($t); $t.Refused($l) }
"home: $([ITToolbox.Target].GetMethod('Joined', [Reflection.BindingFlags]'NonPublic,Static').Invoke($null, @()))"
T 'right password, both ways to write it' { foreach ($u in 'LAB\good', 'good@lab.test', 'lab.test\good') { if ($r = Ask $u $P) { throw "$u refused: $r" } } }
T 'wrong password is one try' { $a = Count wrong; $r = Ask 'LAB\wrong' 'nope'; $b = Count wrong; if ($r -notlike '*รหัส 1326*') { throw "said: $r" }; if ($b - $a -ne 1) { throw "counted $($b - $a)" }; $r }
T 'wrong password as user@domain is one try' { $a = Count upn; $r = Ask 'upn@lab.test' 'nope'; $b = Count upn; if ($r -notlike '*รหัส 1326*') { throw "said: $r" }; if ($b - $a -ne 1) { throw "counted $($b - $a)" } }
foreach ($c in @('locked', '1909'), @('disabled', '1331'), @('change', '1907'), @('expired', '1793')) { T "account: $($c[0])" { $r = Ask "LAB\$($c[0])" $P; if ($r -notlike "*รหัส $($c[1])*") { throw "said: $r" }; $r } }
Set-ItemProperty HKLM:\SYSTEM\CurrentControlSet\Control\Lsa DisableLoopbackCheck 1 -Type DWord; Set-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System LocalAccountTokenFilterPolicy 1 -Type DWord
T 'group of 40 with a wrong password is one try' { $a = Count many; [Many]::Wrong(40, 'LAB\many') | Out-Null; $b = Count many; "counted $($b - $a)"; if ($b - $a -ne 1) { throw "counted $($b - $a)" } }
T 'one share with a wrong password (measure)' { $a = Count page; $t = New-Object ITToolbox.Target; $t.Host = '127.0.0.9'; $t.User = 'LAB\page'; $t.Pass = 'nope'; try { $t.ConnectShare() } catch { $m = $_.Exception.InnerException.Message }; "counted $((Count page) - $a)  $m" }
[ITToolbox.Target]::Home = '' # เหมือนเครื่องผู้ดูแลไม่ได้อยู่ในโดเมน จึงถามโดเมนก่อนไม่ได้
T 'group of 40, admin machine outside the domain (measure)' { $a = Count many2; [Many]::Wrong(40, 'LAB\many2') | Out-Null; "counted $((Count many2) - $a)" }
"$bad failed"; exit $bad
