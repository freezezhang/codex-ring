using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CodexRing;

sealed class Preferences
{
    public const string Key = @"Software\CodexRing";
    public bool Used, Locked, Follow, HideMissing, Overlay, AutoHide, Login, Absolute, Alerts, Confetti, Updates, Install;
    public bool Ring = true, Tray = true, Number = true, Strip = true, Week = true, Hours = true,
        Motion = true, Pace = true, Low = true, Restored = true, Prediction = true, Expiry = true;
    public int Size = 76, Center = 2, Minutes = 5, Theme, Days, Ticks = 1, Lead = 60, CardLead = 3;
    public double? X, Y, StripX, StripY;
    public double FollowX = .96, FollowY = .09;
    public string Language = "", Pool = "", Project = "";
    public bool Costs;
    public int Day = BillingPeriod.DefaultDay;
    public decimal? Budget;
    public Dictionary<string,string> History = new();
    static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    public static Preferences Load()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        try
        {
            if (k?.GetValue("Preferences") is string s && JsonSerializer.Deserialize<Preferences>(s, Json) is {} p)
                return p;
        }
        catch (JsonException) { }
        return new() { Used = k?.GetValue("Used") is 1, X = k?.GetValue("Left") as int?, Y = k?.GetValue("Top") as int? };
    }

    public void Save()
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        k.SetValue("Preferences", JsonSerializer.Serialize(this, Json));
    }
}

sealed partial class RingWindow
{
    readonly Preferences p;
    readonly Dictionary<string,string> strings = new();
    static readonly string[] codes = ["", "en", "zh-Hans", "zh-Hant", "ja", "ko"];

    void Translate()
    {
        strings.Clear();
        var culture = CultureInfo.CurrentUICulture;
        string code = p.Language != "" ? p.Language : culture.TwoLetterISOLanguageName switch {
            "zh" => culture.Name is "zh-HK" or "zh-TW" or "zh-MO" ? "zh-Hant" : "zh-Hans",
            "ja" => "ja", "ko" => "ko", _ => "en"
        };
        var asm = Assembly.GetExecutingAssembly();
        foreach (var lang in new[] { "en", code }.Distinct())
        {
            string name = asm.GetManifestResourceNames().Single(n => n.Contains(lang + ".lproj"));
            using var reader = new StreamReader(asm.GetManifestResourceStream(name)!);
            while (reader.ReadLine() is string line)
            {
                var hit = Regex.Match(line, "^\"([^\"]+)\" = \"(.*)\";");
                if (hit.Success) strings[hit.Groups[1].Value] = Regex.Unescape(hit.Groups[2].Value);
            }
        }
        string[] windows = code switch {
            "zh-Hans" => ["系统托盘", "托盘图标显示数字", "任务栏上方额度条", "重置位置", "暂无 Windows 更新", "开机启动设置失败"],
            "zh-Hant" => ["系統匣", "圖示顯示數字", "工作列上方額度列", "重設位置", "暫無 Windows 更新", "啟動設定失敗"],
            "ja" => ["システムトレイ", "アイコンに数値を表示", "タスクバー上の残量", "位置をリセット", "Windows 更新なし", "設定に失敗しました"],
            "ko" => ["시스템 트레이", "아이콘에 숫자 표시", "작업 표시줄 위 한도", "위치 초기화", "Windows 업데이트 없음", "시작 설정 실패"],
            _ => ["System tray", "Number on tray icon", "Quota strip above taskbar", "Reset position", "No Windows update", "Startup setting failed"]
        };
        string[] keys = ["tray", "number", "strip", "position", "current", "loginFailed"];
        for (int i = 0; i < keys.Length; i++) strings[keys[i]] = windows[i];
    }

    string L(string key, params object[] args)
    {
        var value = strings.GetValueOrDefault(key, key);
        for (int i = 0; i < args.Length; i++)
            value = value.Replace("%" + (i + 1) + "$@", args[i].ToString()).Replace("%@", args[i].ToString());
        return value.Replace("%%", "%");
    }
}
