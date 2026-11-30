Unicode true
ManifestSupportedOS all
; 扁平分发（B 路线）要把插件目录部署到 CorelDRAW 的 Programs64\Addons，
; 那是 Program Files 下的受限目录，普通权限必然 Access Denied 并导致整体回滚，
; 所以安装器必须提权；程序本体仍装到 $LOCALAPPDATA，提权只为写宿主插件目录。
RequestExecutionLevel admin
SetCompressor /SOLID lzma

!ifndef SOURCE_DIR
  !error "SOURCE_DIR is required."
!endif
!ifndef OUT_FILE
  !error "OUT_FILE is required."
!endif
!ifndef SKIN_ZIP_PATH
  !error "SKIN_ZIP_PATH is required."
!endif
!ifndef APP_7Z_PATH
  !error "APP_7Z_PATH is required."
!endif
!ifndef PRODUCT_VERSION
  !define PRODUCT_VERSION "0.1.0"
!endif

!define PRODUCT_NAME "Moyu.Cdr"
!define PRODUCT_PUBLISHER "Moyu"
!define PRODUCT_WEB_SITE "https://moyu.local"
!define PRODUCT_UNINST_KEY "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Moyu.Cdr"

Name "${PRODUCT_NAME} ${PRODUCT_VERSION}"
OutFile "${OUT_FILE}"
InstallDir "$LOCALAPPDATA\Moyu.Cdr"
InstallDirRegKey HKCU "${PRODUCT_UNINST_KEY}" "InstallLocation"
BrandingText "Moyu.Cdr"
ShowInstDetails show
ShowUnInstDetails show

VIProductVersion "${PRODUCT_VERSION}.0"
VIAddVersionKey "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey "CompanyName" "${PRODUCT_PUBLISHER}"
VIAddVersionKey "LegalCopyright" "Copyright Moyu"
VIAddVersionKey "FileDescription" "${PRODUCT_NAME} 安装程序"
VIAddVersionKey "FileVersion" "${PRODUCT_VERSION}"
VIAddVersionKey "ProductVersion" "${PRODUCT_VERSION}"

!include "LogicLib.nsh"
!include "nsDialogs.nsh"
!include "WinMessages.nsh"
!include "x64.nsh"

Page custom DUIPage
UninstPage custom un.DUIPage

Var hInstallDlg
Var InstallState
Var UnInstallValue
Var CustomInstallVisible
Function .onInit
  SetShellVarContext current
FunctionEnd

Function DUIPage
  StrCpy $InstallState "0"
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File /oname=skin.zip "${SKIN_ZIP_PATH}"
  File /oname=app.7z "${APP_7Z_PATH}"
  File /oname=logo.ico "${NSISDIR}\Contrib\Graphics\Icons\nsis3-install.ico"
  nsNiuniuSkin::InitSkinPage "$PLUGINSDIR\" ""
  Pop $hInstallDlg
  ${If} $hInstallDlg == error
    Abort
  ${EndIf}

  StrCpy $INSTDIR "$LOCALAPPDATA\Moyu.Cdr"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "editDir" "text" "$INSTDIR"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "local_space" "text" "安装文件约 130 MB"
  nsNiuniuSkin::SetWindowTile $hInstallDlg "${PRODUCT_NAME} Setup"
  nsNiuniuSkin::ShowPageItem $hInstallDlg "wizardTab" 0
  StrCpy $CustomInstallVisible "0"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "installPathPanel" "visible" "false"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "installOptionPanel" "visible" "false"
  Call BindUIControls
  nsNiuniuSkin::ShowPage 0
FunctionEnd

Function un.DUIPage
  StrCpy $InstallState "0"
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File /oname=skin.zip "${SKIN_ZIP_PATH}"
  File /oname=logo.ico "${NSISDIR}\Contrib\Graphics\Icons\nsis3-uninstall.ico"
  nsNiuniuSkin::InitSkinPage "$PLUGINSDIR\" ""
  Pop $hInstallDlg
  ${If} $hInstallDlg == error
    Abort
  ${EndIf}

  nsNiuniuSkin::SetWindowTile $hInstallDlg "${PRODUCT_NAME} Uninstall"
  nsNiuniuSkin::ShowPageItem $hInstallDlg "wizardTab" 3
  Call un.BindUnInstUIControls
  nsNiuniuSkin::ShowPage 0
FunctionEnd

Function BindUIControls
  GetFunctionAddress $0 OnExitDUISetup
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnClose" $0
  GetFunctionAddress $0 OnBtnMin
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnMin" $0
  GetFunctionAddress $0 OnBtnSelectDir
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnSelectDir" $0
  GetFunctionAddress $0 OnBtnShowMore
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnShowMore" $0
  GetFunctionAddress $0 OnBtnHideMore
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnHideMore" $0
  GetFunctionAddress $0 OnBtnInstall
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnInstall" $0
  GetFunctionAddress $0 OnBtnToggleCustom
  nsNiuniuSkin::BindCallBack $hInstallDlg "checkBoxCustomInstall" $0
  GetFunctionAddress $0 OnFinished
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnRun" $0
FunctionEnd

