# เครื่องมือกดหน้าจอผ่าน UI Automation และเก็บภาพไว้ใน out\ (ใช้ร่วมกันโดย ui.ps1 และ linux\ui.ps1)
param($Exe)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
$out = "$pwd\out"; New-Item -ItemType Directory -Force $out | Out-Null; $bad = @()
[Console]::OutputEncoding = [Text.Encoding]::UTF8
try { Set-DisplayResolution 1600 900 -Force } catch { "resolution: $_" }
$A = [Windows.Automation.AutomationElement]; $S = [Windows.Automation.TreeScope]
function Cond($prop, $v) { New-Object Windows.Automation.PropertyCondition($prop, $v) }
$app = Start-Process $Exe -PassThru; Start-Sleep 10
function Wins { $A::RootElement.FindAll($S::Children, (Cond $A::ProcessIdProperty $app.Id)) }
function Find($name, $type) {
  $c = New-Object Windows.Automation.AndCondition((Cond $A::NameProperty $name), (Cond $A::ControlTypeProperty $type))
  foreach ($w in Wins) { $e = $w.FindFirst($S::Descendants, $c); if ($e) { return $e } }
}
$Btn = [Windows.Automation.ControlType]::Button; $Radio = [Windows.Automation.ControlType]::RadioButton; $Edit = [Windows.Automation.ControlType]::Edit
function Press($name) { for ($i = 0; $i -lt 10 -and !($e = Find $name $Btn); $i++) { Start-Sleep -Milliseconds 500 }; if (!$e) { throw "no button $name" }; $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
for ($i = 0; $i -lt 60 -and !(Find 'แดชบอร์ด' $Radio); $i++) { Start-Sleep 1 } # เครื่องทดสอบช้าบางครั้ง: รอจนหน้าแรกขึ้น
function Page($name) { for ($i = 0; $i -lt 20 -and !($e = Find $name $Radio); $i++) { Start-Sleep -Milliseconds 500 }; if (!$e) { throw "no page $name" }; $e.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep 2 }
function Fill($name, $v) { $e = Find $name $Edit; if (!$e) { throw "no box $name" }; $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
function Idle($max = 90) { for ($i = 0; $i -lt $max; $i++) { Start-Sleep 1; $c = Find 'ยกเลิก' $Btn; if (!$c -or $c.Current.IsOffscreen) { return } } ; throw 'still busy' }
$Combo = [Windows.Automation.ControlType]::ComboBox
function Choose($name, $item) {
  $i = $null # กันค่า $i ของผู้เรียก
  $c = Find $name $Combo; if (!$c) { throw "no list $name" }; $x = $c.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern); $x.Expand()
  for ($k = 0; $k -lt 10 -and !$i; $k++) { Start-Sleep 1; $i = $c.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -like $item } }; if (!$i) { throw "no $item" }; $i.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); $x.Collapse()
}
function Await($name) { for ($i = 0; $i -lt 90; $i++) { if (Find $name $Btn) { return }; Start-Sleep 1 }; throw "no $name" } # Idle ใช้ไม่ได้กับหน้าต่างที่มีปุ่มยกเลิกของตัวเอง
function Tick($text) { # ติ๊กช่อง "เลือก" ของแถวที่มีข้อความนี้
  for ($n = 0; $n -lt 10; $n++) { foreach ($w in Wins) { foreach ($r in $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::DataItem)))) { if ($r.FindFirst($S::Descendants, (Cond $A::NameProperty $text))) {
    $r.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); $k = $r.FindFirst($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::CheckBox))); if ($k) { $k.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }; return } } }; Start-Sleep -Milliseconds 500 } # ตารางอาจยังวาดไม่เสร็จบนเครื่องทดสอบที่ช้า
  throw "no row $text"
}
function Shot($n) {
  $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $p = New-Object Drawing.Bitmap $b.Width, $b.Height
  $g = [Drawing.Graphics]::FromImage($p); $g.CopyFromScreen(0, 0, 0, 0, $p.Size); $p.Save("$out\$n.png"); $g.Dispose(); $p.Dispose()
}
function Step($n, [scriptblock]$do) {
  if ($n -notlike '15-*') { return }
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
