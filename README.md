# IT Toolbox

เครื่องมือดูแลระบบสำหรับ Windows 10 / 11 / Server 2022 / Server 2025 (64-bit) และดูแลเครื่อง Linux จากระยะไกลผ่าน SSH · [แผนพัฒนา](ROADMAP.md)

## ติดตั้ง / ถอน
- [ดาวน์โหลดเวอร์ชันล่าสุด](https://github.com/aunkub/IT-Toolbox/releases/latest) (`.exe` หรือ `.zip`) ติดตั้งทับเวอร์ชันเดิมได้
- ติดตั้ง: เปิด `ITToolbox-Setup-v<เวอร์ชัน>.exe` (ติดตั้งเงียบ: เติม `/S`)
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

## ใช้กับ Linux
ไม่ต้องลงโปรแกรมที่ Linux ใช้ได้กับเครื่องที่มี SSH และ systemd ทดสอบบน Ubuntu 24.04, Debian 12 และ Rocky Linux 9

1. ที่ Linux: เปิด SSH ถ้ายังไม่มี

   ```bash
   sudo apt install -y openssh-server      # Ubuntu, Debian
   ```

   ```bash
   sudo dnf install -y openssh-server && sudo systemctl enable --now sshd   # Rocky, RHEL
   ```

2. ที่ IT Toolbox: เลือกช่อง **ระบบ** เป็น `Linux (SSH)` ใส่ IP (พอร์ตอื่นใส่ `IP:พอร์ต`) บัญชี และรหัสผ่าน
   - ใช้ root หรือผู้ใช้ที่มี sudo จะเห็นครบ ผู้ใช้ทั่วไปดูได้บางส่วน
   - เว้นรหัสผ่านว่างไว้ = ใช้ SSH key ใน `%USERPROFILE%\.ssh`
3. ครั้งแรกโปรแกรมจะแสดงลายนิ้วมือของเครื่อง เทียบให้ตรงก่อนกดเชื่อถือ

ลบไฟล์ ล้างไฟล์ขยะ และถอนแพ็กเกจบน Linux:
- ไม่มีถังรีไซเคิล ลบแล้วกู้คืนไม่ได้
- ไม่ลบให้: โฟลเดอร์ระบบ, โฟลเดอร์หลักของผู้ใช้, ไฟล์ของแพ็กเกจที่ติดตั้งอยู่, ที่ที่มีดิสก์อื่นต่ออยู่ และไฟล์ที่โปรแกรมกำลังใช้
- ไม่ถอนให้: SSH, sudo, systemd, kernel และแพ็กเกจที่ถอนแล้วพาสิ่งเหล่านี้หายไปด้วย ก่อนถอนจะแสดงทุกแพ็กเกจที่จะหายไป
- ถ้ากฎหมายหรือองค์กรให้เก็บ log ให้ตั้ง "เก่ากว่า (วัน)" ในหน้าล้างไฟล์ขยะเป็น 90 ขึ้นไป

แผนภาพที่มีทั้ง Windows และ Linux: เปิดดูเครื่อง Linux หนึ่งครั้งก่อน แล้วเลือกระบบกลับเป็น Windows โปรแกรมจำบัญชีของเครื่อง Linux ไว้จนกว่าจะปิด

## อัปเดตและย้อนกลับ
| | อัปเดตผ่าน | ย้อนกลับ |
|---|---|---|
| Windows | Windows Update | ถอนอัปเดตด้วย DISM ถ้า Windows อนุญาต |
| แอปบน Windows | winget | ติดตั้งเวอร์ชันเดิมทับ ถ้า winget ยังมีเวอร์ชันนั้น |
| ไดรเวอร์ Windows | Windows Update หรือหน้าดาวน์โหลดของผู้ผลิต | ไดรเวอร์ก่อนหน้าที่ Windows เก็บไว้ |
| Linux | apt หรือ dnf | แพ็กเกจเดิมที่เก็บไว้ใน `/var/lib/ittoolbox` (5 ครั้งล่าสุด) |

- Windows อัปเดตได้เฉพาะเครื่องที่เปิดโปรแกรมอยู่ ส่วน Linux สั่งจากระยะไกลได้
- Windows Server 2022 ไม่มี winget จึงตรวจแอปไม่ได้
- ก่อนอัปเดต โปรแกรมบอกทุกครั้งว่ารายการใดย้อนกลับไม่ได้ และไม่รีสตาร์ตเครื่องเอง
- การย้อนกลับคืนเฉพาะตัวโปรแกรม ไม่คืนข้อมูลที่เวอร์ชันใหม่แปลงไปแล้ว เช่น ฐานข้อมูล ให้สำรองก่อน

## ตรวจว่าทำงานครบ
กด **ทดสอบโปรแกรม** ที่มุมซ้ายล่าง หรือ `ITToolbox.exe /selftest C:\selftest.html`

## Build
.NET SDK 8 และ NSIS 3:

```
dotnet build src -c Release
makensis installer/setup.nsi
```
