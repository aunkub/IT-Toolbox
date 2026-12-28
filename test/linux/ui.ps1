# กดหน้าจอโปรแกรมกับเครื่อง Linux จริง: เชื่อมต่อครั้งแรก ดูทุกหน้า อัปเดต ย้อนกลับ ลบไฟล์ ล้างไฟล์ขยะ และถอนแพ็กเกจ (รหัสผ่านอยู่ใน env PW)
param($Exe, $Ip, $User, [scriptblock]$Ask) # Ask: ถามเครื่อง Linux โดยตรงเพื่อเทียบผล
Remove-Item "$env:ProgramData\ITToolbox\Ssh" -Recurse -Force -ErrorAction SilentlyContinue # ให้ถามลายนิ้วมือใหม่
. "$PSScriptRoot\..\uia.ps1" $Exe
$Combo = [Windows.Automation.ControlType]::ComboBox
function Choose($name, $item) {
  $i = $null # กันค่า $i ของผู้เรียก
  $c = Find $name $Combo; if (!$c) { throw "no list $name" }; $x = $c.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern); $x.Expand()
  for ($k = 0; $k -lt 10 -and !$i; $k++) { Start-Sleep 1; $i = $c.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -like $item } }; if (!$i) { throw "no $item" }; $i.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); $x.Collapse()
}

Step 'linux-01-first-connect' { Choose 'ระบบ' 'Linux*'; Fill 'เครื่องเป้าหมาย' $Ip; Fill 'บัญชีผู้ดูแล (ถ้าต่างเครื่อง)' $User; Fill 'รหัสผ่าน' $env:PW; Press 'รีเฟรช'; Await 'เชื่อถือและเชื่อมต่อ' }
Step 'linux-02-dashboard' { Press 'เชื่อถือและเชื่อมต่อ'; Start-Sleep 1; Idle }
Step 'linux-03-ports' { Page 'พอร์ต'; Press 'ดูพอร์ตที่ใช้งานในเครื่อง'; Idle }
Step 'linux-04-inventory' { Page 'Inventory'; Press 'อ่านข้อมูล'; Idle }
$n = 4; foreach ($t in 'ไดรฟ์', 'Services', 'โปรแกรมที่ทำงาน') { $n++; Step "linux-0$n" { Page $t; Idle } }
Step 'linux-08-firewall' { Page 'Firewall'; Idle }
Step 'linux-09-logs' { Page 'วิเคราะห์ Log'; Press 'วิเคราะห์'; Idle }
Step 'linux-10-disk' { Page 'พื้นที่ดิสก์'; Fill 'โฟลเดอร์' '/srv/lab'; Press 'สแกน'; Idle; Press 'กางหรือพับ sub dir'; Start-Sleep 1 }
Step 'linux-11-changes' { Page 'ไฟล์ที่เปลี่ยน'; Fill 'โฟลเดอร์' '/srv'; Press 'ค้นหา'; Idle }
Step 'linux-12-flow' { Page 'แผนภาพเชื่อมต่อ'; Fill 'IP ที่ต้องการ' $Ip; Press 'สร้างแผนภาพ'; Idle }
Step 'linux-13-updates' { Page 'อัปเดตและไดรเวอร์'; Press 'ตรวจสอบ'; Idle 180 }
Step 'linux-13-select-all' {
  $box = [Windows.Automation.ControlType]::CheckBox; $on = { @(Wins | ForEach-Object { $_.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $box)) } | Where-Object { $_.Current.Name -ne 'เลือกทุกแถวที่แสดง' -and $_.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'On' }).Count }
  $all = (Find 'เลือกทุกแถวที่แสดง' $box).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern); $all.Toggle(); Start-Sleep 1; $n = & $on; Shot 'linux-13-all-picked'; $all.Toggle(); Start-Sleep 1; $m = & $on; "      ticked $n, then $m"; if ($n -lt 1 -or $m) { throw 'select all' }
}
Step 'linux-14-details' { Fill 'ค้นหาในตาราง' 'ittb-demo'; Start-Sleep 1; Tick 'ittb-demo'; Press 'รายละเอียด'; Await 'ปิด' }
Step 'linux-15-confirm' { Press 'ปิด'; Start-Sleep 1; Press 'อัปเดตที่เลือก'; Await 'อัปเดต' }
Step 'linux-16-updated' { Press 'อัปเดต'; Await 'ตกลง'; Shot 'linux-16-done'; Press 'ตกลง'; Idle 180; $v = & $Ask 'cat /usr/share/ittb-demo/version'; if ($v -notlike '2.0*') { throw "version $v" } }
Step 'linux-17-history' { Page 'ประวัติและย้อนกลับ'; Idle }
Step 'linux-18-rollback' { Tick 'ittb-demo'; Press 'ย้อนกลับ'; Start-Sleep 2; $d = Find 'ย้อนกลับ?' ([Windows.Automation.ControlType]::Window); if (!$d) { $d = Wins | Where-Object { $_.Current.Name -eq 'ย้อนกลับ?' } }; if (!$d) { throw 'no question' }
  $d.FindFirst($S::Descendants, (New-Object Windows.Automation.AndCondition((Cond $A::NameProperty 'ย้อนกลับ'), (Cond $A::ControlTypeProperty $Btn)))).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Await 'ตกลง'; Shot 'linux-18-done'; Press 'ตกลง'; Idle 180
  $v = & $Ask 'cat /usr/share/ittb-demo/version'; if ($v -notlike '1.0*') { throw "version $v" } }
