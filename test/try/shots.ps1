# เฉพาะขั้นของคลังอัปเดตจาก ui.ps1 แล้วพิมพ์ภาพลง log
$t = Get-Content test\ui.ps1 -Raw -Encoding UTF8; $i = $t.IndexOf("Step '01-dashboard'"); $head = $t.Substring(0, $i).Replace('"$PSScriptRoot\uia.ps1" "$env:ProgramFiles\ITToolbox\ITToolbox.exe"', "`"$pwd\test\uia.ps1`" `"$pwd\src\bin\Release\net472\ITToolbox.exe`"")
function Part($n) { [regex]::Match($t, "(?ms)^Step '$n' \{.*?^\}").Value }
[IO.File]::WriteAllText("$pwd\test\try\part.ps1", $head + "`n" + (($t -split "`n" | Where-Object { $_ -like 'function *' }) -join "`n") + "`n" + (Part '15-group') + "`n" + (Part '17-store') + "`nStop-Process -Id `$app.Id`n", (New-Object Text.UTF8Encoding $true))
Stop-Process -Name WWAHost, CloudExperienceHost*, WebExperienceHost* -Force -ErrorAction SilentlyContinue
.\test\try\part.ps1
Add-Type -AssemblyName System.Drawing
foreach ($p in Get-ChildItem out\17-*.png) { $i = [Drawing.Image]::FromFile($p.FullName); $b = New-Object Drawing.Bitmap $i, 1280, 720; $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Jpeg); "SHOT $($p.BaseName)"; [Convert]::ToBase64String($m.ToArray()) -split '(.{4000})' -ne '' | ForEach-Object { "B64 $_" } }
