[Console]::OutputEncoding = [Text.Encoding]::UTF8; $ErrorActionPreference = 'Continue'
"## winget"; (Get-Command winget -ErrorAction SilentlyContinue).Source; winget --version
$a = '--accept-source-agreements', '--disable-interactivity'
function V($n) { Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*, HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\* -ErrorAction SilentlyContinue | Where-Object DisplayName -like "*$n*" | ForEach-Object { "   REG $($_.DisplayName) $($_.DisplayVersion)" } }
if (Get-Command winget -ErrorAction SilentlyContinue) {
  foreach ($p in @(@('7zip.7zip', '23.01', '7-Zip'), @('Notepad++.Notepad++', '8.6.4', 'Notepad'), @('PuTTY.PuTTY', '0.80.0.0', 'PuTTY'))) {
    "### $($p[0])"; winget install --id $p[0] -e -v $p[1] --silent --accept-package-agreements @a | Select-Object -Last 2; "exit $LASTEXITCODE"; V $p[2]
  }
  "## upgrade list"; $sw = [Diagnostics.Stopwatch]::StartNew(); winget upgrade --include-unknown @a | ForEach-Object { "|$_" }; "$($sw.Elapsed.TotalSeconds) s"
  winget show --id 7zip.7zip -e @a | Select-Object -First 25
  foreach ($p in @(@('7zip.7zip', '23.01', '7-Zip'), @('Notepad++.Notepad++', '8.6.4', 'Notepad'), @('PuTTY.PuTTY', '0.80.0.0', 'PuTTY'))) {
    "### upgrade $($p[0])"; winget upgrade --id $p[0] -e --silent --accept-package-agreements @a | Select-Object -Last 2; "exit $LASTEXITCODE"; V $p[2]
    "### back"; winget install --id $p[0] -e -v $p[1] --force --silent --accept-package-agreements @a | Select-Object -Last 3; "exit $LASTEXITCODE"; V $p[2]
  }
}
"## wua"; Get-Service wuauserv | Format-List Status, StartType; Set-Service wuauserv -StartupType Manual -ErrorAction SilentlyContinue
$sw = [Diagnostics.Stopwatch]::StartNew()
try {
  $s = New-Object -ComObject Microsoft.Update.Session; $q = $s.CreateUpdateSearcher(); $r = $q.Search('IsInstalled=0 and IsHidden=0'); "code $($r.ResultCode) count $($r.Updates.Count) $($sw.Elapsed.TotalSeconds) s"
  foreach ($u in $r.Updates) { "$($u.Type)|$($u.Title)|sev=$($u.MsrcSeverity)|cat=$(($u.Categories | ForEach-Object Name) -join ',')|kb=$($u.KBArticleIDs -join ',')|min=$($u.MinDownloadSize) max=$($u.MaxDownloadSize)|un=$($u.IsUninstallable)|browse=$($u.BrowseOnly)|reboot=$($u.InstallationBehavior.RebootBehavior)|$($u.SupportUrl)|$($u.MoreInfoUrls -join ',')|$($u.Description)"; if ($u.Type -eq 2) { "   DRV $($u.DriverModel)|$($u.DriverVerDate)|$($u.DriverManufacturer)|$($u.DriverHardwareID)|$($u.DriverClass)" } }
  $n = $q.GetTotalHistoryCount(); "history $n"; if ($n) { $q.QueryHistory(0, [Math]::Min($n, 5)) | ForEach-Object { "$($_.Date)|$($_.Operation)|$($_.ResultCode)|$($_.Title)" } }
} catch { "ERR $_" }
"## dism"; $sw.Restart(); dism /online /english /get-packages /format:table | Select-String 'KB|Rollup|State' ; "$($sw.Elapsed.TotalSeconds) s"
$n = (dism /online /english /get-packages /format:table | Select-String 'RollupFix' | Select-Object -Last 1) -replace '\s*\|.*'; dism /online /english /get-packageinfo /packagename:$n | Select-Object -First 30
"## drivers"; $d = Get-CimInstance Win32_PnPSignedDriver; "$($d.Count)"; $d | Where-Object DriverProviderName -ne 'Microsoft' | Select-Object -First 8 | ForEach-Object { "$($_.DeviceName)|$($_.DriverProviderName)|$($_.DriverVersion)|$($_.DriverDate)|$($_.InfName)|$($_.HardwareID)|$($_.DeviceClass)|$($_.DeviceID)" }
pnputil /enum-drivers | Select-Object -First 25
exit 0
