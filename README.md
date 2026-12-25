# IT Toolbox

เครื่องมือดูแลระบบสำหรับ Windows 10 / 11 / Server 2022 / Server 2025 (64-bit)

## ติดตั้ง / ถอน
- ดาวน์โหลดเวอร์ชันล่าสุด: [ITToolbox-Setup.exe](https://github.com/aunkub/IT-Toolbox/releases/latest/download/ITToolbox-Setup.exe) หรือ [.zip](https://github.com/aunkub/IT-Toolbox/releases/latest/download/ITToolbox-Setup.zip)
- ติดตั้ง: เปิด `ITToolbox-Setup.exe` (ติดตั้งเงียบ: `ITToolbox-Setup.exe /S`)
- ถอน: Settings > Apps > IT Toolbox (ถอนเงียบ: `uninstall.exe /S`) งานที่ตั้งเวลาไว้จะถูกลบไปด้วย
- ไฟล์ยังไม่ได้ลงลายเซ็นดิจิทัล SmartScreen จึงอาจเตือน

## ก่อนใช้กับเครื่องอื่นในเครือข่าย
เครื่องปลายทางต้องเปิด Firewall ขาเข้า ทำครั้งเดียวต่อเครื่อง เลือกวิธีใดวิธีหนึ่ง และต้องมีบัญชีผู้ดูแลของเครื่องนั้น:

- รันตัวติดตั้งที่เครื่องปลายทาง โดยติ๊ก "ให้เครื่องอื่นดูข้อมูลเครื่องนี้ได้" (ติ๊กไว้ให้แล้ว) กฎใช้เฉพาะเครือข่าย Domain/Private และถูกลบเมื่อถอนโปรแกรม
- ไม่ต้องการลงโปรแกรม: เปิดกลุ่มกฎของ Windows (PowerShell แบบผู้ดูแล) หรือตั้งผ่าน Group Policy

```powershell
Enable-NetFirewallRule -DisplayGroup "Windows Management Instrumentation (WMI)"
Enable-NetFirewallRule -DisplayGroup "File and Printer Sharing"        # ดิสก์ ไฟล์ขยะ ไฟล์ที่เปลี่ยน
Enable-NetFirewallRule -DisplayGroup "Remote Event Log Management"     # วิเคราะห์ Log
```

Windows ภาษาอื่นใช้ชื่อกลุ่มตามภาษานั้น (ดูด้วย `Get-NetFirewallRule | Select DisplayGroup -Unique`)

บัญชี local (ไม่ใช่ domain) ถูก UAC ตัดสิทธิ์เมื่อเข้าจากระยะไกล ยกเว้นบัญชี Administrator ที่มากับเครื่อง ดู [Microsoft Learn](https://learn.microsoft.com/en-us/troubleshoot/windows-server/windows-security/user-account-control-and-remote-restriction)

## ตรวจว่าทำงานครบ
กด **ทดสอบโปรแกรม** ที่มุมซ้ายล่าง หรือ `ITToolbox.exe /selftest C:\selftest.html`

## Build
.NET SDK 8 และ NSIS 3:

```
dotnet build src -c Release
makensis installer/setup.nsi
```
