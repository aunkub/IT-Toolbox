; สร้างตัวติดตั้ง: makensis installer/setup.nsi  (ต้อง build src ก่อน)
Unicode true
!include MUI2.nsh
!include x64.nsh
!include WinVer.nsh
!define NAME "IT Toolbox"
!define VER "1.0.0"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ITToolbox"
Name "${NAME}"
OutFile "../dist/ITToolbox-Setup.exe"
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

!define MUI_ICON "../src/app.ico"
!define MUI_UNICON "../src/app.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEFINISHPAGE_BITMAP "side.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "side.bmp"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION RunApp
!insertmacro MUI_PAGE_WELCOME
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
LangString DelData ${LANG_THAI} "ลบรายงานและไฟล์สำรอง registry ใน $APPDATA\ITToolbox ด้วยหรือไม่?"
LangString DelData ${LANG_ENGLISH} "Also delete reports and registry backups in $APPDATA\ITToolbox?"

Function RunApp
  Exec '"$INSTDIR\ITToolbox.exe"'
FunctionEnd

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
FunctionEnd

Section
  !insertmacro CheckInUse
  SetShellVarContext all
  SetOutPath $INSTDIR
  File "../src/bin/Release/net472/ITToolbox.exe"
  File "../src/bin/Release/net472/ITToolbox.exe.config"
  File "../README.md"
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
  SectionGetSize 0 $0
  WriteRegDWORD HKLM "${KEY}" EstimatedSize $0
SectionEnd

Function un.onInit
  SetRegView 64
FunctionEnd

Section Uninstall
  !insertmacro CheckInUse
  SetShellVarContext all
  ExecWait '"$INSTDIR\ITToolbox.exe" /removetasks'
  Delete "$INSTDIR\ITToolbox.exe"
  Delete "$INSTDIR\ITToolbox.exe.config"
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
