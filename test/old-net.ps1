# ให้ผู้ดูแลแก้เลขรุ่น .NET ได้ เพื่อจำลองเครื่องเก่า: คีย์นี้เป็นของ TrustedInstaller
$k = 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full'
$do = "`$c = Get-Acl '$k'; `$c.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule 'Administrators', 'FullControl', 'Allow')); Set-Acl '$k' `$c"
$null = Register-ScheduledTask ittb-acl -Action (New-ScheduledTaskAction powershell "-EncodedCommand $([Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($do)))")
$s = New-Object -ComObject Schedule.Service; $s.Connect(); $null = $s.GetFolder('\').GetTask('ittb-acl').RunEx($null, 0, 0, 'NT SERVICE\TrustedInstaller')
for ($i = 0; $i -lt 30 -and !((Get-Acl $k).Access | Where-Object { $_.IdentityReference -like '*\Administrators' -and $_.RegistryRights -eq 'FullControl' }); $i++) { Start-Sleep 1 }; Unregister-ScheduledTask ittb-acl -Confirm:$false
