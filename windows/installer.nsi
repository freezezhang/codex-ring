Unicode true
ManifestDPIAware true
!ifdef TEST_ROOT
  SetCompressor zlib
!else
  SetCompressor /SOLID lzma
  SetCompressorDictSize 32
!endif
!include MUI2.nsh
!include LogicLib.nsh
!include Sections.nsh
!include FileFunc.nsh
!include WordFunc.nsh
!include x64.nsh

!ifdef TEST_ROOT
  RequestExecutionLevel user
  !define UNINSTALL_ROOT HKCU
  ; The test build never touches the real shortcuts, login entry or uninstall key.
  !define DEST "${TEST_ROOT}\app"
  !define LEGACY "${TEST_ROOT}\legacy"
  !define MENU "${TEST_ROOT}\menu.lnk"
  !define DESK "${TEST_ROOT}\desktop.lnk"
  !define APPKEY "Software\CodexRingInstallerTests\${TEST_ID}\Uninstall"
  !define RUNKEY "Software\CodexRingInstallerTests\${TEST_ID}\Run"
  !define MUTEX "Local\CodexRing.Test.${TEST_ID}"
!else
  RequestExecutionLevel admin
  !define UNINSTALL_ROOT HKLM
  !define DEST "$PROGRAMFILES64\CodexRing"
  !define LEGACY "$PROGRAMFILES32\CodexRing"
  !define MENU "$SMPROGRAMS\CodexRing.lnk"
  !define DESK "$DESKTOP\CodexRing.lnk"
  !define APPKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\CodexRing"
  !define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
  !define MUTEX "Local\CodexRing.Windows"
!endif

Var Migrating
Name "CodexRing ${VERSION}"
OutFile "${OUTPUT}"
InstallDir "${DEST}"
BrandingText "CodexRing  ·  ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "CodexRing"
VIAddVersionKey "FileDescription" "CodexRing Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "CodexRing contributors"
!define MUI_ICON "${ICONFILE}"
!define MUI_UNICON "${ICONFILE}"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_COMPONENTSPAGE_TEXT_TOP "$(Location)"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
; Leave application launch to the non-elevated Start menu shortcut.
!define MUI_FINISHPAGE_TEXT "$(Finished)"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "TradChinese"
!insertmacro MUI_LANGUAGE "Japanese"
!insertmacro MUI_LANGUAGE "Korean"

!macro Texts LANG LOCATION SHORTCUT LOGIN CLOSE NEWER FINISHED
  LangString Finished ${LANG} "${FINISHED}"
  LangString Location ${LANG} "${LOCATION}$\r$\n$INSTDIR"
  LangString Shortcut ${LANG} "${SHORTCUT}"
  LangString Login ${LANG} "${LOGIN}"
  LangString CloseApp ${LANG} "${CLOSE}"
  LangString Newer ${LANG} "${NEWER}"
!macroend
!insertmacro Texts ${LANG_ENGLISH} "Install to" "Create a desktop shortcut" "Start CodexRing at sign-in" "Quit CodexRing from the system tray, then click Retry." "A newer version of CodexRing is already installed." "Start CodexRing from the Start menu."
!insertmacro Texts ${LANG_SIMPCHINESE} "安装到以下位置" "创建桌面快捷方式" "登录 Windows 时启动 CodexRing" "请从系统托盘退出 CodexRing，然后点击“重试”。" "已安装更高版本的 CodexRing。" "安装完成。请从开始菜单打开 CodexRing。"
!insertmacro Texts ${LANG_TRADCHINESE} "安裝到以下位置" "建立桌面捷徑" "登入 Windows 時啟動 CodexRing" "請從系統匣結束 CodexRing，然後按「重試」。" "已安裝較新的 CodexRing。" "安裝完成。請從開始功能表開啟 CodexRing。"
!insertmacro Texts ${LANG_JAPANESE} "次の場所にインストールします" "デスクトップにショートカットを作成" "サインイン時に CodexRing を起動" "通知領域から CodexRing を終了し、再試行してください。" "新しいバージョンが既にインストールされています。" "スタートメニューから CodexRing を起動してください。"
!insertmacro Texts ${LANG_KOREAN} "설치 위치" "바탕 화면 바로 가기 만들기" "로그인 시 CodexRing 시작" "시스템 트레이에서 CodexRing을 종료한 후 다시 시도하세요." "더 최신 버전이 이미 설치되어 있습니다." "시작 메뉴에서 CodexRing을 실행하세요."

!macro WaitForExit
  retry:
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "${MUTEX}") p.r0'
    ${If} $0 != 0
      System::Call 'kernel32::CloseHandle(p r0)'
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(CloseApp)" /SD IDCANCEL IDRETRY retry
      SetErrorLevel 2
      Abort
    ${EndIf}
!macroend

; A recently closed executable may remain mapped for a short time.
!macro RemoveApp Directory
  StrCpy $3 30
  ${Do}
    ClearErrors
    Delete "${Directory}\CodexRing.exe"
    ${IfNot} ${FileExists} "${Directory}\CodexRing.exe"
      ${ExitDo}
    ${EndIf}
    IntOp $3 $3 - 1
    ${If} $3 == 0
      SetErrorLevel 5
      Abort
    ${EndIf}
    Sleep 150
  ${Loop}
!macroend

!macro CheckVersion Directory
  ${If} ${FileExists} "${Directory}\CodexRing.exe"
    ${GetFileVersion} "${Directory}\CodexRing.exe" $1
    ${VersionCompare} "$1" "${VERSION}.0" $2
    ${If} $2 == 1
      MessageBox MB_OK|MB_ICONEXCLAMATION "$(Newer)" /SD IDOK
      SetErrorLevel 3
      Abort
    ${EndIf}
  ${EndIf}
