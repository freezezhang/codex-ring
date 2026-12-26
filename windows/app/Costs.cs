using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CodexRing;

sealed partial class RingWindow
{
    static readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(25) };
    string costStatus = "api.status.notConfigured";
    DateTimeOffset costsDue;
    decimal? spent;
    DateTime cycle, end;
    int generation;
    CancellationTokenSource? costRequest;
    void CancelCosts()
    {
        costRequest?.Cancel();
        costRequest = null;
        generation++;
        spent = null;
        costsDue = default;
    }
    decimal? Budget => p.Budget ?? data.Plan switch { "prolite" => 100m, "pro" => 200m, "promax" => 500m, _ => null };

    void ApiPage()
    {
        Section("api.settings.connection");
        Switch("api.settings.show",p.Costs,v => {
            p.Costs = v; generation++; spent = null; costsDue = default;
        });
        var password = new PasswordBox { Width = 245, Padding = new(7), MaxLength = 1024 };
        var project = new TextBox { Width = 245, Padding = new(7), Text = p.Project,
            ToolTip = L("api.settings.project.prompt") };
        var budget = new TextBox { Width = 162, Padding = new(7), Text = p.Budget?.ToString() ?? "",
            ToolTip = L("api.budget.prompt") };
        Row("api.settings.key",password);
        Row("api.settings.project",project);
        Row("api.settings.status",costText = Text(L(costStatus)));
        Section("api.settings.cycle");
        var day = new ComboBox { ItemsSource = Enumerable.Range(1,31), SelectedIndex = p.Day-1,
            Width = 120, Padding = new(7), MaxDropDownHeight = 270 };
        Row("api.settings.startDay",day);
        Row("api.settings.plan",Text(Plan,14,Soft));
        Row("api.settings.budget",budget);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new(0,16,0,0) };
        actions.Children.Add(Button(L("api.settings.deleteKey"),() => {
            using var k = Registry.CurrentUser.CreateSubKey(Preferences.Key);
            k.DeleteValue("CostsKey",false);
            password.Clear();
            generation++;
            spent = null;
            costStatus = "api.status.notConfigured";
            UpdateStatus();
        }));
        var save = Button(L("api.settings.save"),() => {
            string id = project.Text.Trim();
            if (id.Length > 0 && !Regex.IsMatch(id,@"^proj_[a-zA-Z0-9_-]+$")) { CostError("api.error.invalidProject"); return; }
            decimal amount = 0;
            if (budget.Text.Trim() != "" && (!decimal.TryParse(budget.Text,NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture,out amount) || amount <= 0)) { CostError("api.status.invalidBudget"); return; }
            if (password.Password.Length > 0)
            {
                if (password.Password.Any(char.IsWhiteSpace)) { CostError("api.status.keyWhitespace"); return; }
                byte[] plain = Encoding.UTF8.GetBytes(password.Password);
                try
                {
                    using var k = Registry.CurrentUser.CreateSubKey(Preferences.Key);
                    k.SetValue("CostsKey",ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser));
                }
                catch (Exception) { CostError("api.status.connectionFailed"); return; }
                finally { CryptographicOperations.ZeroMemory(plain); }
                password.Clear();
            }
            generation++;
            spent = null;
            p.Day = day.SelectedIndex+1;
            p.Project = id;
            p.Budget = amount == 0 ? null : amount;
            p.Save();
            costStatus = "api.status.saved";
            costsDue = default;
            UpdateStatus();
            _ = FetchCosts();
        },true);
        save.Margin = new(10,0,0,0);
        actions.Children.Add(save);
        body.Children.Add(actions);
    }

    void CostError(string key) { costStatus = key; UpdateStatus(); }

    StackPanel CostCard()
    {
        var s = new StackPanel();
        s.Children.Add(Text("OpenAI API",16,Ink,true));
        if (spent is not decimal cost) { s.Children.Add(Text(L(costStatus),14,Soft)); return s; }
        var ratio = Budget is > 0 ? (double)cost/(double)Budget.Value*100 : 0;
        s.Children.Add(Pair(Text(L("api.panel.spent",$"${cost:F2}"),14,Ink,true),
            Text(Budget == null ? "" : $"{Metric} {(p.Used ? ratio : Math.Max(0,100-ratio)):0}%"),10));
        if (Budget != null) s.Children.Add(Meter(Math.Clamp(p.Used ? ratio : 100-ratio,0,100),ratio));
        s.Children.Add(Pair(Text(Budget == null ? L("api.panel.noBudget") : L("api.panel.total","$"+Budget.Value.ToString("F2")),12,Soft),
            Text($"{cycle:MM/dd} – {end:MM/dd}",12,Soft),5));
        return s;
    }

    async Task FetchCosts()
    {
        if (!p.Costs || costRequest != null || smoke || network.Offline || stop.IsCancellationRequested) return;
        using var requestScope = CancellationTokenSource.CreateLinkedTokenSource(stop.Token,network.Token);
        costRequest = requestScope;
        int current = generation;
        costsDue = Now.AddMinutes(5);

        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Preferences.Key);
            if (k?.GetValue("CostsKey") is not byte[] cipher) { CostError("api.status.notConfigured"); return; }
            var raw = ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
            string secret;
            try { secret = Encoding.UTF8.GetString(raw); }
            finally { CryptographicOperations.ZeroMemory(raw); }
            DateTime Start(DateTime m) => new(m.Year,m.Month,Math.Min(p.Day,DateTime.DaysInMonth(m.Year,m.Month)));
            var now = Now;
            var start = Start(now.LocalDateTime);
            if (start > now.LocalDateTime) start = Start(start.AddMonths(-1));
            string url = "https://api.openai.com/v1/organization/costs?bucket_width=1d&limit=31" +
                $"&start_time={new DateTimeOffset(start).ToUnixTimeSeconds()}&end_time={now.ToUnixTimeSeconds()}";
            if (p.Project != "") url += "&project_ids=" + Uri.EscapeDataString(p.Project);
            decimal sum = 0;
            string cursor = "";
            CostError("common.refreshing");
            for (int i = 0; i < 32; i++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get,url+cursor);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",secret);
                using var reply = await http.SendAsync(request,requestScope.Token);
                if (current != generation) return;
                if (!reply.IsSuccessStatusCode)
                {
                    spent = null;
                    CostError((int)reply.StatusCode switch {
                        401 => "api.error.authorization", 403 => "api.error.permission",
                        429 => "api.error.rateLimited", _ => "api.error.server"
                    });
                    return;
                }
                var json = JsonNode.Parse(await reply.Content.ReadAsStringAsync(requestScope.Token))!;
                if (current != generation) return;
                foreach (var bucket in json["data"]!.AsArray())
                    foreach (var result in bucket!["results"]!.AsArray())
                    {
                        var amount = result!["amount"]!;
                        if (amount["currency"]!.ToString().ToLowerInvariant() != "usd") throw new FormatException();
                        sum += amount["value"]!.GetValue<decimal>();
                    }
                if (json["has_more"]?.GetValue<bool>() != true)
                {
                    spent = sum;
                    cycle = start;
                    end = Start(start.AddMonths(1));
                    CostError("api.status.connected");
                    return;
                }
                cursor = "&page=" + Uri.EscapeDataString(json["next_page"]!.ToString());
            }
            spent = null;
            CostError("api.error.incomplete");
        }
        catch (Exception) { if (current == generation) { spent = null; CostError("api.status.connectionFailed"); } }
        finally { if (costRequest == requestScope) { costRequest = null; UpdatePanel(); } }
    }
}
