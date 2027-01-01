; สร้างตัวติดตั้ง: makensis installer/setup.nsi  (ต้อง build src ก่อน)
Unicode true
!include MUI2.nsh
!include x64.nsh
!include WinVer.nsh
!include Sections.nsh
!define NAME "IT Toolbox"
!searchparse /file "..\src\ITToolbox.csproj" "<Version>" VER "</Version>"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ITToolbox"
Name "${NAME}"
OutFile "..\dist\ITToolbox-Setup-v${VER}.exe"
InstallDir "$PROGRAMFILES64\ITToolbox"
RequestExecutionLevel admin
ManifestDPIAware true
SetCompressor /SOLID lzma
BrandingText "${NAME} ${VER}"
VIProductVersion "${VER}.0"
VIAddVersionKey ProductName "${NAME}"
VIAddVersionKey FileDescription "${NAME} Setup"
VIAddVersionKey FileVersion "${VER}"
VIAddVersionKey LegalCopyright ""

!define MUI_ICON "..\src\app.ico"
!define MUI_UNICON "..\src\app.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_WELCOMEFINISHPAGE_BITMAP "side.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "side.bmp"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION RunApp
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "Thai"
!insertmacro MUI_LANGUAGE "English"

LangString NeedOS ${LANG_THAI} "ต้องใช้ Windows 10 / Server 2016 (64-bit) ขึ้นไป"
LangString NeedOS ${LANG_ENGLISH} "Windows 10 / Server 2016 (64-bit) or later is required."
LangString NeedNet ${LANG_THAI} "ต้องมี .NET Framework 4.7.2 ขึ้นไป (Windows 11 และ Server 2022/2025 มีมาให้แล้ว)"
LangString NeedNet ${LANG_ENGLISH} ".NET Framework 4.7.2 or later is required (included in Windows 11 and Server 2022/2025)."
LangString InUse ${LANG_THAI} "IT Toolbox กำลังเปิดอยู่ กรุณาปิดโปรแกรมก่อน"
LangString InUse ${LANG_ENGLISH} "IT Toolbox is running. Please close it first."
LangString DelData ${LANG_THAI} "ลบรายงาน บันทึกการทำงาน กลุ่มเครื่อง ตัวติดตั้งที่เก็บไว้ และไฟล์สำรอง registry ใน $APPDATA\ITToolbox ด้วยหรือไม่?"
LangString DelData ${LANG_ENGLISH} "Also delete reports, the activity log, machine groups, stored installers and registry backups in $APPDATA\ITToolbox?"

Function RunApp
  Exec '"$INSTDIR\ITToolbox.exe"'
FunctionEnd

LangString SecRemote ${LANG_THAI} "ให้เครื่องอื่นดูข้อมูลเครื่องนี้ได้"
LangString SecRemote ${LANG_ENGLISH} "Allow other PCs to inspect this PC"
LangString DescMain ${LANG_THAI} "ตัวโปรแกรม"
LangString DescMain ${LANG_ENGLISH} "The application"
LangString DescRemote ${LANG_THAI} "เปิด Firewall ขาเข้าสำหรับ WMI, แชร์ไฟล์ และ Event Log เฉพาะเครือข่ายแบบ Domain/Private ผู้เชื่อมต่อยังต้องใช้บัญชีผู้ดูแลของเครื่องนี้"
LangString DescRemote ${LANG_ENGLISH} "Opens inbound WMI, file sharing and Event Log on Domain/Private networks only. Callers still need an administrator account on this PC."

; ใช้กฎของเราเอง ไม่แตะกฎเดิมของ Windows: ไม่ขึ้นกับภาษา และถอนออกได้หมดจด
!define FW '"$WINDIR\Sysnative\netsh.exe" advfirewall firewall'
; ไลบรารี SSH: ระบุทีละไฟล์ เพื่อไม่ลบไฟล์อื่นถ้าผู้ใช้เลือกโฟลเดอร์ที่มีของอยู่แล้ว
!macro PutDll F
  File "..\src\bin\Release\net472\${F}"
!macroend
!macro DelDll F
  Delete "$INSTDIR\${F}"
!macroend
!macro EachDll DO
  !insertmacro ${DO} "BouncyCastle.Cryptography.dll"
  !insertmacro ${DO} "Microsoft.Bcl.AsyncInterfaces.dll"
  !insertmacro ${DO} "Microsoft.Bcl.Cryptography.dll"
  !insertmacro ${DO} "Microsoft.Extensions.DependencyInjection.Abstractions.dll"
  !insertmacro ${DO} "Microsoft.Extensions.Logging.Abstractions.dll"
  !insertmacro ${DO} "Renci.SshNet.dll"
  !insertmacro ${DO} "System.Buffers.dll"
  !insertmacro ${DO} "System.Formats.Asn1.dll"
  !insertmacro ${DO} "System.Memory.dll"
  !insertmacro ${DO} "System.Numerics.Vectors.dll"
  !insertmacro ${DO} "System.Runtime.CompilerServices.Unsafe.dll"
  !insertmacro ${DO} "System.Threading.Tasks.Extensions.dll"
