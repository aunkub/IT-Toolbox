# Does a restart after a change hang without IT Toolbox too? Monthly update once, then 26H2 on and off again, 5 times.
# hang-wusa: like hang-dism, but 26H2 goes on by Windows' own wusa, as the program does it. hang-dism: Windows' own DISM does every change; the program only downloads the monthly file, in a process of its own. hang-prog: the program does every change.
$kb = 'Package_for_KB5121794~31bf3856ad364e35~amd64~~26100.9544.1.2'; $msu = 'Windows11.0-KB5121794-x64_870a6b16d4e0e0eeeaa02b5306df5b4ecb39f563.msu'
$ph = if (Test-Path C:\OEM\phase.txt) { [int](Get-Content C:\OEM\phase.txt) } else { 0 }; $v = Get-ItemProperty $k; $b = [int]$v.CurrentBuildNumber
Say "way $way phase $ph up $((Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToString('HH:mm:ss')) $(Ver)"
function Dism([string[]]$a) { $o = dism.exe /online /quiet /norestart @a; if ($LASTEXITCODE -notin 0, 3010) { throw "FAIL dism $LASTEXITCODE $($o -join ' ')" }; "dism $LASTEXITCODE" }
function Prog { $null = [Reflection.Assembly]::LoadFrom('C:\OEM\ITToolbox.exe'); $script:me = New-Object ITToolbox.Target; $script:x = New-Object ITToolbox.Ctx }
function Put($go) { $l = New-Object 'Collections.Generic.List[ITToolbox.Stock]'; [ITToolbox.Store]::List([ITToolbox.Store]::Root, $x) | ForEach-Object { $l.Add($_) }; $c = [ITToolbox.Store]::Plan($me, $l, (New-Object 'Collections.Generic.Dictionary[string,ITToolbox.Package]'), $x, $go); if ($c.Skip) { throw "FAIL nothing to install: $($c.After) $($c.Note)" }; [ITToolbox.Installer]::Put($me, (New-Object ITToolbox.Package), $c, $x, $null) -replace "`n", ' ; ' }
try {
  $t = Get-Date
  if ($ph -eq 0) {
    if ($b -ne 26200) { Say 'FAIL the image is not 25H2: no answer'; throw 'end' }
    $ux = 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings'; (Get-Item $ux).Property | Where-Object { $_ -like '*Pause*' } | ForEach-Object { Remove-ItemProperty $ux $_ }
    Set-Content C:\OEM\get.ps1 '$null = [Reflection.Assembly]::LoadFrom("C:\OEM\ITToolbox.exe"); $T = [ITToolbox.Store]; $x = New-Object ITToolbox.Ctx; $m = $T::Look((New-Object ITToolbox.Target)); $T::Spare = 1; $null = $T::Use("C:\store", $true, $x); foreach ($s in ($T::Newest($T::Search([string[]]@($m.Win), $m.Arch, $x)) | Where-Object Kind -eq $T::Os)) { "$($s.Label): $($T::Fetch($s, $x))" }'
    Say "monthly: $(powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\OEM\get.ps1 2>&1)"
    $null = New-Item C:\p, C:\e -ItemType Directory -Force; (New-Object Net.WebClient).DownloadFile("https://catalog.sf.dl.delivery.mp.microsoft.com/filestreamingservice/files/ad9dbefc-fd26-4e9f-80cf-16743b6c4faa/public/$msu", "C:\e\$msu"); $t = Get-Date
    if ($way -eq 'hang-prog') { Prog; $null = [ITToolbox.Store]::Use('C:\store', $false, $x); $r = Put $false; Say "import: $([ITToolbox.Store]::Import(@("C:\e\$msu"), '', $x) -replace "`n", ' ')" }
    else { Get-ChildItem C:\store -Recurse -Filter *.msu | Move-Item -Destination C:\p; $r = Dism '/add-package', "/packagepath:$((Get-ChildItem C:\p | Sort-Object Length -Descending | Select-Object -First 1).FullName)" }
    Say "change monthly: $r in $([math]::Round(((Get-Date)-$t).TotalMinutes, 1)) min"; Next 1
  }
  Start-Sleep $(if ($ph -eq 1) { 240 } else { 60 }) # after the monthly update Windows restarts once more by itself
  $want = if ($ph % 2) { 26200 } else { 26300 }; if ($b -ne $want -or $v.UBR -lt 9546) { Say "FAIL phase $ph wants $want, is $b.$($v.UBR)"; throw 'end' }; Say "ok    phase $ph $b.$($v.UBR)"
  if ($ph -ge 11) { Say 'ok    5 times 26H2 and back'; throw 'end' }
  if ($way -eq 'hang-prog') { Prog; $null = [ITToolbox.Store]::Use('C:\store', $false, $x); $r = if ($ph % 2) { Put $true } else { $u = [ITToolbox.Updates]::History($me, $x).Rows | Where-Object { "$($_['_undo'])" -match '5121794' } | Select-Object -First 1; if (!$u) { throw 'FAIL no undo row' }; [ITToolbox.Updates]::Undo($me, $u['_undo'], $x) } }
  elseif ($way -eq 'hang-wusa' -and $ph % 2) { $w = Start-Process "$env:windir\System32\wusa.exe" "`"C:\e\$msu`" /quiet /norestart" -Wait -PassThru; if ($w.ExitCode -notin 0, 3010) { throw "FAIL wusa $($w.ExitCode)" }; $r = "wusa $($w.ExitCode)" }
  else { $r = if ($ph % 2) { Dism '/add-package', "/packagepath:C:\e\$msu" } else { Dism '/remove-package', "/packagename:$kb" } }
  Say "change $(if ($ph % 2) { '26H2 on' } else { '26H2 off' }): $r in $([math]::Round(((Get-Date)-$t).TotalMinutes, 1)) min"; Next ($ph + 1)
} catch { Say "$(if ("$_" -eq 'end') { 'done' } else { "STOP $(Why $_) $($_.InvocationInfo.PositionMessage -replace '\s+', ' ')" })" }
Say "end $(Ver)"; New-Item "$share\done" -Force | Out-Null
