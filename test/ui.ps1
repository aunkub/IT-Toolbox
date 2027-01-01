# เปิดโปรแกรมที่ติดตั้งแล้ว แล้วกดทุกหน้า
. "$PSScriptRoot\uia.ps1" "$env:ProgramFiles\ITToolbox\ITToolbox.exe"
$ip = (Get-NetRoute 0.0.0.0/0 | Sort-Object RouteMetric | Select-Object -First 1 | ForEach-Object { Get-NetIPAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 } | Select-Object -First 1).IPAddress
New-Item -ItemType Directory -Force C:\lab | Out-Null; fsutil file createnew C:\lab\big.bin 50000000 | Out-Null; New-Item -ItemType Directory -Force C:\lab\sub\deep | Out-Null; fsutil file createnew C:\lab\sub\deep\inner.bin 30000000 | Out-Null

Step '01-dashboard' { Idle }
Step '02-scan' { Page 'สแกนเครือข่าย'; Fill 'วง IP' "$ip"; Press 'สแกน'; Idle }
Step '02-scan-open' { # เปิดเครื่องที่สแกนพบ ต้องได้ข้อมูลของเครื่องนั้นเลย
  Tick $ip; Press 'เปิด Inventory'; Start-Sleep 1; Idle; if (!(Wins | Where-Object { $_.FindFirst($S::Descendants, (Cond $A::NameProperty $env:COMPUTERNAME)) })) { throw 'inventory was not read' }
}
Step '02-stale' { # เปลี่ยนเครื่องแล้วยังไม่อ่าน ต้องบอกว่าเป็นข้อมูลของเครื่องเดิม
  $m = "ข้อมูลด้านล่างยังเป็นของ $env:COMPUTERNAME · ยังไม่ได้อ่าน 192.0.2.1"; function Seen { [bool](Wins | Where-Object { $_.FindFirst($S::Descendants, (Cond $A::NameProperty $m)) }) }
  if (Seen) { throw 'warned too early' }; Fill 'เครื่องเป้าหมาย' '192.0.2.1'; Start-Sleep 1; Shot '02-stale-warning'; if (!(Seen)) { throw 'no warning' }; Fill 'เครื่องเป้าหมาย' ''; Start-Sleep 1; if (Seen) { throw 'still warning' }
}
Step '03-flow' { Page 'แผนภาพเชื่อมต่อ'; Fill 'IP ที่ต้องการ' "$ip, 192.0.2.1"; Press 'สร้างแผนภาพ'; Idle }
Step '04-tracert' { Page 'ทดสอบเครือข่าย'; Fill 'ปลายทาง' '127.0.0.1'; Press 'Tracert'; Idle; Press 'IP Config'; Idle }
Step '05-ports-used' { Page 'พอร์ต'; Press 'ดูพอร์ตที่ใช้งานในเครื่อง'; Idle }
Step '06-inventory' { Page 'Inventory'; Press 'อ่านข้อมูล'; Idle }
$n = 0; foreach ($t in 'เครือข่าย', 'โปรแกรมที่ทำงาน', 'ไดรฟ์', 'Services') { $n++; Step "06-inventory-$n" { Page $t; Idle } }
Step '06-inventory-fast' { # กดแท็บใหม่ก่อนแท็บแรกอ่านเสร็จ: ต้องได้ข้อมูลของแท็บใหม่เอง ไม่มีหน้าต่างเตือน และไม่ใช่ข้อมูลของแท็บแรก
  $two = 'โปรแกรมที่ทำงาน', 'Hotfix' | ForEach-Object { (Find $_ $Radio).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern) }; $two | ForEach-Object { $_.Select() }; Start-Sleep 1; Idle; Start-Sleep 2; Idle
  $h = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::HeaderItem))) | ForEach-Object { $_.Current.Name } }; "      $($h -join ' | ')"; if ($h -notcontains 'KB') { throw 'not the hotfix table' }; Page 'Services'; Idle
}
Step '06-services-running' {
  $c = Find 'กรอง สถานะ' ([Windows.Automation.ControlType]::ComboBox); $x = $c.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern); $x.Expand(); Start-Sleep 1
  $i = $c.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -like 'Running*' }; $i.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); $x.Collapse(); Start-Sleep 1
  Press 'คัดลอก'; Start-Sleep 1; $t = @(Get-Clipboard); $real = @(Get-Service | Where-Object Status -eq Running).Count
  if ($t.Count -lt 20 -or @($t | Select-Object -Skip 1 | Where-Object { $_ -notmatch "\tRunning\t" })) { throw "copied $($t.Count) lines, not only running" }; "      copied $($t.Count - 1) running services, Windows says $real"
}
Step '07-firewall' { Page 'Firewall'; Idle }
Step '08-logs' { Page 'วิเคราะห์ Log'; Press 'วิเคราะห์'; Idle 180 }
Step '09-apps' { Page 'ถอนโปรแกรม'; Idle }
Step '10-disk' { Page 'พื้นที่ดิสก์'; Fill 'โฟลเดอร์' 'C:\lab'; Press 'สแกน'; Idle }
Step '10-disk-tree' {
  Press 'กางหรือพับ sub'; Start-Sleep 1; Press 'กางหรือพับ deep'; Start-Sleep 1
  $t = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::NameProperty 'inner.bin')) }; if (!$t) { throw 'inner.bin not shown' }
}
Step '10-disk-rescan' { # แก้และลบไฟล์จากนอกโปรแกรม แล้วสแกนซ้ำเฉพาะโฟลเดอร์ที่เลือก
  $has = { param($n) foreach ($w in Wins) { if ($w.FindFirst($S::Descendants, (Cond $A::NameProperty $n))) { return $true } } }
  $f = (Get-ChildItem C:\lab\sub -Recurse -Filter inner.bin).FullName; [IO.File]::WriteAllBytes($f, (New-Object byte[] 7340032)); Tick 'deep'; Tick 'deep'; Press 'สแกนซ้ำ'; Idle
  if (!(& $has 'inner.bin')) { throw 'tree folded' }; if (!(& $has '7.0 MB')) { throw 'new size not shown' }
}
Step '10-disk-rescan-parent' { # ลบโฟลเดอร์ย่อยหลายตัวจากนอกโปรแกรม แล้วสแกนซ้ำที่โฟลเดอร์แม่เท่านั้น
  1..30 | ForEach-Object { New-Item -ItemType Directory -Force "C:\lab\sub\s$_\in" | Out-Null; fsutil file createnew "C:\lab\sub\s$_\in\x.bin" 10485760 | Out-Null }
  Press 'สแกน'; Idle; Press 'กางหรือพับ sub'; Start-Sleep 1; Tick 's10'; Tick 's10' # เลือกโฟลเดอร์ย่อยค้างไว้ก่อน
  1..29 | ForEach-Object { Remove-Item "C:\lab\sub\s$_" -Recurse }; Tick 'sub'; Tick 'sub'; Press 'สแกนซ้ำ'; Idle
  $want = 'C:\lab\sub   {0:N1} MB → {1:N1} MB' -f 307, ((Get-ChildItem C:\lab\sub -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
  $got = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -like '*→*' } }
  "      $($got -join ' / ')"; Remove-Item C:\lab\sub\s30 -Recurse; if ("$got" -notlike "*$want*") { throw "want $want" }
  Press 'สแกน'; Idle; Press 'กางหรือพับ sub'; Start-Sleep 1; Press 'กางหรือพับ deep'; Start-Sleep 1
}
Step '10-disk-onedrive' { # ต้องเตือนก่อนลบไฟล์ที่ซิงก์อยู่ (ยกเลิก ไม่ลบจริง)
  $k = 'HKCU:\Software\Microsoft\OneDrive\Accounts\ittb'; New-Item $k -Force | Out-Null; Set-ItemProperty $k UserFolder 'C:\lab\sub'
  try { Tick 'inner.bin'; Press 'ลบที่เลือก'; Start-Sleep 2; $t = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $Edit)) | ForEach-Object { $_.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value } }; Shot '10-disk-onedrive-ask'; Press 'ยกเลิก'; Start-Sleep 1; Tick 'inner.bin'; if ("$t" -notmatch 'Free up space') { throw 'no OneDrive warning' } }
  finally { Remove-Item $k -Recurse }
}
Step '11-clean' { Page 'ล้างไฟล์ขยะ'; Press 'ตรวจสอบ'; Idle 180 }
Step '11-clean-all' { # เลือกทั้งหมด: กล่องยืนยันต้องมีคำเตือนของถังรีไซเคิล แล้วยกเลิก ไม่ลบจริง
  $p = (Find 'เลือกทุกแถวที่แสดง' ([Windows.Automation.ControlType]::CheckBox)).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern); $p.Toggle(); Start-Sleep 1
  $k = @(Wins | ForEach-Object { $_.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::DataItem))) } | ForEach-Object { $_.FindFirst($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::CheckBox))) } | Where-Object { $_ } | ForEach-Object { $_.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState }); "      rows on screen: $k"; if ($k.Count -lt 3 -or $k -ne 'On') { throw 'a row is not ticked' }
  Shot '11-clean-all-picked'; Press 'ลบที่เลือก'; Start-Sleep 2
  $t = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $Edit)) | ForEach-Object { $_.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value } }; Shot '11-clean-all-ask'; Press 'ยกเลิก'; Start-Sleep 1; $p.Toggle()
  if ("$t" -notmatch 'กู้คืนไม่ได้หลังลบ' -or "$t" -notmatch 'Crash dump') { throw "not all picked: $t" }
}
function Text { foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name } } }
Step '12-changes' { # โฟลเดอร์ที่เข้าไม่ได้ต้องบอกบนจอ
  New-Item -ItemType Directory -Force C:\lab\no | Out-Null; icacls C:\lab\no /deny '*S-1-1-0:(RD)' | Out-Null
  try { Page 'ไฟล์ที่เปลี่ยน'; Fill 'โฟลเดอร์' 'C:\lab'; Press 'ค้นหา'; Idle; if (!(Text | Where-Object { $_ -like 'เข้าไม่ได้ 1 โฟลเดอร์*' })) { throw 'nothing says a folder was skipped' } } finally { icacls C:\lab\no /remove:d '*S-1-1-0' | Out-Null; Remove-Item C:\lab\no }
}
Step '12-changes-restore' {
  $f = 'C:\lab\doc.txt'; Set-Content $f 'good'; $null = Invoke-CimMethod Win32_ShadowCopy -MethodName Create -Arguments @{ Volume = 'C:\'; Context = 'ClientAccessible' }; Start-Sleep 1; Set-Content $f 'broken'
  Fill 'นามสกุล' 'txt'; Press 'ค้นหา'; Idle
  $row = foreach ($w in Wins) { $w.FindFirst($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::DataItem))) }; $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
  Press 'เวอร์ชันก่อนหน้า'; Start-Sleep 6; Shot '12-changes-versions'; Press 'ย้อนไฟล์'; Start-Sleep 4; Shot '12-changes-restored'
  if (@(Get-ChildItem C:\lab\doc*.txt | Get-Content) -notcontains 'good') { throw 'old version not restored' }; Press 'ตกลง'; Start-Sleep 1
}
Step '13-schedule' {
  Page 'ตั้งเวลา'; Fill 'ชื่องาน' 'ci-cleanup'; Press 'สร้างงาน'; Start-Sleep 3
  $t = Get-ScheduledTask -TaskPath \ITToolbox\ -TaskName ci-cleanup; "      $($t.Principal.UserId) $($t.Actions.Execute) $($t.Actions.Arguments)"
  Start-ScheduledTask -InputObject $t; for ($i = 0; $i -lt 60 -and !(Get-Item "$env:ProgramData\ITToolbox\Reports\*cleanup*.html" -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
  if (!(Get-Item "$env:ProgramData\ITToolbox\Reports\*cleanup*.html")) { throw 'task made no report' }
  Press 'รีเฟรช'; Start-Sleep 2
}
Step '15-group' {
  Page 'กลุ่มเครื่อง'; Shot '15-group-empty'; Press 'เพิ่มเครื่อง'; Start-Sleep 2; Fill 'ชื่อกลุ่ม' 'ทดสอบ'; Fill 'ชื่อเครื่องหรือ IP (หลายเครื่องคั่นด้วย , หรือขึ้นบรรทัดใหม่)' "$env:COMPUTERNAME, 192.0.2.1"; Shot '15-group-add'; Press 'เพิ่ม'; Start-Sleep 1
  Press 'ตรวจสถานะ'; Idle; $t = Text; if ($t -notcontains 'ออนไลน์' -or $t -notcontains 'ติดต่อไม่ได้') { throw "status: $($t -join ' | ')" }
}
Step '15-group-new' { # จากรายการกลุ่ม: ยกเลิกแล้วผลเดิมต้องอยู่ สร้างแล้วต้องไปที่กลุ่มใหม่
  function NewGroup($what = '+ สร้างกลุ่มใหม่') { try { Choose 'กลุ่ม' $what } catch { "$_" | Write-Host }; Start-Sleep 2 } # หน้าต่างที่เปิดขึ้นบังไม่ให้พับรายการ; ถ้าไม่เปิดจริง ขั้นถัดไปจะไม่ผ่าน
  NewGroup; Shot '15-group-new'; Press 'ยกเลิก'; Start-Sleep 1; if ((Text) -notcontains 'ออนไลน์') { throw 'result lost after cancel' }
  NewGroup; Fill 'ชื่อกลุ่ม' 'ชุดสอง'; Fill 'ชื่อเครื่องหรือ IP (หลายเครื่องคั่นด้วย , หรือขึ้นบรรทัดใหม่)' '192.0.2.9'; Press 'สร้าง'; Start-Sleep 1; $t = Text; if ($t -notcontains '192.0.2.9' -or $t -contains '192.0.2.1') { throw "new group: $($t -join ' | ')" }
  NewGroup 'เปลี่ยนชื่อกลุ่มนี้'; Fill 'ชื่อใหม่' 'ชุดสาม'; Shot '15-group-rename'; Press 'เปลี่ยนชื่อ'; Start-Sleep 1; if ((Text) -notcontains '192.0.2.9') { throw 'machines lost' }; $f = Get-Content "$env:ProgramData\ITToolbox\Groups\groups.txt" -Encoding UTF8; if ("$f" -notlike '*ชุดสาม*' -or "$f" -like '*ชุดสอง*') { throw "$f" }
  Choose 'กลุ่ม' 'ทดสอบ'; Start-Sleep 1; if ((Text) -notcontains '192.0.2.1') { throw 'old group' }
}
Step '15-send' {
  Set-Content C:\lab\send.txt 'one'; Tick $env:COMPUTERNAME; Tick '192.0.2.1'; Press 'ส่งไฟล์'; Start-Sleep 2; Fill 'ไฟล์หรือโฟลเดอร์ที่จะส่ง' 'C:\lab\send.txt'; Fill 'วางในโฟลเดอร์นี้บน Windows' 'C:\lab-in'; Shot '15-send-ask'; Press 'เริ่มส่ง'; Start-Sleep 2; Idle; Start-Sleep 1; Shot '15-send-result'
  $t = Text; if ($t -notcontains 'ยังไม่ได้รับ 1 จาก 2 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'; if ((Get-Content C:\lab-in\send.txt) -ne 'one') { throw 'not sent' }
}
Step '15-send-overwrite' { # เครื่องที่ส่งไม่สำเร็จถูกติ๊กค้างไว้: เอาออก แล้วส่งไฟล์ใหม่ทับ ต้องถามก่อน
  Set-Content C:\lab\send.txt 'two'; Tick '192.0.2.1'; Tick $env:COMPUTERNAME; Press 'ส่งไฟล์'; Start-Sleep 2; Press 'เริ่มส่ง'; Start-Sleep 3; Shot '15-send-taken'; if ((Get-Content C:\lab-in\send.txt) -ne 'one') { throw 'did not ask' }
  Press 'เขียนทับ'; Start-Sleep 2; Idle; Start-Sleep 1; $t = Text; if ($t -notcontains 'ส่งครบ 1 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'; if ((Get-Content C:\lab-in\send.txt) -ne 'two') { throw 'not replaced' }
}
Step '15-install' { # เครื่องที่ปิดอยู่ถูกกันออกก่อนเริ่ม อีกเครื่องติดตั้งและย้อนกลับจริง
  $exe = 'C:\lab\ittb-app.exe'; if (!(Test-Path $exe)) { & "${env:ProgramFiles(x86)}\NSIS\makensis.exe" /V1 /DV=1.0.0 "/DOUT=$exe" test\app.nsi | Out-Null }; Tick $env:COMPUTERNAME; Tick '192.0.2.1'; Shot '15-install-page'; Press 'ติดตั้งโปรแกรม'; Start-Sleep 2; Fill 'ไฟล์ติดตั้ง' $exe; Fill 'คำสั่งเงียบหรือตัวเลือกเพิ่ม (อย่าใส่รหัสผ่าน ผู้ใช้เครื่องนั้นอาจเห็นได้)' '/S'; Shot '15-install-ask'
  Press 'ตรวจก่อนติดตั้ง'; Await 'ติดตั้ง'; Start-Sleep 1; Shot '15-install-check'; Press 'ติดตั้ง'; Start-Sleep 2; Idle 150; Start-Sleep 1; Shot '15-install-result'; $t = Text; if ($t -notcontains 'ติดตั้งครบ 1 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'
  $k = 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\ITTBExe'; if ((Get-ItemProperty $k).DisplayVersion -ne '1.0.0') { throw 'not installed' }
  Press 'ย้อนกลับ'; Start-Sleep 2; Tick 'ITTB Exe'; Shot '15-undo-list'; Press 'ย้อนกลับที่เลือก'; Start-Sleep 1; Shot '15-undo-ask'; Press 'ยืนยันย้อนกลับ'; Start-Sleep 2; Idle 150; Start-Sleep 1; $t = Text; if ($t -notcontains 'ย้อนกลับครบ 1 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'; if (Test-Path $k) { throw 'still installed' }; $t = Text; if ($t -notcontains 'ย้อนกลับแล้ว' -or $t -contains 'ติดตั้งแล้ว') { throw "row: $($t -join ' | ')" }
}
Step '17-store' { # คลังใหม่: เลือกที่เก็บ ดาวน์โหลดจริงหนึ่งรายการ แล้วใช้กับเครื่องนี้ผ่านหน้ากลุ่ม
  try {
  Page 'คลังอัปเดต'; Start-Sleep 1; Shot '17-store-empty'; Fill 'ที่เก็บไฟล์อัปเดต' 'C:\Windows\Temp'; Press 'ใช้ที่เก็บนี้'; Start-Sleep 2; Idle; $t = Text; if ($t -notcontains 'ตรวจที่เก็บ ไม่สำเร็จ') { throw "accepted a system folder: $($t -join ' | ')" }; Press 'ตกลง'
  Fill 'ที่เก็บไฟล์อัปเดต' 'C:\lab-store'; Fill 'เว้นว่าง (GB)' '1'; Press 'ใช้ที่เก็บนี้'; Await 'ตกลง'; Start-Sleep 1; Shot '17-store-set'; Press 'ตกลง'; Start-Sleep 1; Idle
  $c = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'; $w = switch ($c.CurrentBuildNumber) { 20348 { 'Windows Server 2022' } 26100 { if ($c.InstallationType -eq 'Client') { 'Windows 11 24H2' } else { 'Windows Server 2025' } } 26200 { 'Windows 11 25H2' } 19044 { 'Windows 10 21H2' } 17763 { 'Windows Server 2019' } 14393 { 'Windows Server 2016' } default { throw "build $_" } }; $small = if ($c.CurrentBuildNumber -eq 14393) { 'Servicing Stack' } else { '.NET Framework' }
  Press 'เพิ่มจาก Microsoft'; Start-Sleep 2; $box = Find $w ([Windows.Automation.ControlType]::CheckBox); $box.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); if ($env:PROCESSOR_ARCHITEW6432 -eq 'ARM64' -or $env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { Choose 'CPU' 'arm64' }; Shot '17-store-add'
  Press 'ค้นหา'; Await 'ดาวน์โหลดที่เลือก'; Start-Sleep 1; Press 'ดาวน์โหลดที่เลือก'; Start-Sleep 1; Press 'ยกเลิก'; Await 'ตกลง'; Start-Sleep 1; Shot '17-store-cancel'; $t = Text; if (!($t -match '^ยังไม่ได้ \d จาก 2 รายการ$') -or $t -notcontains 'ยกเลิก') { throw "cancel: $($t -join ' | ')" }; Press 'ตกลง'; Start-Sleep 1; Idle; if (Get-ChildItem C:\lab-store -Force -Filter '.new-*') { throw 'half a file left' }; Remove-Item C:\lab-store\* -Recurse -Force; Press 'รีเฟรช'; Start-Sleep 1; Idle # ยกเลิกแล้วยังเห็นสรุป
  Press 'เพิ่มจาก Microsoft'; Start-Sleep 2
  Press 'ค้นหา'; Await 'ดาวน์โหลดที่เลือก'; Start-Sleep 1; Shot '17-store-found'; Tick 'อัปเดตรายเดือน'; # เหลือเฉพาะตัวที่ไฟล์เล็ก
  Press 'ดาวน์โหลดที่เลือก'; Start-Sleep 2; Idle 600; Await 'ตกลง'; Start-Sleep 1; Shot '17-store-result'; $t = Text; if ($t -notcontains 'เก็บครบ 1 รายการ') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'; Start-Sleep 1; Idle; Shot '17-store'
  Page 'กลุ่มเครื่อง'; Tick $env:COMPUTERNAME; Press 'อัปเดตจากคลัง'; Start-Sleep 2; Shot '17-store-ask'; Press 'ตรวจว่าขาดอะไร'; for ($i = 0; $i -lt 120 -and !(Find 'ตกลง' $Btn) -and !(Find 'ติดตั้ง' $Btn); $i++) { Start-Sleep 1 }; Start-Sleep 1; Shot '17-store-check'; $t = Text; if ($t -notcontains 'ข้าม' -and $t -notcontains 'พร้อม') { throw "check: $($t -join ' | ')" }; if (Find 'ตกลง' $Btn) { Press 'ตกลง' } else { Press 'ยกเลิก'; Start-Sleep 1; Tick $env:COMPUTERNAME }; # ยกเลิกแล้วเครื่องที่พร้อมยังถูกติ๊กค้างไว้
  Page 'คลังอัปเดต'; Start-Sleep 1; Idle; Tick $small; Press 'ลบ'; Start-Sleep 1; Shot '17-store-delete'; Press 'ลบออกจากคลัง'; Start-Sleep 2; Idle; if (Get-ChildItem C:\lab-store -Recurse -File) { throw 'not deleted' }
  } finally { Shot '17-store-end'; Page 'กลุ่มเครื่อง' } # ขั้นถัดไปเริ่มที่หน้านี้
}
Step '15-narrow' { # หน้าต่างแคบสุด: ช่องค้นหาต้องยังเห็นและกว้างพอ
  $w = (Wins | Where-Object { $_.Current.Name -eq 'IT Toolbox' }).GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern); $r = (Wins)[0].Current.BoundingRectangle; $w.Resize(1000, 700); Start-Sleep 1; Shot '15-narrow-window'
  $f = (Find 'ค้นหาในตาราง' $Edit).Current; $off = $f.IsOffscreen; $box = $f.BoundingRectangle; $w.Resize($r.Width, $r.Height); Start-Sleep 1; if ($off -or $box.Width -lt 200) { throw "search box $box" }
}
Step '15-peek' { # กดปุ่มรูปตาค้าง ต้องมีหน้าต่างรหัสผ่านขึ้นใต้ช่อง ปล่อยแล้วต้องหาย
  Add-Type -Namespace T -Name M -MemberDefinition '[DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e); [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f); [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(System.Drawing.Point p);' -ReferencedAssemblies System.Drawing
  $app.Refresh(); $front = { [T.M]::SetWindowPos($app.MainWindowHandle, [IntPtr][int]$args[0], 0, 0, 0, 0, 3) | Out-Null }; & $front -1; [T.M]::keybd_event(27, 1, 0, [UIntPtr]::Zero); [T.M]::keybd_event(27, 1, 2, [UIntPtr]::Zero); Start-Sleep 1 # Windows 11 เปิด Start กับ Terminal บังอยู่
  Fill 'รหัสผ่าน Windows' 'Il1O0_&ก '; $r = (Find 'รหัสผ่าน Windows' $Edit).Current.BoundingRectangle; $h = $r.Height; $under = New-Object Drawing.Point ([int]($r.X + $h * 0.6)), ([int]($r.Bottom + $h * 0.6)); $main = [T.M]::WindowFromPoint($under)
  [Windows.Forms.Cursor]::Position = New-Object Drawing.Point ([int]($r.Right - $h * 0.35)), ([int]($r.Y + $h / 2)); Start-Sleep 1
  try { [T.M]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep 1; Shot '15-peek-held'; $held = [T.M]::WindowFromPoint($under) } finally { [T.M]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero) }
  Start-Sleep 1; if ($held -eq $main) { throw 'not shown' }; if ([T.M]::WindowFromPoint($under) -ne $main) { throw 'still shown' }
  for ($n = 0; $n -lt 3 -and ($n -eq 0 -or $held -eq $main); $n++) { [T.M]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [T.M]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep 1 # หน้าต่างอื่นของเครื่องทดสอบแย่ง focus ได้ จึงคลิกปุ่มแล้วลองใหม่
  try { 1..5 | ForEach-Object { [T.M]::keybd_event(32, 57, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 100 }; Shot '15-peek-key'; $held = [T.M]::WindowFromPoint($under) } finally { [T.M]::keybd_event(32, 57, 2, [UIntPtr]::Zero) } } # ในภาพต้องไม่มีช่องว่างเพิ่มในรหัสผ่าน
  Start-Sleep 1; if ($held -eq $main) { throw 'key: not shown' }; if ([T.M]::WindowFromPoint($under) -ne $main) { throw 'key: still shown' }; Fill 'รหัสผ่าน Windows' ''; & $front -2
}
Step '15-account' { # ใส่บัญชีที่หน้าเดียว หน้าอื่นต้องเปลี่ยนตาม และ Windows กับ Linux ไม่ปนกัน
  function User($box, $want) { $v = (Find $box $Edit).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value; if ($v -ne $want) { throw "$box`: got '$v', want '$want'" } }
  $top = 'บัญชีผู้ดูแล (ถ้าต่างเครื่อง)'; Fill 'บัญชี Windows' 'LAB\one'; Fill 'บัญชี Linux' 'root'; Page 'Inventory'; User $top 'LAB\one'; Choose 'ระบบ' 'Linux*'; User $top 'root'; Choose 'ระบบ' 'Windows'; User $top 'LAB\one'; Fill $top 'LAB\two'
  Page 'ตั้งเวลา'; Page 'เครื่องอื่น'; Start-Sleep 1; User 'บัญชี Windows' 'LAB\two'; User 'บัญชี Linux' 'root'; Shot '15-account-later'; Fill 'บัญชี Windows' ''; Fill 'บัญชี Linux' ''; Page 'กลุ่มเครื่อง'; User 'บัญชี Windows' ''; User 'บัญชี Linux' ''
}
Step '15-later' { # ตั้งเวลาที่เครื่องนี้เองผ่านหน้ากลุ่ม แล้วยกเลิกจากหน้าตั้งเวลา; ต้องไม่ติดตั้งอะไร
  Tick $env:COMPUTERNAME; Press 'ติดตั้งโปรแกรม'; Start-Sleep 2; Copy-Item C:\lab\ittb-app.exe C:\lab\ittb-slow.exe; $f = [IO.File]::OpenWrite('C:\lab\ittb-slow.exe'); $f.SetLength(2GB); $f.Close() # ไฟล์ใหญ่: การตั้งเวลาต้องนานพอให้เปิดอีกหน้าก่อนเสร็จ
  Fill 'ไฟล์ติดตั้ง' 'C:\lab\ittb-slow.exe'; Fill 'คำสั่งเงียบหรือตัวเลือกเพิ่ม (อย่าใส่รหัสผ่าน ผู้ใช้เครื่องนั้นอาจเห็นได้)' '/S'; Choose 'ทำเมื่อ' 'ตามเวลาที่กำหนด'; Start-Sleep 1; Fill 'เริ่มได้ตั้งแต่' "$((Get-Date).AddDays(1).ToString('yyyy-MM-dd')) 22:00"; Shot '15-later-ask'
  Press 'ตรวจก่อนติดตั้ง'; Await 'ตั้งเวลา'; Start-Sleep 1; Shot '15-later-check'; Press 'ตั้งเวลา'; Start-Sleep -Milliseconds 300; Page 'ตั้งเวลา'; $early = (Text) -notcontains 'รอเวลา'; Idle 300; Start-Sleep 1; $t = Text; if ($t -notcontains 'ตั้งเวลาครบ 1 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'
  Start-Sleep 1; if (!$early) { throw 'the job was saved before the page was open' }; Shot '15-later-list' # เปิดหน้านี้ก่อนตั้งเสร็จ งานต้องขึ้นเอง
  if ((Text) -notcontains 'รอเวลา') { throw "list: $((Text) -join ' | ')" }; if (!(Get-ScheduledTask -TaskPath \ITToolbox\ | Where-Object TaskName -like 'later-*')) { throw 'no task' }
  $row = Find 'รอเวลา' ([Windows.Automation.ControlType]::Text); $p = [Windows.Automation.TreeWalker]::ControlViewWalker; while ($row -and $row.Current.ControlType -ne [Windows.Automation.ControlType]::DataItem) { $row = $p.GetParent($row) }; $row.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
  Press 'ยกเลิกหรือเอาออก'; Start-Sleep 1; Press 'เก็บงานไว้'; Start-Sleep 1; if ((Text) -notcontains 'รอเวลา') { throw 'not kept' }; Press 'ยกเลิกหรือเอาออก'; Start-Sleep 1; Shot '15-later-cancel'; Press 'ยกเลิกงาน'; Start-Sleep 2; Idle; Start-Sleep 1; if ((Text) -contains 'รอเวลา') { throw 'still listed' }; if (Get-ScheduledTask -TaskPath \ITToolbox\ | Where-Object TaskName -like 'later-*') { throw 'task left' }; if (Test-Path 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\ITTBExe') { throw 'installed too early' }
}
Step '15-pick' { # เลือกวันเวลาด้วยการคลิก: ช่องต้องเปลี่ยนตาม
  Page 'ตั้งเวลา'; Page 'เครื่องนี้'; $v = { (Find 'เริ่ม' $Edit).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value }; Fill 'เริ่ม' '2027-01-31 08:00'
  Press 'เลือก เริ่ม'; Start-Sleep 1; Press 'เดือนถัดไป'; Page '14 กุมภาพันธ์ 2027'; Choose 'ชั่วโมง' '21'; Choose 'นาที' '45'; Start-Sleep 1; if (!(Find 'เดือนถัดไป' $Btn)) { throw 'calendar closed after choosing the time' }; Shot '15-pick-open'; if ((& $v) -ne '2027-02-14 21:45') { throw "picked: $(& $v)" }
  Press 'คืนนี้ 22:00'; Start-Sleep 1; if ((& $v) -ne (Get-Date -Format 'yyyy-MM-dd 22:00')) { throw "tonight: $(& $v)" }; if (Find 'เดือนถัดไป' $Btn) { throw 'still open' }
}
Step '15-later-auto' { # เปิดหน้านี้ค้างไว้: งานที่ถึงเวลาต้องขึ้นผลเองโดยไม่กดอะไร
  Page 'กลุ่มเครื่อง'; Tick $env:COMPUTERNAME; Press 'ติดตั้งโปรแกรม'; Start-Sleep 2; Fill 'ไฟล์ติดตั้ง' 'C:\lab\ittb-app.exe'; Fill 'คำสั่งเงียบหรือตัวเลือกเพิ่ม (อย่าใส่รหัสผ่าน ผู้ใช้เครื่องนั้นอาจเห็นได้)' '/S'; Choose 'ทำเมื่อ' 'ตามเวลาที่กำหนด'; Start-Sleep 1
  (Find 'เลือก เริ่มได้ตั้งแต่' $Btn).SetFocus(); Press 'เลือก เริ่มได้ตั้งแต่'; Start-Sleep 1; if (!(Find 'เดือนถัดไป' $Btn)) { throw 'calendar did not open' }; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1; if ((Find 'เดือนถัดไป' $Btn) -or !(Find 'ตรวจก่อนติดตั้ง' $Btn)) { throw 'Esc must close the calendar only' }
  $at = (Get-Date).AddMinutes(2); Fill 'เริ่มได้ตั้งแต่' $at.ToString('yyyy-MM-dd HH:mm'); Fill 'เริ่มได้ถึงเวลา' $at.AddHours(1).ToString('HH:mm'); Press 'ตรวจก่อนติดตั้ง'; Await 'ตั้งเวลา'; Start-Sleep 1; Press 'ตั้งเวลา'; Start-Sleep 3; Await 'ตกลง'; Press 'ตกลง'; Page 'ตั้งเวลา'; Page 'เครื่องอื่น'
  if ((Text) -notcontains 'รอเวลา') { throw "list: $((Text) -join ' | ')" }; for ($n = 0; $n -lt 72 -and !((Text) -like '*จบแล้ว 1 งาน*'); $n++) { Start-Sleep 5 }; $t = Text; "      $($t -like '*จบแล้ว*')"; Shot '15-later-auto'; if (!($t -like '*จบแล้ว 1 งาน · ตรวจสอบผลล่าสุดเมื่อ*')) { throw "no result by itself: $($t -join ' | ')" }
  $k = Get-ItemProperty HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\ITTBExe; if ($k.DisplayVersion -ne '1.0.0') { throw 'not installed' }; Start-Process "$($k.UninstallString)".Trim('"') /S -Wait
}
Step '16-audit' { Page 'บันทึกการทำงาน'; Idle; if (!((Text) -like '*ไม่พบการแก้ไข*')) { throw 'chain' } # จอเล็กเห็นไม่ครบทุกแถว จึงค้นหาทีละคำ
  foreach ($q in 'สร้างงานตั้งเวลา', 'ย้อนไฟล์', '192.0.2.1', 'ส่งไฟล์', 'ติดตั้งโปรแกรม', 'ย้อนกลับโปรแกรม') { Fill 'ค้นหาในตาราง' $q; Start-Sleep 1; if ((Text) -notcontains $q) { Get-Content "$env:ProgramData\ITToolbox\Audit\audit-*.log" -Encoding UTF8 | Write-Host; throw "no $q" } }; Fill 'ค้นหาในตาราง' ''
}
Step '16-audit-topic' { Page 'ส่งไฟล์'; $t = Text; if ($t -notcontains 'ส่งไฟล์' -or $t -contains 'ติดตั้งโปรแกรม' -or $t -contains 'สร้างงานตั้งเวลา') { throw "send only: $($t -join ' | ')" }; Shot '16-audit-send'; Press 'รีเฟรช'; Idle; if ((Text) -contains 'สร้างงานตั้งเวลา') { throw 'topic lost after refresh' }; Page 'ติดตั้งและถอน'; if ((Text) -notcontains 'ติดตั้งโปรแกรม') { throw 'no install' }; Page 'ทั้งหมด' }
Step '16-audit-wide' { $seen = { !(Find 'เก็บย้อนหลัง' $Combo).Current.IsOffscreen }; if (!(& $seen)) { throw 'hidden before' }; Press 'ขยายตาราง'; Start-Sleep 1; Shot '16-audit-wide'; if (& $seen) { throw 'not wide' }; Press 'ย่อตาราง'; Start-Sleep 1; if (!(& $seen)) { throw 'not back' } }
Step '16-audit-days' {
  Choose 'ช่วงวันที่ดู' 'วันนี้'; Start-Sleep 1; if ((Text) -notcontains 'สำเร็จ') { throw 'today is empty' }; Choose 'ช่วงวันที่ดู' 'กำหนดเอง'; Start-Sleep 1; Fill 'ตั้งแต่วันที่' '2020-01-01'; Fill 'ถึงวันที่' '2020-01-31'; Press 'แสดง'; Start-Sleep 1; Shot '16-audit-custom'
  if ((Text) -contains 'สำเร็จ') { throw 'old range is not empty' }; Choose 'ช่วงวันที่ดู' 'ทุกวัน'
}
Step '14-switch-while-busy' { # สลับหัวข้อขณะยังตรวจอยู่: หัวข้อใหม่ต้องโหลดเองเมื่องานก่อนเสร็จ
  Page 'อัปเดตและไดรเวอร์'; Press 'ตรวจสอบ'; Page 'ไดรเวอร์ในเครื่อง'; Idle 300; Start-Sleep 2; Idle 180
  $h = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::HeaderItem))) | ForEach-Object { $_.Current.Name } }; "      $($h -join ' | ')"; if ($h -notcontains 'อุปกรณ์') { throw 'drivers not loaded' }; Page 'มีอัปเดต'; Idle
}
Step '14-updates' { Page 'อัปเดตและไดรเวอร์'; Press 'ตรวจสอบ'; Idle 300 }
foreach ($t in 'ประวัติและย้อนกลับ', 'ไดรเวอร์ในเครื่อง') { Step "14-$t" { Page $t; Idle 180 } }
Stop-Process -Id $app.Id
if ($bad) { throw "failed: $($bad -join ', ')" }
