# กดสลับหน้า แท็บ และปุ่มอ่านข้อมูลแบบสุ่มเร็วๆ ขณะงานอื่นยังรัน; ไม่กดปุ่มที่เปลี่ยนแปลงเครื่อง
param($Exe, [int]$Seed, [int]$Minutes = 9)
New-Item -ItemType Directory -Force "$env:ProgramData\ITToolbox\Groups" | Out-Null; [IO.File]::WriteAllLines("$env:ProgramData\ITToolbox\Groups\groups.txt", @((1..12 | ForEach-Object { "ลอง`twindows`t192.0.2.$_" }) + (2..5 | ForEach-Object { "ลอง`twindows`t127.0.0.$_" }))) # มีเครื่องปิดอยู่ = มีงานค้างให้สลับหน้าระหว่างรอ
. "$PSScriptRoot\..\uia.ps1" $Exe
$rnd = New-Object Random $Seed; $bug = 0; $acts = New-Object Collections.Generic.List[string]; $seen = @{}; $count = @{}
$safe = 'รีเฟรช', 'ตรวจสอบ', 'ตรวจสถานะ', 'อ่านข้อมูล', 'ตรวจสอบผล', 'แสดง', 'วิเคราะห์', 'สร้างแผนภาพ', 'ดูพอร์ตที่ใช้งานในเครื่อง', 'ค้นหา', 'สแกน', 'สแกนซ้ำ', 'สแกนสิ่งตกค้าง', 'ดู log', 'ยกเลิก', 'ทดสอบ', '+', '−', 'ขยายตาราง', 'รายละเอียด', 'แสดงแผนภาพเชื่อมต่อ'
$junk = "'", '[', ']*%', '"', '192', 'a', '', '  ', 'ก็', '#(', '\', '%%', "O'Brien [x]"
function Inside($w) { $w.FindAll($S::Descendants, [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.IsEnabled -and !$_.Current.IsOffscreen } }
Add-Type 'using System; using System.Runtime.InteropServices; public class Ms { [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, IntPtr e); [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'; $null = [Ms]::SetProcessDPIAware()
# เมาส์จริงเหมือนคนกด: สั่งผ่าน UI Automation แล้วมีหน้าต่างเปิดซ้อน คำสั่งจะค้างจนหน้าต่างปิด
function Click($e) { $r = $e.Current.BoundingRectangle; $null = [Ms]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); [Ms]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [Ms]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }
function Act($t) { $acts.Add("$((Get-Date).ToString('HH:mm:ss.f')) $t") }
function Size($w) { $p = Get-Process -Id $app.Id; "memory $w $([int]($p.PrivateMemorySize64 / 1MB)) MB private, handles $($p.HandleCount), threads $($p.Threads.Count)" }
$end = (Get-Date).AddMinutes($Minutes); $n = 0; $tell = Get-Date
while ((Get-Date) -lt $end) {
  if ($app.HasExited) { "BUG   the program closed itself, code $($app.ExitCode)"; $bug++; break }
  if ((Get-Date) -ge $tell) { Size "at $([int]($Minutes - ($end - (Get-Date)).TotalMinutes)) min"; $tell = (Get-Date).AddMinutes(3) }
  try {
    $ws = @(Wins); if (!$ws) { Start-Sleep -Milliseconds 300; continue }
    $ok = Find 'ตกลง' $Btn
    if ($ok) {
      $w = $ok; while ($w.Current.ControlType -ne [Windows.Automation.ControlType]::Window) { $w = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($w) }
      $t = (@($w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty ([Windows.Automation.ControlType]::Text))) | Select-Object -First 5 | ForEach-Object { $_.Current.Name }) -join ' / ') -replace '\s+', ' '
      if ($t -like '*เกิดข้อผิดพลาด*') { $bug++; Shot "bug-$Seed-$bug"; "BUG   $t"; $acts | Select-Object -Last 8 | ForEach-Object { "        $_" } }
      elseif (!$seen[$t]) { $seen[$t] = 1; "note  $t   <- $($acts | Select-Object -Last 1)" }
      Click $ok; Start-Sleep -Milliseconds 300; continue
    }
    $w = if ($ws.Count -gt 1) { $ws | Where-Object { $_.Current.Name -ne 'IT Toolbox' } | Select-Object -First 1 } else { $ws[0] }; if (!$w) { $w = $ws[0] }
    $k = $rnd.Next(100)
    if ($k -lt 55) { $e = @($w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $Radio)) | Where-Object { $_.Current.IsEnabled -and !$_.Current.IsOffscreen }); if ($e) { $p = $e[$rnd.Next($e.Count)]; Act "tab $($p.Current.Name)"; Click $p } }
    elseif ($k -lt 88) { $e = @($w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $Btn)) | Where-Object { $_.Current.IsEnabled -and !$_.Current.IsOffscreen -and $safe -contains $_.Current.Name }); if ($e) { $p = $e[$rnd.Next($e.Count)]; Act "button $($p.Current.Name)"; Click $p } }
    elseif ($k -lt 95) { $e = @($w.FindAll($S::Descendants, (Cond $A::ControlTypeProperty $Edit)) | Where-Object { !$_.Current.IsOffscreen -and $_.Current.Name -like '*ค้นหา*' }); if ($e) { $v = $junk[$rnd.Next($junk.Count)]; Act "search $v"; $e[0].GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v) } }
    else { $h = Find 'เครื่องเป้าหมาย' $Edit; if ($h) { $v = '', '192.0.2.1', '127.0.0.5', 'no-such-pc'; $v = $v[$rnd.Next(4)]; Act "target '$v'"; $h.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v) } }
    $n++; $last = ($acts | Select-Object -Last 1) -replace '^\S+ ', ''; $count[$last] = 1 + $count[$last]
  } catch { if ($_.Exception.ToString() -match 'Exception of type|ElementNotAvailable|ElementNotEnabled|not supported|Unsupported|no longer') { continue }; $m = "$($_.Exception.Message)"; if (!$seen[$m]) { $seen[$m] = 1; "raise $m   <- $($acts | Select-Object -Last 1)" } }
  Start-Sleep -Milliseconds $rnd.Next(30, 900)
}
"seed ${Seed}: $n actions, $($count.Count) different, $bug bugs"; $p = Get-Process -Id $app.Id -ErrorAction SilentlyContinue; if ($p) { "memory $([int]($p.WorkingSet64 / 1MB)) MB, handles $($p.HandleCount), threads $($p.Threads.Count)" }; Shot "end-$Seed"
$c = Find 'ยกเลิก' $Btn; if ($c -and !$c.Current.IsOffscreen) { Click $c }; Start-Sleep 90; Size 'after 90 s of rest'
# หลังกดมั่ว โปรแกรมต้องยังใช้ได้และปิดได้
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error'; StartTime = (Get-Date).AddMinutes(-$Minutes - 2) } -ErrorAction SilentlyContinue | Where-Object { $_.Message -match 'ITToolbox' } | Select-Object -First 3 | ForEach-Object { $bug++; "BUG   crash: $($_.Message.Substring(0, [Math]::Min(700, $_.Message.Length)))" }
exit $bug
