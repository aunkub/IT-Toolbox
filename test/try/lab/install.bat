@echo off
reg add HKLM\SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters /v AllowInsecureGuestAuth /t REG_DWORD /d 1 /f
reg add HKLM\SOFTWARE\Policies\Microsoft\Windows\LanmanWorkstation /v AllowInsecureGuestAuth /t REG_DWORD /d 1 /f
powershell -Command "Set-SmbClientConfiguration -RequireSecuritySignature 0 -Force"
schtasks /create /tn step /sc onstart /ru SYSTEM /rl highest /f /tr "powershell -NoProfile -ExecutionPolicy Bypass -File C:\OEM\step.ps1"
powershell -WindowStyle Hidden -NoProfile -ExecutionPolicy Bypass -File C:\OEM\step.ps1
