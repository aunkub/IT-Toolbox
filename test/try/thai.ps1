# ภูมิภาคไทย (ปี พ.ศ., วัน/เดือน/ปี): ข้อความจากเครื่องมือของ Windows ต้องยังอ่านถูก
param($Exe, $As)
[Console]::OutputEncoding = [Text.Encoding]::UTF8; $bad = 0; $null = [Reflection.Assembly]::LoadFrom($Exe); $U = [ITToolbox.Updates]; $x = New-Object ITToolbox.Ctx
"$As culture $((Get-Culture).Name)  today $((Get-Date).ToString())"
$o = (dism /online /english /get-packages /format:list) -split "`r?`n"; $o | Select-String 'Install Time' | Select-Object -First 3 | ForEach-Object { "      dism says: $_" }
[Threading.Thread]::CurrentThread.CurrentCulture = 'en-US' # เหมือน Program.cs
$me = New-Object ITToolbox.Target; $n = 0; foreach ($r in $U::History($me, $x).Select("[ช่องทาง]='Windows (DISM)'")) { $n++; if ($r['เมื่อ'] -is [DBNull] -or $r['เมื่อ'].Year -lt 2020 -or $r['เมื่อ'] -gt (Get-Date)) { $bad++; "FAIL  $($r['เมื่อ']) $($r['รายการ'])" } else { "ok    $($r['เมื่อ']) $($r['รายการ'])" } }
"      $n compared"
$env:TEMP = $env:TMP = "C:\w\tmp-$As"; $null = mkdir $env:TEMP -Force; $st = "$env:TEMP\st-$As.html"; $q = Start-Process $Exe "/selftest $st" -Wait -PassThru; $h = Get-Content $st -Raw -Encoding UTF8; "      self-test exit $($q.ExitCode)"; if ($q.ExitCode) { $bad++; ([Net.WebUtility]::HtmlDecode(([regex]::Replace($h, '(?s)<style.*?</style>', '') -replace '</tr>', "`n" -replace '</t[dh]>', ' | ' -replace '<[^>]+>', '')) -split "`n") | Where-Object { $_ -match 'ไม่' } | Select-Object -First 15 | ForEach-Object { "FAIL  $_" } }
exit $bad
