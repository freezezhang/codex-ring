using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace CodexRing;

public static class AppServer
{
    static string Locate() => Locate(Environment.GetEnvironmentVariable("CODEXRING_CODEX_EXE"),
        DesktopRoots(),Environment.GetEnvironmentVariable("PATH") ?? "",File.Exists);

    internal static IEnumerable<string> DesktopRoots()
    {
        // App package registrations are per user and contain the versioned installation path.
        using var packages = Registry.CurrentUser.OpenSubKey(
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
        foreach (var id in packages?.GetSubKeyNames() ?? [])
        {
            if (!id.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)
                || !id.EndsWith("__2p2nqsd0c76g0", StringComparison.OrdinalIgnoreCase)) continue;
            using var package = packages!.OpenSubKey(id);
            if (package?.GetValue("PackageRootFolder") is string root) yield return root;
        }
    }

    internal static string Locate(string? custom, IEnumerable<string> roots, string pathValue, Func<string,bool> exists)
    {
        if (custom != null && Path.IsPathFullyQualified(custom) && exists(custom)) return custom;
        foreach (var root in roots)
        {
            if (!Path.IsPathFullyQualified(root)) continue;
            var bundled = Path.Combine(root,"app","resources","codex.exe");
            if (exists(bundled)) return bundled;
        }
        foreach (var dir in pathValue.Split(';'))
        {
            var folder = dir.Trim('"');
            if (!Path.IsPathFullyQualified(folder)) continue;
            var path = Path.Combine(folder, "codex.exe");
            if (exists(path)) return path;
        }
        throw new FileNotFoundException();
    }

    internal static ProcessStartInfo StartInfo(string executable)
    {
        var info = new ProcessStartInfo(executable,"app-server") {
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        info.Environment.Clear();
        foreach (var name in new[] { "SystemRoot","WINDIR","SystemDrive","COMSPEC","TEMP","TMP",
            "USERPROFILE","HOMEDRIVE","HOMEPATH","HOME","LOCALAPPDATA","APPDATA","PROGRAMDATA",
            "ProgramFiles","ProgramFiles(x86)","USERDOMAIN","USERNAME","CODEX_HOME","LANG" })
            if (Environment.GetEnvironmentVariable(name) is {} value) info.Environment[name] = value;
        info.Environment["PATH"] = Environment.SystemDirectory + ";" + Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return info;
    }

    public static Task<Snapshot> Fetch(CancellationToken stop) => Read(StartInfo(Locate()),false,stop);
    public static Task<Snapshot> FetchAccount(CancellationToken stop) => Read(StartInfo(Locate()),true,stop);

    internal static async Task<Snapshot> Read(ProcessStartInfo launch, bool accountOnly, CancellationToken stop,
        TimeSpan? timeout = null, Action<int>? onStart = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(accountOnly ? 12 : 18));
        var token = deadline.Token;
        using var process = new Process { StartInfo = launch };
        token.ThrowIfCancellationRequested();
        process.Start();
        void Terminate()
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (InvalidOperationException) { } // process exited during cancellation
            catch (System.ComponentModel.Win32Exception) { }
        }
        using var cancel = token.Register(Terminate);
        try
        {
            onStart?.Invoke(process.Id);
            _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
            async Task<JsonNode?> Receive(int id)
            {
                while (await process.StandardOutput.ReadLineAsync(token) is string line)
                {
                    var message = JsonNode.Parse(line) as JsonObject ?? throw new InvalidDataException();
                    if (message?["method"] != null)
                    {
                        if (message["id"] != null || message["method"]?.ToString() == "account/chatgptAuthTokens/refresh") throw new InvalidDataException();
                        continue;
                    }
                    if (message?["id"]?.ToString() != id.ToString()) continue;
                    if (message["error"] is {} error)
                    {
                        var reason = error is JsonObject ? error["message"]?.ToString() ?? "" : "";
                        if (error is JsonObject && error["code"]?.ToString() == "401" ||
                            reason.Contains("not logged in",StringComparison.OrdinalIgnoreCase) ||
                            reason.Contains("login required",StringComparison.OrdinalIgnoreCase) ||
                            reason.Contains("authentication required",StringComparison.OrdinalIgnoreCase))
                            throw new UnauthorizedAccessException("Codex sign-in required");
                        throw new InvalidOperationException("Request unavailable");
                    }
                    return message["result"] as JsonObject ?? throw new InvalidDataException();
                }
                throw new EndOfStreamException();
            }
            var input = process.StandardInput;
            await input.WriteLineAsync("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"codex_quota_ring","title":"CodexRing","version":"development"}}}""");
            await Receive(1);
            await input.WriteLineAsync("""{"method":"initialized","params":{}}""");
            await input.WriteLineAsync(accountOnly
                ? """{"id":2,"method":"account/read","params":{"refreshToken":false}}"""
                : """{"id":2,"method":"account/rateLimits/read","params":{}}""");
            var result = await Receive(2);
            token.ThrowIfCancellationRequested();
            return accountOnly ? Snapshot.Parse(null,result?["account"]) : Snapshot.Parse(result,null);
        }
        catch (Exception) when (token.IsCancellationRequested) { throw new OperationCanceledException(token); }
        finally
        {
            try { process.StandardInput.Close(); }
            catch (IOException) { }
            if (!process.WaitForExit(500)) { Terminate(); process.WaitForExit(1000); }
        }
    }
}