!macroend
!macro CloseFirewall
  nsExec::Exec '${FW} delete rule name="IT Toolbox remote"'
  Pop $0
!macroend
!macro OpenFirewall ARGS
  nsExec::Exec '${FW} add rule name="IT Toolbox remote" dir=in action=allow profile=domain,private protocol=TCP ${ARGS}'
  Pop $0
  ${If} $0 != 0
    DetailPrint "netsh: $0"
    SetErrors
  ${EndIf}
!macroend

; exe ที่กำลังทำงานเปิดเพื่อเขียนไม่ได้
!macro CheckInUse
  ${If} ${FileExists} "$INSTDIR\ITToolbox.exe"
    retry:
    ClearErrors
    FileOpen $0 "$INSTDIR\ITToolbox.exe" a
    ${If} ${Errors}
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(InUse)" /SD IDCANCEL IDRETRY retry
      SetErrorLevel 5
      Quit
    ${EndIf}
    FileClose $0
  ${EndIf}
!macroend

Section "${NAME}" SecMain
  SectionIn RO
  !insertmacro CheckInUse
  SetShellVarContext all
  !insertmacro CloseFirewall
  SetOutPath $INSTDIR
  File "..\src\bin\Release\net472\ITToolbox.exe"
  File "..\src\bin\Release\net472\ITToolbox.exe.config"
  !insertmacro EachDll PutDll
  File "THIRD-PARTY.txt"
  File "..\README.md"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  CreateShortCut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\ITToolbox.exe"
  CreateShortCut "$DESKTOP\${NAME}.lnk" "$INSTDIR\ITToolbox.exe"
  WriteRegStr HKLM "${KEY}" DisplayName "${NAME}"
  WriteRegStr HKLM "${KEY}" DisplayVersion "${VER}"
  WriteRegStr HKLM "${KEY}" Publisher "${NAME}"
  WriteRegStr HKLM "${KEY}" DisplayIcon "$INSTDIR\ITToolbox.exe"
  WriteRegStr HKLM "${KEY}" InstallLocation "$INSTDIR"
  WriteRegStr HKLM "${KEY}" UninstallString '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKLM "${KEY}" QuietUninstallString '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKLM "${KEY}" NoModify 1
  WriteRegDWORD HKLM "${KEY}" NoRepair 1
  SectionGetSize ${SecMain} $0
  WriteRegDWORD HKLM "${KEY}" EstimatedSize $0
SectionEnd

Section "$(SecRemote)" SecFw
  !insertmacro OpenFirewall 'localport=RPC-EPMap program="$WINDIR\System32\svchost.exe" service=RpcSs'
  !insertmacro OpenFirewall 'localport=RPC program="$WINDIR\System32\svchost.exe" service=Winmgmt'
  !insertmacro OpenFirewall 'localport=RPC program="$WINDIR\System32\svchost.exe" service=EventLog'
  !insertmacro OpenFirewall 'localport=445 program=System'
SectionEnd

Function .onInit
  SetRegView 64
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "$(NeedOS)" /SD IDOK
    Abort
  ${EndIf}
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 461808
    MessageBox MB_ICONSTOP "$(NeedNet)" /SD IDOK
    Abort
  ${EndIf}
  ; ติดตั้งทับเครื่องที่ไม่ได้เปิดให้เครื่องอื่นดู: คงไว้ตามเดิม ผู้ใช้ติ๊กเพิ่มเองได้
  ReadRegStr $0 HKLM "${KEY}" UninstallString
  ${If} $0 != ""
    nsExec::Exec '${FW} show rule name="IT Toolbox remote"'
    Pop $0
    ${If} $0 == 1
      !insertmacro UnselectSection ${SecFw}
    ${EndIf}
  ${EndIf}
FunctionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "$(DescMain)"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecFw} "$(DescRemote)"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function un.onInit
  SetRegView 64
FunctionEnd

Section Uninstall
  !insertmacro CheckInUse
  SetShellVarContext all
  !insertmacro CloseFirewall
  ExecWait '"$INSTDIR\ITToolbox.exe" /removetasks'
  Delete "$INSTDIR\ITToolbox.exe"
  Delete "$INSTDIR\ITToolbox.exe.config"
  !insertmacro EachDll DelDll
  Delete "$INSTDIR\THIRD-PARTY.txt"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKLM "${KEY}"
  ${If} ${FileExists} "$APPDATA\ITToolbox"
    MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "$(DelData)" /SD IDNO IDNO keep
    RMDir /r "$APPDATA\ITToolbox"
    keep:
  ${EndIf}
SectionEnd
