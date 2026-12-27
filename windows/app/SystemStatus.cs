using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CodexRing;

sealed partial class RingWindow
{
    [DllImport("shell32.dll")]
    static extern int SHQueryUserNotificationState(out int state);

    static string Notifications(object? enabled,int state) => enabled is 0 ? "notificationsDisabled" :
        state is 1 or 2 or 3 or 4 or 6 or 7 ? "notificationsQuiet" :
        state == 5 ? "notificationsReady" : "login.unknown";

    static string NotificationState()
    {
        try
        {
            var enabled = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\PushNotifications","ToastEnabled",null);
            return Notifications(enabled,SHQueryUserNotificationState(out int state)==0 ? state : 0);
        }
        catch (Exception) { return "login.unknown"; }
    }

    // StartupApproved is an optional Explorer hint. Never change its contents.
    static string Startup(string? command,string current,byte[]? approval)
    {
        if (string.IsNullOrWhiteSpace(command)) return "login.disabled";
        var path = Environment.ExpandEnvironmentVariables(command.Trim().Trim('"'));
        if (!string.Equals(path,current,StringComparison.OrdinalIgnoreCase)) return "loginMoved";
        return approval switch {
            [3 or 7, ..] => "loginBlocked", null or [2 or 6, ..] => "loginRegistered", _ => "login.unknown"
        };
    }

