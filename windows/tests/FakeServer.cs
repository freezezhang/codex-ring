using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using CodexRing;

static class FakeServer
{
    public static async Task Serve(string scenario)
    {
        if (Environment.GetEnvironmentVariable("CODEXRING_TEST_SENTINEL") != null ||
            !string.Equals(Path.TrimEndingDirectorySeparator(Environment.CurrentDirectory),
                Path.TrimEndingDirectorySeparator(Path.GetTempPath()),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unrelated environment or working directory");
        JsonNode Next(string expected)
        {
            var request = JsonNode.Parse(Console.ReadLine()!)!;
            if (request["method"]?.ToString() != expected) throw new InvalidDataException("Unexpected method");
            return request;
        }
        Next("initialize");
        Console.WriteLine("""{"id":1,"result":{}}""");
        Next("initialized");
        bool account = scenario.StartsWith("account",StringComparison.Ordinal);
        var request = Next(account ? "account/read" : "account/rateLimits/read");
        if (account && request["params"]?["refreshToken"]?.GetValue<bool>() != false)
            throw new InvalidDataException("Unexpected refresh");
        if (scenario == "account-stall") { await Task.Delay(30000); return; }
        Console.WriteLine(scenario switch {
            "account" => """{"id":2,"result":{"account":{"type":"chatgpt","planType":"plus"}}}""",
            "account-error" => """{"id":2,"error":{"message":"fixture"}}""",
            "request" => """{"id":91,"method":"account/chatgptAuthTokens/refresh"}""",
            _ => """{"id":2,"result":{"rateLimits":{"primary":{"windowDurationMins":10080,"usedPercent":23}}}}"""
        });
        if (Console.ReadLine() != null) throw new InvalidDataException("Unexpected follow-up");
    }

    public static async Task Test(Action<string,bool> expect)
    {
        Task<Snapshot> Run(string scenario,CancellationToken token = default)
        {
            var info = AppServer.StartInfo(Environment.ProcessPath!);
            // Launch the fixture with the same runtime as its parent, including a repo-local SDK.
            var runtime = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory());
            info.Environment["DOTNET_ROOT"] = runtime.Parent!.Parent!.Parent!.FullName;
            if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
                info.Arguments = $"\"{typeof(FakeServer).Assembly.Location}\" " + info.Arguments;
            info.Arguments += " " + scenario;
            return AppServer.Read(info,scenario.StartsWith("account",StringComparison.Ordinal),token);
        }
        const string marker = "CODEXRING_TEST_SENTINEL";
        string? original = Environment.GetEnvironmentVariable(marker);
        Environment.SetEnvironmentVariable(marker,"test");
        using var stop = new CancellationTokenSource();
        try
        {
            var stalled = Run("account-stall",stop.Token);
            var quota = await Run("quota").WaitAsync(TimeSpan.FromSeconds(6));
            expect("F05 quota before stalled account",!stalled.IsCompleted && quota.Select("") is [{ Used:23 }]);
            stop.Cancel();
            try { await stalled; expect("F07 cancelled",false); } catch (OperationCanceledException) { }
            expect("F05 read account",(await Run("account")).Plan == "plus");
            try { await Run("account-error"); expect("F05 rejected account",false); }
            catch (InvalidOperationException) { }
            try { await Run("request"); expect("F07 answered server request",false); }
            catch (InvalidDataException) { }
        }
        finally
        {
            stop.Cancel();
            Environment.SetEnvironmentVariable(marker,original);
        }
    }
}
