# กลุ่มใหญ่ผ่านหน้าจอจริง: 127.0.0.x = เครื่องละที่อยู่, 192.0.2.x = เครื่องที่ปิด
param($Exe)
New-Item -ItemType Directory -Force "$env:ProgramData\ITToolbox\Groups", C:\many, C:\lab | Out-Null; $live = 60; $dead = 10
[IO.File]::WriteAllLines("$env:ProgramData\ITToolbox\Groups\groups.txt", @((2..($live + 1) | ForEach-Object { "ใหญ่`twindows`t127.0.0.$_" }) + (1..$dead | ForEach-Object { "ใหญ่`twindows`t192.0.2.$_" })))
Set-ItemProperty HKLM:\SYSTEM\CurrentControlSet\Control\Lsa DisableLoopbackCheck 1 -Type DWord; Set-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System LocalAccountTokenFilterPolicy 1 -Type DWord
[Console]::OutputEncoding = [Text.Encoding]::UTF8; $null = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe)); $null = [Reflection.Assembly]::LoadFrom((Resolve-Path test\try\bin\Release\net472\many.dll)); $code = 0
$code += [Many]::Status(60, 10); $code += [Many]::Status(200, 30); $r = New-Object byte[] 8000000; (New-Object Random 1).NextBytes($r); [IO.File]::WriteAllBytes('C:\lab\big.dat', $r); $code += [Many]::Send(60, 10, 'C:\lab\big.dat')
. "$PSScriptRoot\..\uia.ps1" $Exe
Step 'group-70' {
  Page 'กลุ่มเครื่อง'; $c = [Diagnostics.Stopwatch]::StartNew(); Press 'ตรวจสถานะ'; Start-Sleep 1; Idle 240; "      screen: $([int]$c.Elapsed.TotalSeconds)s" | Out-Host
  $t = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name } }; $n = $t | Where-Object { $_ -like 'ออนไลน์ * จาก *' }; "      $n" | Out-Host; if ("$n" -notlike 'ออนไลน์ 60 จาก 70*') { throw "note: $n" }
}
$i = [Drawing.Image]::FromFile("$out\group-70.png"); $b = New-Object Drawing.Bitmap $i, 1200, ([int](1200 * $i.Height / $i.Width)); $m = New-Object IO.MemoryStream; $b.Save($m, 'Jpeg'); $t = [Convert]::ToBase64String($m.ToArray()); 'IMG group'; for ($k = 0; $k -lt $t.Length; $k += 8000) { 'B64 ' + $t.Substring($k, [Math]::Min(8000, $t.Length - $k)) }
"code $code, ui $($bad.Count)"; exit ($code + $bad.Count)
