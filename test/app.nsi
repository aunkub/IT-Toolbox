; โปรแกรมทดสอบ: makensis /DV=1.0.0 /DOUT=x.exe [/DCODE=5 จบด้วยรหัสผิดพลาด] [/DBOOT ติดตั้งจริงแล้วค่อยจบด้วยรหัสนั้น] [/DNOTHING ไม่ติดตั้งอะไร] test\app.nsi
Unicode true
Name "ITTB Exe"
OutFile "${OUT}"
InstallDir "$PROGRAMFILES64\ITTB Exe"
RequestExecutionLevel admin
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ITTBExe"
VIProductVersion "${V}.0"
VIAddVersionKey ProductName "ITTB Exe"
VIAddVersionKey ProductVersion "${V}"
VIAddVersionKey FileVersion "${V}"
VIAddVersionKey FileDescription "ITTB Exe"
VIAddVersionKey LegalCopyright ""
Page instfiles
Section
!ifdef CODE
  SetErrorLevel ${CODE}
!ifndef BOOT
  Quit
!endif
!endif
!ifndef NOTHING
  SetOutPath $INSTDIR
  WriteUninstaller "$INSTDIR\un.exe"
  WriteRegStr HKLM "${KEY}" DisplayName "ITTB Exe"
  WriteRegStr HKLM "${KEY}" DisplayVersion "${V}"
  WriteRegStr HKLM "${KEY}" UninstallString '"$INSTDIR\un.exe"'
  WriteRegStr HKLM "${KEY}" QuietUninstallString '"$INSTDIR\un.exe" /S'
!endif
SectionEnd
Section Uninstall
  DeleteRegKey HKLM "${KEY}"
  Delete "$INSTDIR\un.exe"
  RMDir "$INSTDIR"
SectionEnd
