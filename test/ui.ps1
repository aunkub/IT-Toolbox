# เปิดโปรแกรมที่ติดตั้งแล้ว กดทุกหน้าผ่าน UI Automation และเก็บภาพไว้ใน out\
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
$out = "$pwd\out"; New-Item -ItemType Directory -Force $out | Out-Null; $bad = @()
[Console]::OutputEncoding = [Text.Encoding]::UTF8
try { Set-DisplayResolution 1600 900 -Force } catch { "resolution: $_" }
$A = [Windows.Automation.AutomationElement]; $S = [Windows.Automation.TreeScope]
function Cond($prop, $v) { New-Object Windows.Automation.PropertyCondition($prop, $v) }
$app = Start-Process "$env:ProgramFiles\ITToolbox\ITToolbox.exe" -PassThru; Start-Sleep 10
function Wins { $A::RootElement.FindAll($S::Children, (Cond $A::ProcessIdProperty $app.Id)) }
function Find($name, $type) {
  $c = New-Object Windows.Automation.AndCondition((Cond $A::NameProperty $name), (Cond $A::ControlTypeProperty $type))
  foreach ($w in Wins) { $e = $w.FindFirst($S::Descendants, $c); if ($e) { return $e } }
}
$Btn = [Windows.Automation.ControlType]::Button; $Radio = [Windows.Automation.ControlType]::RadioButton; $Edit = [Windows.Automation.ControlType]::Edit
function Press($name) { $e = Find $name $Btn; if (!$e) { throw "no button $name" }; $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Page($name) { $e = Find $name $Radio; if (!$e) { throw "no page $name" }; $e.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep 2 }
function Fill($name, $v) { $e = Find $name $Edit; if (!$e) { throw "no box $name" }; $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
function Idle($max = 90) { for ($i = 0; $i -lt $max; $i++) { Start-Sleep 1; $c = Find 'ยกเลิก' $Btn; if (!$c -or $c.Current.IsOffscreen) { return } } ; throw 'still busy' }
function Shot($n) {
  $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $p = New-Object Drawing.Bitmap $b.Width, $b.Height
  $g = [Drawing.Graphics]::FromImage($p); $g.CopyFromScreen(0, 0, 0, 0, $p.Size); $p.Save("$out\$n.png"); $g.Dispose(); $p.Dispose()
}
function Step($n, [scriptblock]$do) {
  try { & $do; Start-Sleep 1; Shot $n; "ok    $n" } catch { Shot $n; "FAIL  $n  $_"; $script:bad += $n }
  # กล่องข้อความที่ค้างอยู่ = มีข้อผิดพลาด: บันทึกข้อความแล้วปิด
  $ok = Find 'ตกลง' $Btn
  if ($ok) {
    $w = $ok; while ($w.Current.ControlType -ne [Windows.Automation.ControlType]::Window) { $w = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($w) }
    $t = $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::Text))) | Select-Object -First 4 | ForEach-Object { $_.Current.Name }
    $t = @($t) + @($w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $Edit)) | ForEach-Object { $_.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value })
    "      dialog: $($t -join ' / ')"; $script:bad += "$n (dialog)"; $ok.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1
  }
}
$ip = (Get-NetRoute 0.0.0.0/0 | Sort-Object RouteMetric | Select-Object -First 1 | ForEach-Object { Get-NetIPAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 } | Select-Object -First 1).IPAddress
New-Item -ItemType Directory -Force C:\lab | Out-Null; fsutil file createnew C:\lab\big.bin 50000000 | Out-Null; New-Item -ItemType Directory -Force C:\lab\sub\deep | Out-Null; fsutil file createnew C:\lab\sub\deep\inner.bin 30000000 | Out-Null

Step '01-dashboard' { Idle }
Step '02-scan' { Page 'สแกนเครือข่าย'; Fill 'วง IP' "$ip"; Press 'สแกน'; Idle }
Step '03-flow' { Page 'แผนภาพเชื่อมต่อ'; Fill 'IP ที่ต้องการ' "$ip, 192.0.2.1"; Press 'สร้างแผนภาพ'; Idle }
Step '04-tracert' { Page 'ทดสอบเครือข่าย'; Fill 'ปลายทาง' '127.0.0.1'; Press 'Tracert'; Idle; Press 'IP Config'; Idle }
Step '05-ports-used' { Page 'พอร์ต'; Press 'ดูพอร์ตที่ใช้งานในเครื่อง'; Idle }
Step '06-inventory' { Page 'Inventory'; Press 'อ่านข้อมูล'; Idle }
$n = 0; foreach ($t in 'เครือข่าย', 'โปรแกรมที่ทำงาน', 'ไดรฟ์', 'Services') { $n++; Step "06-inventory-$n" { $r = Find $t $Radio; if ($r) { $r.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() } else { Press $t }; Idle } }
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
Step '11-clean' { Page 'ล้างไฟล์ขยะ'; Press 'ตรวจสอบ'; Idle 180 }
Step '12-changes' { Page 'ไฟล์ที่เปลี่ยน'; Fill 'โฟลเดอร์' 'C:\lab'; Press 'ค้นหา'; Idle }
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
Stop-Process -Id $app.Id
if ($bad) { throw "failed: $($bad -join ', ')" }