Function un.BindUnInstUIControls
  GetFunctionAddress $0 un.ExitDUISetup
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnClose" $0
  GetFunctionAddress $0 un.OnBtnMin
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnMin" $0
  GetFunctionAddress $0 un.onUninstall
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnUnInstall" $0
  GetFunctionAddress $0 un.ExitDUISetup
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnUninstallCancel" $0
  GetFunctionAddress $0 un.OnFinished
  nsNiuniuSkin::BindCallBack $hInstallDlg "btnUninstalled" $0
FunctionEnd

Function OnBtnMin
  System::Call 'user32::ShowWindow(p $HWNDPARENT, i 6)'
FunctionEnd

Function un.OnBtnMin
  System::Call 'user32::ShowWindow(p $HWNDPARENT, i 6)'
FunctionEnd

Function OnExitDUISetup
  nsNiuniuSkin::ExitDUISetup
FunctionEnd

Function un.ExitDUISetup
  nsNiuniuSkin::ExitDUISetup
FunctionEnd

Function OnBtnSelectDir
  nsNiuniuSkin::SelectInstallDirEx $hInstallDlg "选择安装位置"
  Pop $0
  ${Unless} "$0" == ""
    StrCpy $INSTDIR "$0"
    nsNiuniuSkin::SetControlAttribute $hInstallDlg "editDir" "text" "$INSTDIR"
  ${EndUnless}
FunctionEnd

Function OnBtnShowMore
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "moreconfiginfo" "visible" "true"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnShowMore" "visible" "false"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnHideMore" "visible" "true"
FunctionEnd

Function OnBtnHideMore
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "moreconfiginfo" "visible" "false"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnShowMore" "visible" "true"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnHideMore" "visible" "false"
FunctionEnd

Function OnBtnToggleCustom
  ${If} $CustomInstallVisible == "1"
    StrCpy $CustomInstallVisible "0"
    nsNiuniuSkin::SetControlAttribute $hInstallDlg "installPathPanel" "visible" "false"
    nsNiuniuSkin::SetControlAttribute $hInstallDlg "installOptionPanel" "visible" "false"
  ${Else}
    StrCpy $CustomInstallVisible "1"
    nsNiuniuSkin::SetControlAttribute $hInstallDlg "installPathPanel" "visible" "true"
    nsNiuniuSkin::SetControlAttribute $hInstallDlg "installOptionPanel" "visible" "true"
  ${EndIf}
FunctionEnd

Function OnBtnInstall
  nsNiuniuSkin::GetControlAttribute $hInstallDlg "editDir" "text"
  Pop $0
  ${If} $0 == ""
    MessageBox MB_ICONEXCLAMATION "请选择安装位置。"
    Return
  ${EndIf}

  StrCpy $INSTDIR "$0"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "editDir" "text" "$INSTDIR"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnInstall" "enabled" "false"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnClose" "enabled" "false"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "progress_tip" "text" "正在准备安装文件..."
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "progress_detail" "text" "正在展开安装包"
  nsNiuniuSkin::SetWindowTile $hInstallDlg "${PRODUCT_NAME} Setup"
  nsNiuniuSkin::ShowPageItem $hInstallDlg "wizardTab" 1
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrProgress" "min" "0"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrProgress" "max" "100"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrProgress" "value" "0"
  GetFunctionAddress $0 ExtractFunc
  BgWorker::CallAndWait
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrProgress" "value" "100"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "progress_tip" "text" "安装完成"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "progress_detail" "text" "Moyu.Cdr 已准备就绪"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnClose" "enabled" "true"
  nsNiuniuSkin::ShowPageItem $hInstallDlg "wizardTab" 2
FunctionEnd

Function ExtractFunc
  SetOutPath "$PLUGINSDIR"
  File /oname=app.7z "${APP_7Z_PATH}"
  ; 先解到临时 staging，再由安装核心做"备份旧 App → 换新 App"。
  ; 旧实现直接解到 $INSTDIR 再把 $INSTDIR\App 当源目录，等于先删源再复制，必然装不出可用版本。
  SetOutPath "$PLUGINSDIR\stage"
  GetFunctionAddress $R9 ExtractCallback
  Nsis7z::ExtractWithCallback "$PLUGINSDIR\app.7z" $R9
  Delete "$PLUGINSDIR\app.7z"
  Call PostInstall
FunctionEnd