!macroend

Section "CodexRing  ·  ${VERSION}  (x64)"
  SectionIn RO
  !insertmacro WaitForExit
  !insertmacro CheckVersion "$INSTDIR"
  ${If} $Migrating == 1
    !insertmacro CheckVersion "${LEGACY}"
  ${EndIf}
  SetOutPath "$INSTDIR"
  File /oname=CodexRing.exe "${PAYLOAD}\CodexRing-${VERSION}-Windows-x64.exe"
  File "${PAYLOAD}\LICENSE"
  File "${PAYLOAD}\THIRD_PARTY_NOTICES.md"
  File /oname=CodexRing.ico "${ICONFILE}"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortCut "${MENU}" "$INSTDIR\CodexRing.exe" "" "$INSTDIR\CodexRing.ico"
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "DisplayName" "CodexRing"
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "Publisher" "CodexRing contributors"
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "DisplayIcon" "$INSTDIR\CodexRing.ico"
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr ${UNINSTALL_ROOT} "${APPKEY}" "URLInfoAbout" "https://github.com/freezezhang/codex-ring"
  WriteRegDWORD ${UNINSTALL_ROOT} "${APPKEY}" "NoModify" 1
  WriteRegDWORD ${UNINSTALL_ROOT} "${APPKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD ${UNINSTALL_ROOT} "${APPKEY}" "EstimatedSize" $0
SectionEnd

Section "$(Shortcut)" Desktop
  CreateShortCut "${DESK}" "$INSTDIR\CodexRing.exe" "" "$INSTDIR\CodexRing.ico"
SectionEnd

Section /o "$(Login)" Startup
  WriteRegStr HKCU "${RUNKEY}" "CodexRing" '"$INSTDIR\CodexRing.exe"'
SectionEnd

Section -Finish
  ${IfNot} ${SectionIsSelected} ${Desktop}
    Delete "${DESK}"
  ${EndIf}
  ${IfNot} ${SectionIsSelected} ${Startup}
    ReadRegStr $0 HKCU "${RUNKEY}" "CodexRing"
    ${If} $0 == '"$INSTDIR\CodexRing.exe"'
      DeleteRegValue HKCU "${RUNKEY}" "CodexRing"
    ${ElseIf} $Migrating == 1
    ${AndIf} $0 == '"${LEGACY}\CodexRing.exe"'
      DeleteRegValue HKCU "${RUNKEY}" "CodexRing"
    ${EndIf}
  ${EndIf}
  ; The old uninstaller would remove the new shared shortcuts and registration.
  ${If} $Migrating == 1
    ReadRegStr $0 ${UNINSTALL_ROOT} "${APPKEY}" "InstallLocation"
    StrCmp $0 "$INSTDIR" +2
    Abort
    ClearErrors
    ExecWait '"$INSTDIR\CodexRing.exe" --check-package ${VERSION}' $1
    IfErrors 0 +2
    Abort
    StrCmp $1 0 +2
    Abort
    !insertmacro RemoveApp "${LEGACY}"
    Delete "${LEGACY}\CodexRing.exe.previous"
    Delete "${LEGACY}\CodexRing.ico"
    Delete "${LEGACY}\LICENSE"
    Delete "${LEGACY}\THIRD_PARTY_NOTICES.md"
    Delete "${LEGACY}\Uninstall.exe"
    RMDir "${LEGACY}"
  ${EndIf}
SectionEnd

Function .onInit
  ${IfNot} ${RunningX64}
    SetErrorLevel 4
    Abort
  ${EndIf}
  SetRegView 64
  SetShellVarContext all
  StrCpy $INSTDIR "${DEST}"
  ReadRegStr $0 ${UNINSTALL_ROOT} "${APPKEY}" "InstallLocation"
  ${If} $0 == "${LEGACY}"
  ${AndIf} $0 != "$INSTDIR"
  ${AndIf} ${FileExists} "${LEGACY}\Uninstall.exe"
    StrCpy $Migrating 1
  ${EndIf}
  ReadRegStr $0 HKCU "${RUNKEY}" "CodexRing"
  ${If} $0 != ""
    !insertmacro SelectSection ${Startup}
  ${EndIf}
  ${If} ${FileExists} "$INSTDIR\Uninstall.exe"
  ${OrIf} $Migrating == 1
    ${IfNot} ${FileExists} "${DESK}"
      !insertmacro UnselectSection ${Desktop}
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "Uninstall"
  SetRegView 64
  SetShellVarContext all
  StrCmp $INSTDIR "${DEST}" +2
  Abort
  !insertmacro WaitForExit
  ReadRegStr $0 HKCU "${RUNKEY}" "CodexRing"
  ${If} $0 == '"$INSTDIR\CodexRing.exe"'
    DeleteRegValue HKCU "${RUNKEY}" "CodexRing"
  ${EndIf}
  Delete "${MENU}"
  Delete "${DESK}"
  !insertmacro RemoveApp "$INSTDIR"
  Delete "$INSTDIR\CodexRing.exe.previous"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\THIRD_PARTY_NOTICES.md"
  Delete "$INSTDIR\CodexRing.ico"
  Delete "$INSTDIR\Uninstall.exe"
  DeleteRegKey ${UNINSTALL_ROOT} "${APPKEY}"
  RMDir "$INSTDIR"
SectionEnd