Step 'linux-19-drivers' { Page 'ไดรเวอร์ในเครื่อง'; Idle }
function Gone($p) { if ((& $Ask "[ -e $p ] && echo y || echo n") -like 'y*') { throw "still there: $p" } }
Step 'linux-20-delete' { & $Ask 'mkdir -p /srv/lab/ui; echo x > /srv/lab/ui/a'; Page 'พื้นที่ดิสก์'; Press 'สแกน'; Idle; Tick 'ui'; Press 'ลบที่เลือก'; Await 'ลบ'; Shot 'linux-20-ask'; Press 'ลบ'; Start-Sleep 1; Idle; Gone '/srv/lab/ui' }
Step 'linux-21-protected' { Fill 'โฟลเดอร์' '/'; Press 'สแกน'; Idle; Tick 'etc'; Press 'ลบที่เลือก'; Await 'ตกลง'; Shot 'linux-21-refused'; Press 'ตกลง'; if ((& $Ask 'ls /etc/passwd') -notlike '/etc/passwd*') { throw 'etc' } }
Step 'linux-22-clean' { & $Ask 'echo x > /tmp/ui-old'; Page 'ล้างไฟล์ขยะ'; Fill 'เก่ากว่า (วัน)' '0'; Press 'ตรวจสอบ'; Idle; Shot 'linux-22-found'; Tick 'Log ที่หมุนแล้ว'; Press 'ลบที่เลือก'; Await 'ลบ'; Shot 'linux-22-ask'; Press 'ลบ'; Await 'ตกลง'; Press 'ตกลง'; Start-Sleep 1; Idle; Gone '/tmp/ui-old' }
Step 'linux-23-purge' { & $Ask 'dpkg -i /srv/child/child.deb || rpm -i /srv/child/child.rpm'; Page 'ถอนโปรแกรม'; Press 'รีเฟรช'; Idle; Fill 'ค้นหาในตาราง' 'ittb-demo'; Start-Sleep 1; Shot 'linux-23-list'; Tick 'ittb-demo'; Press 'ถอนการติดตั้ง'; Await 'ยืนยันถอน'; Shot 'linux-23-ask'; Press 'ยืนยันถอน'; Await 'ตกลง'; Shot 'linux-23-done'; Press 'ตกลง'; Start-Sleep 1; Idle; Gone '/usr/share/ittb-demo'; Gone '/opt/ittb' }
function Text { foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name } } }
Step 'linux-24-group' { # กลุ่มเดียวมี Windows, Linux และเครื่องที่ปิดอยู่
  Page 'กลุ่มเครื่อง'; foreach ($i in @('Windows', "$env:COMPUTERNAME, 192.0.2.1"), @('Linux*', $Ip)) { Press 'เพิ่มเครื่อง'; Start-Sleep 2; Fill 'ชื่อกลุ่ม' 'ผสม'; Choose 'ระบบของเครื่องที่เพิ่ม' $i[0]; Fill 'ชื่อเครื่องหรือ IP (หลายเครื่องคั่นด้วย , หรือขึ้นบรรทัดใหม่)' $i[1]; Press 'เพิ่ม'; Start-Sleep 1 }
  Fill 'บัญชี Linux' $User; Fill 'รหัสผ่าน Linux' 'wrong'; Press 'ตรวจสถานะ'; Start-Sleep 1; Idle; if ((Text) -notcontains 'บัญชีไม่ผ่าน') { throw "wrong password: $((Text) -join ' | ')" }; Fill 'รหัสผ่าน Linux' $env:PW; Press 'ตรวจสถานะ'; Start-Sleep 1; Idle; $n = @(Text | Where-Object { $_ -eq 'ออนไลน์' }).Count; if ($n -ne 2) { throw "$n online: $((Text) -join ' | ')" }
}
Step 'linux-25-send' {
  $f = "$env:TEMP\ittb ส่ง.txt"; Set-Content $f 'hello'; (Find 'เลือกทุกแถวที่แสดง' ([Windows.Automation.ControlType]::CheckBox)).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Press 'ส่งไฟล์'; Start-Sleep 2; Fill 'ไฟล์หรือโฟลเดอร์ที่จะส่ง' $f; Fill 'วางในโฟลเดอร์นี้บน Windows' 'C:\ittb-in'; Fill 'วางในโฟลเดอร์นี้บน Linux' '/opt/ittb-in'; Shot 'linux-25-ask'; Press 'เริ่มส่ง'; Start-Sleep 2; Idle; Start-Sleep 1; Shot 'linux-25-result'
  $t = Text; if ($t -notcontains 'ยังไม่ได้รับ 1 จาก 3 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'; if ((Get-Content 'C:\ittb-in\ittb ส่ง.txt') -ne 'hello' -or (& $Ask 'cat /opt/ittb-in/*.txt') -notlike 'hello*') { throw 'not sent' }
}
Step 'linux-25-install' { # ติดตั้งจาก repository (linux-23 ถอนไปแล้ว) แล้วย้อนกลับจากหน้าเดียวกัน; เครื่องที่ปิดอยู่ยังถูกติ๊กค้างจากการส่งไฟล์
  Tick '192.0.2.1'; Tick $Ip; Press 'ติดตั้งโปรแกรม'; Start-Sleep 2; Fill 'หรือชื่อแพ็กเกจจาก repository (คั่นด้วยช่องว่าง)' 'ittb-demo'; Shot 'linux-25-install-ask'; Press 'ตรวจก่อนติดตั้ง'; Await 'ติดตั้ง'; Start-Sleep 1; Shot 'linux-25-install-check'; Press 'ติดตั้ง'; Start-Sleep 2; Idle 150; Start-Sleep 1; Shot 'linux-25-install-result'
  $t = Text; if ($t -notcontains 'ติดตั้งครบ 1 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'; if ((& $Ask 'cat /usr/share/ittb-demo/version') -notlike '2.0*') { throw 'not installed' }
  Press 'ย้อนกลับ'; Start-Sleep 2; Tick 'ittb-demo'; Shot 'linux-25-undo'; Press 'ย้อนกลับที่เลือก'; Start-Sleep 1; Press 'ยืนยันย้อนกลับ'; Start-Sleep 2; Idle 150; Start-Sleep 1; $t = Text; if ($t -notcontains 'ย้อนกลับครบ 1 เครื่อง') { throw "result: $($t -join ' | ')" }; Press 'ตกลง'; Gone '/usr/share/ittb-demo'
}
Step 'linux-26-audit' { Page 'บันทึกการทำงาน'; Idle; foreach ($q in 'ถอน ittb-demo', $Ip, 'ส่งไฟล์', 'ติดตั้งโปรแกรม', 'ย้อนกลับโปรแกรม') { Fill 'ค้นหาในตาราง' $q; Start-Sleep 1; if ((Text) -notcontains $q) { throw "no $q" } } }
Stop-Process -Id $app.Id
if ($bad) { throw "failed: $($bad -join ', ')" }
