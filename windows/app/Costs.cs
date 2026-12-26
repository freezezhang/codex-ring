using System;
using System.Globalization;
using System.IO;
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
    BillingPeriod billing;
    DateTimeOffset costFetched;
    bool hasKey;
    bool CostCurrent => spent != null && billing.Current(costFetched,Now);
    bool CostsNeeded => !CostCurrent || (Now-costFetched).TotalSeconds >= 300;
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
    decimal? Budget => p.Budget ?? identity.Plan switch { "prolite" => 100m, "pro" => 200m, "promax" => 500m, _ => null };

    void ApiPage()
    {
        Section("api.settings.connection");
        Switch("api.settings.show",p.Costs,v => {
            p.Costs = v; CancelCosts();
        });
        if (!p.Costs) return;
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
        Row("api.settings.plan",planText = Text(Plan,14,Soft));
        Row("api.settings.budget",budget);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new(0,16,0,0) };
        actions.Children.Add(Button(L("api.settings.deleteKey"),() => {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(Preferences.Key);
                k.DeleteValue("CostsKey",false);
            }
            catch (Exception) { CostError("api.status.connectionFailed"); return; }
            password.Clear();
            CancelCosts();
            p.Costs = hasKey = false;
            p.Save();
            BuildPage();
            costStatus = "api.status.notConfigured";
            UpdateStatus();
        }));
        var save = Button(L("api.settings.save"),() => {
            string id = project.Text.Trim();
            if (id.Length > 0 && !Regex.IsMatch(id,@"^proj_[a-zA-Z0-9_-]+$")) { CostError("api.error.invalidProject"); return; }
            decimal amount = 0;
            if (budget.Text.Trim() != "" && (!decimal.TryParse(budget.Text,NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture,out amount) || amount <= 0)) { CostError("api.status.invalidBudget"); return; }
            if (password.Password.Length == 0 && !hasKey) { CostError("api.status.keyRequired"); return; }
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
            hasKey = true;
            CancelCosts();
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
        s.Children.Add(Pair(Text("OpenAI API",16,Ink,true),Text(p.Project.Length == 0 ? "" : L("api.panel.project"),12,Soft)));
        if (p.Project.Length != 0) s.ToolTip = p.Project;
        if (spent != null && !CostCurrent)
        {
            s.Children.Add(Text(L("api.panel.stale"),14,Soft));
            s.Children.Add(Text(L("panel.lastSuccessfulRefresh",Beijing(costFetched)),12,Soft));
            s.Children.Add(Button(L("menu.refreshNow"),ManualRefresh));
            return s;
        }
        if (spent is not decimal cost) { s.Children.Add(Text(L(costStatus),14,Soft)); return s; }
        var ratio = Budget is > 0 ? Math.Max(0,(double)cost)/(double)Budget.Value*100 : 0;
        s.Children.Add(Pair(Text(L("api.panel.spent",$"${cost:F2}"),14,Ink,true),
            Text(Budget == null ? "" : $"{Metric} {(p.Used ? ratio : Math.Max(0,100-ratio)):0}%"),10));
        if (Budget != null) s.Children.Add(Meter(Math.Clamp(p.Used ? ratio : 100-ratio,0,100),ratio));
        s.Children.Add(Pair(Text(Budget == null ? L("api.panel.noBudget") : L("api.panel.total","$"+Budget.Value.ToString("F2")),12,Soft),
            Text($"{billing.Start:yyyy.MM.dd} – {billing.End:yyyy.MM.dd}",12,Soft),5));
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
            if (k?.GetValue("CostsKey") is not byte[] cipher) { hasKey = false; CostError("api.status.notConfigured"); return; }
            hasKey = true;
            var raw = ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
            string secret;
            try { secret = Encoding.UTF8.GetString(raw); }
            finally { CryptographicOperations.ZeroMemory(raw); }
            var now = Now;
            var period = BillingPeriod.At(now,p.Day,TimeZoneInfo.Local);
            string url = "https://api.openai.com/v1/organization/costs?bucket_width=1d&limit=31" +
                $"&start_time={period.Start.ToUnixTimeSeconds()}&end_time={now.ToUnixTimeSeconds()}";
            if (p.Project != "") url += "&project_ids=" + Uri.EscapeDataString(p.Project);
            CostError("common.refreshing");
            async Task<JsonNode?> Load(string? cursor)
            {
                string page = cursor == null ? "" : "&page=" + Uri.EscapeDataString(cursor);
                using var request = new HttpRequestMessage(HttpMethod.Get,url+page);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",secret);
                using var reply = await http.SendAsync(request,requestScope.Token);
                reply.EnsureSuccessStatusCode();
                return JsonNode.Parse(await reply.Content.ReadAsStringAsync(requestScope.Token));
            }
            var sum = await CostPages.Read(Load,requestScope.Token);
            if (current != generation || requestScope.IsCancellationRequested) return;
            spent = sum;
            billing = period;
            costFetched = now;
            CostError("api.status.connected");
        }
        catch (Exception error)
        {
            if (current == generation && !requestScope.IsCancellationRequested)
            {
                CostError(error switch {
                    EndOfStreamException => "api.error.incomplete",
                    InvalidDataException or System.Text.Json.JsonException or OverflowException => "api.error.invalidResponse",
                    HttpRequestException e => (int?)e.StatusCode switch {
                        401 => "api.error.authorization", 403 => "api.error.permission",
                        429 => "api.error.rateLimited", >=500 => "api.error.server", _ => "api.status.connectionFailed" },
                    _ => "api.status.connectionFailed"
                });
            }
        }
        finally { if (costRequest == requestScope) { costRequest = null; UpdatePanel(); } }
    }
}