Function ExtractCallback
  Pop $1
  Pop $2
  System::Int64Op $1 * 100
  Pop $3
  System::Int64Op $3 / $2
  Pop $0
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrProgress" "value" "$0"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "progress_pos" "text" "$0%"
  ${If} $1 == $2
    nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrProgress" "value" "100"
    nsNiuniuSkin::SetControlAttribute $hInstallDlg "progress_pos" "text" "100%"
  ${EndIf}
FunctionEnd

Function PostInstall
  ; EXE 与 ZIP 共用同一个安装核心：备份旧 App → staging 换新 → 失败自动回滚。
  nsExec::ExecToLog 'powershell -NoProfile -ExecutionPolicy Bypass -File "$PLUGINSDIR\stage\installer\Install-Moyu.Cdr.Release.ps1" -PackageRoot "$PLUGINSDIR\stage" -InstallRoot "$INSTDIR" -Force'
  Pop $0
  ${If} $0 != 0
    ; 静默模式不能弹窗（会挂住无人值守安装），改为写错误码并以失败退出。
    IfSilent 0 postinstall_show_error
    SetErrorLevel $0
    Abort
    postinstall_show_error:
    ${If} $0 == "3"
      MessageBox MB_ICONSTOP "检测到 CorelDRAW 正在运行，请完全退出 CorelDRAW 后重新安装。安装未修改现有版本。"
    ${Else}
      MessageBox MB_ICONSTOP "Moyu.Cdr 安装失败，错误码：$0。安装未完成，已尽量保留原版本。"
    ${EndIf}
    Abort
  ${EndIf}

  CreateDirectory "$SMPROGRAMS\Moyu.Cdr"
  CreateShortcut "$SMPROGRAMS\Moyu.Cdr\打开安装目录.lnk" "$INSTDIR"
  CreateShortcut "$SMPROGRAMS\Moyu.Cdr\卸载 Moyu.Cdr.lnk" "$INSTDIR\Uninstall.exe"

  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayName" "${PRODUCT_NAME}"
  WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
  WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
  WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "URLInfoAbout" "${PRODUCT_WEB_SITE}"
  WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "UninstallString" "$\"$INSTDIR\Uninstall.exe$\""
  WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoRepair" 1
FunctionEnd

Function OnFinished
  ExecShell open "$INSTDIR"
  nsNiuniuSkin::ExitDUISetup
FunctionEnd

Function un.onUninstall
  StrCpy $UnInstallValue 0
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnUnInstall" "enabled" "false"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "btnUninstallCancel" "enabled" "false"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "uninstall_tip" "text" "正在清理插件文件..."
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "uninstall_detail" "text" "正在调用卸载脚本"
  nsNiuniuSkin::ShowPageItem $hInstallDlg "wizardTab" 4
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrUninstProgress" "min" "0"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrUninstProgress" "max" "100"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrUninstProgress" "value" "10"

  nsExec::ExecToLog 'powershell -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\installer\Uninstall-Moyu.Cdr.ps1" -InstallRoot "$INSTDIR"'
  Pop $0
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "Moyu.Cdr 卸载脚本执行失败，错误码：$0"
    Abort
  ${EndIf}

  Delete "$SMPROGRAMS\Moyu.Cdr\打开安装目录.lnk"
  Delete "$SMPROGRAMS\Moyu.Cdr\卸载 Moyu.Cdr.lnk"
  RMDir "$SMPROGRAMS\Moyu.Cdr"
  DeleteRegKey HKCU "${PRODUCT_UNINST_KEY}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir /r "$INSTDIR\installer"
  RMDir /r "$INSTDIR\tools"
  RMDir /r "$INSTDIR\docs"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\CHANGELOG.md"
  Delete "$INSTDIR\PRD.md"
  Delete "$INSTDIR\VERSION"
  Delete "$INSTDIR\package-manifest.json"
  Delete "$INSTDIR\SHA256SUMS.txt"

  nsNiuniuSkin::SetControlAttribute $hInstallDlg "slrUninstProgress" "value" "100"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "uninstall_tip" "text" "卸载完成"
  nsNiuniuSkin::SetControlAttribute $hInstallDlg "uninstall_detail" "text" "Moyu.Cdr 已从此电脑移除"
  nsNiuniuSkin::ShowPageItem $hInstallDlg "wizardTab" 5
FunctionEnd

Function un.OnFinished
  nsNiuniuSkin::ExitDUISetup
FunctionEnd

; 注意：本安装器不支持 /S 静默安装。它依赖自定义皮肤页（nsNiuniuSkin）在页面回调里释放
; app.7z 并初始化皮肤资源，静默模式下页面不执行，实测会直接走到安装核心但拿不到安装包，
; 最终以 -196608（PowerShell "脚本不存在"）失败。要支持静默需重做"解包 → 安装"的解耦，
; 属独立工作项，不要在这里塞半个实现。
Section None
SectionEnd
