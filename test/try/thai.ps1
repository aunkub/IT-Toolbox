# ภูมิภาคไทย (ปี พ.ศ., วัน/เดือน/ปี): ข้อความจากเครื่องมือของ Windows ต้องยังอ่านถูก
param($Exe, $As)
[Console]::OutputEncoding = [Text.Encoding]::UTF8; $bad = 0; $null = [Reflection.Assembly]::LoadFrom($Exe); $U = [ITToolbox.Updates]; $x = New-Object ITToolbox.Ctx
"$As culture $((Get-Culture).Name)  today $((Get-Date).ToString())"
$o = (dism /online /english /get-packages /format:list) -split "`r?`n"; $o | Select-String 'Install Time' | Select-Object -First 3 | ForEach-Object { "      dism says: $_" }
[Threading.Thread]::CurrentThread.CurrentCulture = 'en-US' # เหมือน Program.cs
$n = 0; foreach ($p in $U::DismList([string[]]$o)) { $k = Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages\$($p.Item1)"; if (!$k.InstallTimeHigh) { continue }; $n++
  $real = [DateTime]::FromFileTime(([long]$k.InstallTimeHigh -shl 32) + ([long]$k.InstallTimeLow -band 0xFFFFFFFFL)); if (!$p.Item4 -or [Math]::Abs(($real - $p.Item4).TotalMinutes) -gt 2) { $bad++; "FAIL  dism time: $($p.Item4), registry $real" } else { "ok    dism time $($p.Item4)" } }
"      $n compared"
$st = "$env:TEMP\st-$As.html"; $q = Start-Process $Exe "/selftest $st" -Wait -PassThru; $h = Get-Content $st -Raw -Encoding UTF8; "      self-test exit $($q.ExitCode)"; if ($q.ExitCode) { $bad++; ([Net.WebUtility]::HtmlDecode(([regex]::Replace($h, '(?s)<style.*?</style>', '') -replace '</tr>', "`n" -replace '</t[dh]>', ' | ' -replace '<[^>]+>', '')) -split "`n") | Where-Object { $_ -match 'ไม่' } | Select-Object -First 15 | ForEach-Object { "FAIL  $_" } }
exit $bad
