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
        statusRow.Margin = new(16,6,0,8);
        var open = Button(L(label),() => {
            try { Process.Start(new ProcessStartInfo("ms-settings:"+uri) { UseShellExecute = true }); }
            catch (Exception) { statusRow.Text = L("settingsFailed"); }
        });
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new(16,0,0,10);
        group.Children.Add(statusRow);
        group.Children.Add(open);
    }

    void SystemStrings(string language)
    {
        void Local(string key,string en,string zh,string tw,string ja,string ko) =>
            strings[key] = language switch { "zh-Hans"=>zh,"zh-Hant"=>tw,"ja"=>ja,"ko"=>ko,_=>en };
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
