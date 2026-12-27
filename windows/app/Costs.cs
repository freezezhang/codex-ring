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
using System.Windows.Media;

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
    readonly SemaphoreSlim keyQueue = new(1,1);
    ICostKeyStore keys = new CostKeyStore();
    bool savingKey;
    sealed class CostDraft(Preferences prefs)
    {
        public readonly PasswordBox Password = new() { Width = 245, Padding = new(7), MaxLength = 1024 };
        public readonly TextBox Project = new() { Width = 245, Padding = new(7), Text = prefs.Project };
        public readonly TextBox Budget = new() { Width = 162, Padding = new(7), Text = prefs.Budget?.ToString() ?? "" };
        public int Day = prefs.Day;
    }
    CostDraft? draft;
    Button? planRefresh;
    string DisplayedPlan => identity.Plan.Length>0 ? Plan :
        L(identityQuery!=null ? "api.plan.detecting" : "api.plan.unknown");
    TextBlock? budgetHint;
    string BudgetPrompt => AutomaticBudget is {} amount ?
        L("api.budget.automatic",amount.ToString("$0.00",CultureInfo.InvariantCulture)) : L("api.budget.prompt");

    async Task<T> KeyOperation<T>(Func<T> operation,CancellationToken token)
    {
        await keyQueue.WaitAsync(token);
        try { return await Task.Run(operation,token); }
        finally { keyQueue.Release(); }
    }

    void CancelCosts(bool clear = true)
    {
        costRequest?.Cancel();
        costRequest = null;
        generation++;
        if (clear) spent = null;
        costsDue = default;
    }
    decimal? Budget => p.Budget ?? AutomaticBudget;
    decimal? AutomaticBudget => identity.Plan switch { "prolite" => 100m, "pro" => 200m, "promax" => 500m, _ => null };

    void ApiPage()
    {
        StartCard(18);
        Switch("api.settings.show",p.Costs,v => {
            p.Costs = v;
            CancelCosts();
            if (v) { _ = RefreshIdentity(true); _ = FetchCosts(); }
        },!savingKey);
        if (!p.Costs) return;
        Section("api.settings.connection");
        var input = draft ??= new(p);
        void Field(string key,Control field,string prompt)
        {
            if (field.Parent is Panel parent) parent.Children.Remove(field);
            field.IsEnabled=!savingKey;
            field.Background=Brushes.Transparent;
            field.Foreground=Ink;
            field.BorderThickness=new(0);
            field.HorizontalContentAlignment=HorizontalAlignment.Right;
            field.VerticalContentAlignment=VerticalAlignment.Center;
            field.Padding=new(3);
            System.Windows.Automation.AutomationProperties.SetName(field,L(key));
            System.Windows.Automation.AutomationProperties.SetAutomationId(field,key);
            System.Windows.Automation.AutomationProperties.SetHelpText(field,prompt);
            var hint=Text(prompt,14,Soft);
            if (field==input.Budget) budgetHint=hint;
            hint.Margin=new(0,0,3,0);
            hint.HorizontalAlignment=HorizontalAlignment.Right;
            hint.IsHitTestVisible=false;
            hint.MaxWidth=field.Width-6;
            var grid=new Grid { Children={ hint,field } };
            void UpdateHint()
            {
                bool empty;
                if (field is PasswordBox password)
                {
                    using var secret=password.SecurePassword;
                    empty=secret.Length==0;
                }
                else empty=((TextBox)field).Text.Length==0;
                hint.Visibility=empty && !field.IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Collapsed;
            }
            grid.IsKeyboardFocusWithinChanged+=(_,_)=>UpdateHint();
            UpdateHint();
            Row(key,grid);
        }
        Field("api.settings.key",input.Password,L("windowsKeyPrompt"));
        Field("api.settings.project",input.Project,L("api.settings.project.prompt"));
        Row("api.settings.status",costText = Text(L(costStatus),14,Soft));
        Section("api.settings.cycle");
        Pick("api.settings.startDay",Enumerable.Range(1,31).Select(i=>L("api.settings.startDay.option",i)).ToArray(),
            input.Day-1,i=>input.Day=i+1,draftOnly:true).IsEnabled=!savingKey;
        var refresh = Button("↻",async () => {
            if (planRefresh!=null) planRefresh.IsEnabled=false;
            await RefreshIdentity(true);
            if (planRefresh!=null) planRefresh.IsEnabled=true;
        });
        planRefresh=refresh;
        refresh.Background=Brushes.Transparent;
        refresh.Padding=new(3,0,3,0);
        refresh.ToolTip = L("api.settings.plan.refresh");
        System.Windows.Automation.AutomationProperties.SetName(refresh,L("api.settings.plan.refresh"));
        var plan = new StackPanel { Orientation = Orientation.Horizontal };
        plan.Children.Add(planText = Text(DisplayedPlan + "  ",14,Soft));
        plan.Children.Add(refresh);
        Row("api.settings.plan",plan);
        Field("api.settings.budget",input.Budget,BudgetPrompt);
        StartCard(10);
        var save=Button(L("api.settings.save"),()=>_ = CommitCosts(false),true);
        save.HorizontalAlignment=HorizontalAlignment.Left;
        var actions=Pair(save,Button(L("api.settings.deleteKey"),()=>_ = CommitCosts(true)));
        actions.IsEnabled=!savingKey;
        actions.Margin=new(0,6,0,6);
        group.Children.Add(actions);
    }

    async Task CommitCosts(bool delete)
    {
        if (savingKey || draft is not {} input || !p.Costs) return;
        string id = input.Project.Text.Trim();
        decimal amount = 0;
        byte[]? plain = null;
        if (!delete)
        {
            if (id.Length > 0 && !Regex.IsMatch(id,@"^proj_[a-zA-Z0-9_-]+$")) { CostError("api.error.invalidProject"); return; }
            if (input.Budget.Text.Trim().Length > 0 && (!decimal.TryParse(input.Budget.Text.Trim(),NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture,out amount) || amount <= 0)) { CostError("api.status.invalidBudget"); return; }
            string password = input.Password.Password;
            if (password.Any(char.IsWhiteSpace)) { CostError("api.status.keyWhitespace"); return; }
            if (password.Length > 0) plain = Encoding.UTF8.GetBytes(password);
        }

        savingKey = true;
        CancelCosts(false);
        CostError("common.refreshing");
        if (page == 4) BuildPage();
        bool refresh = false;
        try
        {
            bool valid = await KeyOperation(() => {
                if (delete) keys.Delete();
                else if (plain != null) keys.Write(plain);
                else return !string.IsNullOrEmpty(keys.Read());
                return true;
            },stop.Token);
            if (!valid)
            {
                hasKey = false;
                spent = null;
                CostError("api.status.keyRequired");
                return;
            }
            spent = null;
            hasKey = !delete;
            if (delete) p.Costs = false;
            else
            {
                p.Day = input.Day;
                p.Project = id;
                p.Budget = amount == 0 ? null : amount;
            }
            if (!smoke) p.Save();
            input.Password.Clear();
            draft = null;
            CostError(delete ? "api.status.notConfigured" : "api.status.saved");
            refresh = !delete;
        }
        catch (Exception) { CostError("keyError"); }
        finally
        {
            if (plain != null) CryptographicOperations.ZeroMemory(plain);
            savingKey = false;
            costsDue = Now.AddMinutes(5);
            if (!stop.IsCancellationRequested)
            {
                if (page == 4) BuildPage();
                UpdatePanel();
                if (refresh) _ = FetchCosts();
            }
        }
    }

    void CostError(string key) { costStatus = key; UpdateStatus(); }

    StackPanel CostCard()
    {
        var s = new StackPanel();
        var scope = PanelText(p.Project.Length == 0 ? "" : L("api.panel.project"),11.5,PanelSecondary);
        scope.ToolTip = p.Project.Length == 0 ? L("api.panel.organization.help") : p.Project;
        var heading=Pair(PanelText("OpenAI API",15,PanelInk,true),scope);
        heading.ToolTip=scope.ToolTip;
        s.Children.Add(heading);
        void Actions()
        {
            var group = new StackPanel { Orientation = Orientation.Horizontal };
            group.Children.Add(Button(L("menu.refreshNow"),ManualRefresh));
            var config = Button(L("common.settings"),() => { page = 4; Settings(); BuildPage(); });
            config.Margin = new(8,0,0,0);
            group.Children.Add(config);
            s.Children.Add(group);
        }
        if (spent != null && !CostCurrent)
        {
            var stale=PanelNotice(L("api.panel.stale"),costFetched,false);
            stale.Margin=new(0,12,0,8);
            s.Children.Add(stale);
            Actions();
            return s;
        }
        if (costStatus is not ("api.status.connected" or "api.status.saved"))
        {
            var message=PanelNotice(L(costStatus),costFetched,costStatus=="common.refreshing",network.Offline);
            message.Margin=new(0,12,0,8);
            s.Children.Add(message);
            if (costStatus != "common.refreshing") Actions();
        }
        if (spent is not decimal cost) return s;
        var ratio = Budget is > 0 ? Math.Max(0,(double)cost)/(double)Budget.Value*100 : 0;
        s.Children.Add(Pair(PanelText(L("api.panel.spent",cost.ToString("$0.00",CultureInfo.InvariantCulture)),13,PanelInk,true),
            PanelText(Budget == null ? "" : $"{Metric} {(p.Used ? ratio : Math.Max(0,100-ratio)):0}%",13,PanelInk,true),16));
        if (Budget != null)
        {
            var bar = Meter(Math.Clamp(p.Used ? ratio : 100-ratio,0,100),ratio,popover:true);
            bar.ToolTip = L(p.Budget.HasValue ? "api.panel.total.manual.help" : "api.panel.total.estimated.help");
            System.Windows.Automation.AutomationProperties.SetName(bar,L("api.panel.progress.a11y"));
            System.Windows.Automation.AutomationProperties.SetHelpText(bar,L("settings.metric.used")+$" {ratio:0}%");
            s.Children.Add(bar);
        }
        var total=PanelText(Budget==null ? L("api.panel.noBudget") :
            L("api.panel.total",Budget.Value.ToString("$0.00",CultureInfo.InvariantCulture)),11.5,PanelSecondary);
        if (Budget!=null) total.ToolTip=L(p.Budget.HasValue ? "api.panel.total.manual.help" : "api.panel.total.estimated.help");
        var period=PanelText(FormattableString.Invariant($"{billing.Start:yyyy.MM.dd} – {billing.End:yyyy.MM.dd}"),11,PanelSecondary);
        period.ToolTip=L("api.panel.period.help",Beijing(costFetched));
        s.Children.Add(PanelRow(total,RightValue(period),8,10));
        return s;
    }

    async Task FetchCosts(HttpClient? testClient = null)
    {
        if (!p.Costs || savingKey || costRequest != null || (smoke && testClient == null) || stop.IsCancellationRequested) return;
        bool offline = network.Offline;
        using var requestScope = CancellationTokenSource.CreateLinkedTokenSource(stop.Token,
            offline ? CancellationToken.None : network.Token);
        costRequest = requestScope;
        int current = generation;
        costsDue = Now.AddMinutes(5);

        try
        {
            string? secret;
            try
            {
                if (offline)
                {
                    bool configured = await KeyOperation(() => keys.Configured,requestScope.Token);
                    if (current == generation && !requestScope.IsCancellationRequested)
                    {
                        hasKey = configured;
                        CostError(configured ? "status.offline" : "api.status.notConfigured");
                    }
                    return;
                }
                secret = await KeyOperation(keys.Read,requestScope.Token);
            }
            catch (Exception)
            {
                if (current == generation && !requestScope.IsCancellationRequested) CostError("keyError");
                return;
            }
            if (current != generation || requestScope.IsCancellationRequested) return;
            if (string.IsNullOrEmpty(secret))
            {
                spent = null;
                hasKey = false;
                CostError("api.status.notConfigured");
                return;
            }
            hasKey = true;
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
                using var reply = await (testClient ?? http).SendAsync(request,requestScope.Token);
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
