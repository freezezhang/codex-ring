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
    public bool Used, Locked, Follow, HideMissing, Overlay, Login, Absolute, Alerts, Confetti, Updates, Install;
    public bool Ring = true, Tray = true, Number = true, Week = true, Hours, AutoHide = true,
        Motion = true, Pace = true, Low = true, Restored = true, Prediction = true, Expiry = true;
    public int Size = 64, Center, Minutes = 1, Theme, Days = 7, Ticks = 1, Lead = 60, CardLead = 3;
    public double? X, Y, FreeU, FreeV;
    public string DisplayId = "";
    public double FollowX = 1, FollowY;
    public string Language = "", Pool = "", Project = "";
    public bool Costs;
    public int Day = BillingPeriod.DefaultDay;
    public decimal? Budget;
    public Dictionary<string,string> History = new();
    static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    public static Preferences Load()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key);
            if (k?.GetValue("Preferences") is string s) return Decode(s);
            return Legacy(k?.GetValue("Used"),k?.GetValue("Left"),k?.GetValue("Top"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        { return new(); }
    }

    internal static Preferences Legacy(object? used,object? left,object? top) =>
        new() { Used = used is 1,X = left as int?,Y = top as int? };

    internal static Preferences Decode(string json)
    {
        var prefs = new Preferences();
        JsonDocument parsed;
        try { parsed = JsonDocument.Parse(json); }
        catch (JsonException) { return prefs; }
        using var fields = parsed;
        if (fields.RootElement.ValueKind != JsonValueKind.Object) return prefs;
        foreach (var field in typeof(Preferences).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!fields.RootElement.TryGetProperty(field.Name,out var value)) continue;
            try
            {
                var setting = value.Deserialize(field.FieldType,Json);
                if (setting != null && !(setting is double d && !double.IsFinite(d))) field.SetValue(prefs,setting);
            }
            catch (JsonException) { /* Keep the default for just this field. */ }
        }
        if (prefs.Size is not (26 or 32 or 56 or 64 or 76)) prefs.Size = 64;
        if (prefs.Center is < 0 or > 2) prefs.Center = 0;
        if (prefs.Minutes is not (1 or 2 or 5)) prefs.Minutes = 1;
        if (prefs.Theme is < 0 or > 2) prefs.Theme = 0;
        if (prefs.Ticks is < 0 or > 2) prefs.Ticks = 1;
        if (prefs.Days != 0 && prefs.Days is < 4 or > 7) prefs.Days = 7;
        if (prefs.Day is < 1 or > 31) prefs.Day = BillingPeriod.DefaultDay;
        if (prefs.Lead is not (15 or 30 or 60 or 120)) prefs.Lead = 60;
        prefs.CardLead = Math.Clamp(prefs.CardLead,1,30);
        prefs.FollowX = Math.Clamp(prefs.FollowX,0,1);
        prefs.FollowY = Math.Clamp(prefs.FollowY,0,1);
        if (prefs.Language is not ("" or "en" or "zh-Hans" or "zh-Hant" or "ja" or "ko")) prefs.Language = "";
        prefs.Pool = Snapshot.Normalize(prefs.Pool);
        if (!prefs.Week && !prefs.Hours) prefs.Week = true;
        if (prefs.Budget <= 0) prefs.Budget = null;
        return prefs;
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
        if (!codes.Contains(p.Language)) p.Language = "";
        var culture = CultureInfo.CurrentUICulture;
        string code = p.Language != "" ? p.Language : culture.TwoLetterISOLanguageName switch {
            "zh" => culture.Name.Contains("Hant") || culture.Name is "zh-HK" or "zh-TW" or "zh-MO" ? "zh-Hant" : "zh-Hans",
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
        strings["signedOut"] = code switch {
            "zh-Hans" => "请先登录 Codex", "zh-Hant" => "請先登入 Codex", "ja" => "Codex にログインしてください",
            "ko" => "Codex에 로그인하세요", _ => "Sign in to Codex"
        };
        strings["organization"] = code switch {
            "zh-Hans" => "整个组织", "zh-Hant" => "整個組織", "ja" => "組織全体", "ko" => "전체 조직", _ => "Organization"
        };
        SystemStrings(code);
        strings["keyError"] = code switch {
            "zh-Hans" => "无法访问本机保存的密钥，请重试", "zh-Hant" => "無法存取本機金鑰，請重試",
            "ja" => "保存したキーにアクセスできません。再試行してください", "ko" => "저장된 키에 액세스할 수 없습니다. 다시 시도하세요",
            _ => "Cannot access the saved key. Try again."
        };
        string[] windows = code switch {
            "zh-Hans" => ["在任务栏通知区域显示", "在托盘图标中显示额度", "重置位置", "暂无 Windows 更新", "开机启动设置失败"],
            "zh-Hant" => ["系統匣", "圖示顯示數字", "重設位置", "暫無 Windows 更新", "啟動設定失敗"],
            "ja" => ["システムトレイ", "アイコンに数値を表示", "位置をリセット", "Windows 更新なし", "設定に失敗しました"],
            "ko" => ["시스템 트레이", "아이콘에 숫자 표시", "위치 초기화", "Windows 업데이트 없음", "시작 설정 실패"],
            _ => ["System tray", "Number on tray icon", "Reset position", "No Windows update", "Startup setting failed"]
        };
        string[] keys = ["tray", "number", "position", "current", "loginFailed"];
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