    // Read back the exact value Windows will use. Never claim success after a failed or ignored write.
    static bool WriteStartup(bool on, string? exe, Action<string?> write, Func<string?> read)
    {
        if (on && string.IsNullOrWhiteSpace(exe)) return false;
        try
        {
            var command = on ? $"\"{exe}\"" : null;
            write(command);
            return string.Equals(command,read(),StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; }
    }

    static string StartupState()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            using var approvals = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            return Startup(run?.GetValue("CodexRing") as string,Environment.ProcessPath ?? "",
                approvals?.GetValue("CodexRing") as byte[]);
        }
        catch (Exception) { return "login.unknown"; }
    }

    void SystemRows(string state,string label,string uri)
    {
        var statusRow = Text(L(state),14,Soft);
        statusRow.TextWrapping = TextWrapping.Wrap;
        var title=Text(L(uri=="startupapps" ? "settings.startup.status":"settings.alerts.permission"));
        var permission=Pair(title,statusRow);
        permission.Margin=new(16,5,0,8);
        var open = Button(L(label),() => {
            try { Process.Start(new ProcessStartInfo("ms-settings:"+uri) { UseShellExecute = true }); }
            catch (Exception) { statusRow.Text = L("settingsFailed"); }
        });
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new(16,0,0,10);
        group.Children.Add(permission);
        group.Children.Add(open);
    }

    void SystemStrings(string language)
    {
        void Local(string key,string en,string zh,string tw,string ja,string ko) =>
            strings[key] = language switch { "zh-Hans"=>zh,"zh-Hant"=>tw,"ja"=>ja,"ko"=>ko,_=>en };
        Local("installUpdate","Install update","安装更新","安裝更新","更新をインストール","업데이트 설치");
        Local("restartUpdate","Restart now","立即重启","立即重新啟動","今すぐ再起動","지금 다시 시작");
        Local("installingUpdate","Installing %@…","正在安装 %@…","正在安裝 %@…","%@ をインストール中…","%@ 설치 중…");
        Local("updateReady","%@ ready on restart","重启后使用 %@","重新啟動後使用 %@","再起動後に %@ を使用","다시 시작하면 %@ 적용");
        Local("updateRejected","Update verification failed","更新验证失败","更新驗證失敗","更新の検証に失敗","업데이트 확인 실패");
        Local("installFailed","Installation failed","更新安装失败","更新安裝失敗","インストールに失敗","설치 실패");
        Local("tray.help","Open quota details from the system tray.","点击托盘图标打开额度面板。","按一下系統匣圖示開啟額度面板。","トレイアイコンから使用量を表示します。","트레이 아이콘에서 사용량을 확인합니다.");
        Local("settings.ring.show.help","Reopen CodexRing to access settings if both the ring and tray are hidden.",
            "若圆环和托盘图标均已隐藏，重新打开 CodexRing 可进入设置。","若圓環和系統匣圖示都已隱藏，重新開啟 CodexRing 可進入設定。",
            "両方を非表示にした場合は CodexRing を再度開いて設定します。","모두 숨긴 경우 CodexRing을 다시 열어 설정하세요.");
        Local("api.settings.key.help","Use an Admin API key with cost access. Windows protects it for this user. Leave blank to keep the saved key.",
            "需要有费用查询权限的 Admin API Key。Windows 仅为当前用户加密保存，留空会保留已保存的 Key。",
            "需要有費用查詢權限的 Admin API Key。Windows 僅為目前使用者加密儲存，留空會保留原有的 Key。",
            "費用を照会できる管理者キーを Windows で暗号化します。空欄なら保存済みのキーを保持します。",
            "비용 조회용 관리 키를 Windows에서 암호화합니다. 비워 두면 기존 키를 유지합니다.");
        Local("settings.language.picker.help","Use the Windows display language when supported. Otherwise use English.",
            "跟随系统时优先使用 Windows 显示语言，未支持的语言使用英文。","跟隨系統時優先使用 Windows 顯示語言，未支援的語言使用英文。",
            "Windows の表示言語が未対応の場合は英語を使用します。","Windows 표시 언어를 지원하지 않으면 영어를 사용합니다.");
        Local("settings.ring.center.help","Prefer depleted quota or the one forecast to run out first, then the lower remaining percentage.",
            "优先显示已耗尽或预计更早耗尽的额度，无法预测时显示剩余比例较低的一项。","優先顯示已耗盡或預計更早耗盡的額度，無法預測時顯示剩餘比例較低的一項。",
            "使い切った枠、先に尽きる予測の枠、残量の少ない枠の順に優先します。","소진된 한도, 먼저 소진될 한도, 남은 비율이 낮은 한도 순으로 표시합니다.");
        Local("ring.help.overlay","Click for Codex usage. Right-click for settings.","点击打开 Codex 用量菜单，右键打开设置。","按一下開啟 Codex 用量選單，按右鍵開啟設定。","クリックで Codex 使用量、右クリックで設定を開きます。","클릭하면 Codex 사용량, 우클릭하면 설정이 열립니다.");
        Local("windowsKeyPrompt","Stored only on this PC","仅保存在这台电脑上","僅保存在這台電腦上","この PC にのみ保存","이 PC에만 저장");
        Local("appearanceSection","Appearance and system tray","外观与托盘","外觀與系統匣","外観とシステムトレイ","모양과 시스템 트레이");
        Local("previewBoth","Preview both tray icons","预览双周期托盘图标","預覽雙週期系統匣圖示","両方のトレイアイコンをプレビュー","두 트레이 아이콘 미리 보기");
        Local("previewBoth.help","Only while this debug window is open","仅在调试窗口打开时生效，不更改显示偏好","僅在偵錯視窗開啟時生效","このデバッグ画面を閉じると元に戻ります","디버그 창을 닫으면 복원됩니다");
        Local("focusRing","Focus ring","聚焦圆环","聚焦圓環","リングにフォーカス","링에 포커스");
        Local("testNotice","Send test notification","发送测试通知","傳送測試通知","テスト通知を送信","테스트 알림 보내기");
        Local("noticeBody","Test notification","测试通知","測試通知","テスト通知","테스트 알림");
        Local("noticeFailed","Could not send notification","无法发送通知","無法傳送通知","通知を送信できません","알림 전송 실패");
        Local("hostHidden","Codex window hidden","Codex 窗口当前不可见","Codex 視窗目前不可見","Codex ウィンドウは非表示です","Codex 창 숨김");
        Local("probeStats","scans/hits/errors","扫描/命中/异常","掃描/命中/錯誤","走査/ヒット/エラー","스캔/적중/오류");
        Local("retryOverlay","Find usage control again","重新查找额度控件","重新尋找額度控制項","使用量ボタンを再検索","사용량 버튼 다시 찾기");
        Local("motionOff","Windows animations are off","Windows 动画已关闭","Windows 動畫已關閉","Windows のアニメーションはオフです","Windows 애니메이션 꺼짐");
        Local("hostAbsent","No Codex window","未找到 Codex 窗口","找不到 Codex 視窗","Codex ウィンドウなし","Codex 창 없음");
        Local("controlMissing","Following · control unavailable","普通跟随，未找到用量按钮","一般跟隨，找不到用量按鈕","追従中 · 使用量ボタンなし","일반 추적 · 사용량 버튼 없음");
        Local("pressFailed","Could not open usage","无法打开用量菜单","無法開啟用量選單","使用量を開けません","사용량을 열 수 없음");
        Local("accessMissing","Access unavailable","无法访问 Codex 控件","無法存取 Codex 控制項","アクセスできません","접근할 수 없음");
        Local("copyDetails","Copy diagnostics","复制诊断信息","複製診斷資訊","診断情報をコピー","진단 정보 복사");
        Local("copyFailed","Clipboard unavailable","剪贴板不可用","剪貼簿無法使用","コピーできません","복사할 수 없음");
        Local("loginRegistered","Registered at sign-in","已注册启动项","已註冊啟動項","スタートアップに登録済み","시작 앱에 등록됨");
        Local("loginBlocked","Disabled in Windows","已在 Windows 中禁用","已在 Windows 停用","Windows で無効","Windows에서 사용 안 함");
        Local("loginMoved","Path changed. Enable again.","程序路径已变更，请重新开启","程式路徑已變更，請重新啟用","パスが変わりました。再度有効にしてください","경로 변경됨. 다시 켜세요");
        Local("startupApps","Startup apps","启动应用","啟動應用程式","スタートアップ アプリ","시작 앱");
        Local("notificationsDisabled","Windows notifications are off","Windows 通知已关闭","Windows 通知已關閉","Windows 通知はオフです","Windows 알림 꺼짐");
        Local("notificationsReady","Windows accepts notifications","系统当前可接收通知","系統目前可接收通知","通知を受信できます","시스템 알림 수신 가능");
        Local("notificationsQuiet","Windows is suppressing notifications","系统暂时抑制通知","系統暫時抑制通知","通知は一時停止中です","시스템 알림 일시 중지됨");
        Local("settingsFailed","Could not open Windows Settings","无法打开 Windows 设置","無法開啟 Windows 設定","Windows 設定を開けません","Windows 설정을 열 수 없음");
    }
}
