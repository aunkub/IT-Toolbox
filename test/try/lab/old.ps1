# หน้าจอที่ต้องเตือนเมื่อเครื่องเป็น Server 2016; ต่อจาก ui.ps1 ซึ่งสร้างกลุ่มไว้แล้ว
[Net.ServicePointManager]::SecurityProtocol = 'Tls12' # PowerShell ไม่เปิดให้เอง ตัวโปรแกรมเปิดเอง
$null = New-Item -ItemType Directory -Force "$env:ProgramData\ITToolbox\Groups"; [IO.File]::WriteAllText("$env:ProgramData\ITToolbox\Groups\groups.txt", "Servers`twindows`t$env:COMPUTERNAME`r`n")
. C:\OEM\test\uia.ps1 "$env:ProgramFiles\ITToolbox\ITToolbox.exe"
function Text { foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name } } }
$null = [Reflection.Assembly]::LoadFrom("$env:ProgramFiles\ITToolbox\ITToolbox.exe"); $St = [ITToolbox.Store]; $x = New-Object ITToolbox.Ctx; $St::Spare = 1; $null = $St::Use('C:\lab-store', $false, $x)
$b = $St::Newest($St::Search([string[]]@('Windows Server 2016'), 'x64', $x)); "offered by the store: $(($b | ForEach-Object Label) -join ', ')"; if ($b | Where-Object Kind -eq $St::Net) { 'FAIL .NET is offered' }; $b | ForEach-Object { "$($_.Label) $($St::Fetch($_, $x))" }
Step 'old-group' { Page 'กลุ่มเครื่อง'; Press 'ตรวจสถานะ'; Idle; $t = Text; if (!($t -like 'คำเตือน*สิ้นสุดการสนับสนุน*')) { throw "no warning: $($t -join ' | ')" } }
Step 'old-store' { Page 'คลังอัปเดต'; Start-Sleep 1; Idle }
Step 'old-check' { Page 'กลุ่มเครื่อง'; Tick $env:COMPUTERNAME; Press 'อัปเดตจากคลัง'; Start-Sleep 2; Press 'ตรวจว่าขาดอะไร'; for ($i = 0; $i -lt 300 -and !(Find 'ตกลง' $Btn) -and !(Find 'ติดตั้ง' $Btn); $i++) { Start-Sleep 1 }; Start-Sleep 1; Shot 'old-check-dialog'; $t = Text; if ($t -notcontains 'พร้อม มีคำเตือน') { throw "check: $($t -join ' | ')" }; Press 'ยกเลิก' }
Step 'old-updates' { Page 'อัปเดตและไดรเวอร์'; Press 'ตรวจสอบ'; Idle 900; Start-Sleep 1; Shot 'old-updates-list'; $t = @(Text); $n = $t | Where-Object { $_ -like '*.NET Framework*' -and $_ -like '*KB*' } | Select-Object -First 1; "      $n"; if (!$n) { throw "no .NET offered: $(($t | Where-Object { $_ -like '*KB*' }) -join ' | ')" }; Tick $n; Press 'อัปเดตที่เลือก'; Start-Sleep 2; Shot 'old-updates-ask'; $v = foreach ($w in Wins) { $w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $Edit)) | ForEach-Object { $_.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value } }; if (!(@($v) + @(Text) -like '*คำเตือน*')) { throw 'no warning' }; Press 'ยกเลิก' }
Stop-Process -Id $app.Id
if ($bad) { "FAIL $($bad -join ', ')" }
