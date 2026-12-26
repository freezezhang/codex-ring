using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace CodexRing;

public static class AppServer
{
    static string Locate()
    {
        var custom = Environment.GetEnvironmentVariable("CODEXRING_CODEX_EXE");
        if (custom != null && Path.IsPathFullyQualified(custom) && File.Exists(custom)) return custom;

        // App package registrations are per user and contain the versioned installation path.
        using var packages = Registry.CurrentUser.OpenSubKey(
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
        foreach (var id in packages?.GetSubKeyNames() ?? [])
        {
            if (!id.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)
                || !id.EndsWith("__2p2nqsd0c76g0", StringComparison.OrdinalIgnoreCase)) continue;
            using var package = packages!.OpenSubKey(id);
            if (package?.GetValue("PackageRootFolder") is string root)
            {
                var path = Path.Combine(root, "app", "resources", "codex.exe");
                if (File.Exists(path)) return path;
            }
        }
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var folder = dir.Trim('"');
            if (!Path.IsPathFullyQualified(folder)) continue;
            var path = Path.Combine(folder, "codex.exe");
            if (File.Exists(path)) return path;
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

    public static async Task<Snapshot> Fetch(CancellationToken stop)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(TimeSpan.FromSeconds(18));
        var token = deadline.Token;
        using var process = new Process { StartInfo = StartInfo(Locate()) };
        token.ThrowIfCancellationRequested();
        process.Start();
        try
        {
            _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
            async Task<JsonNode?> Receive(int id)
            {
                while (await process.StandardOutput.ReadLineAsync(token) is string line)
                {
                    var message = JsonNode.Parse(line);
                    if (message?["method"] != null)
                    {
                        if (message["id"] != null || message["method"]?.ToString() == "account/chatgptAuthTokens/refresh") throw new InvalidDataException();
                        continue;
                    }
                    if (message?["id"]?.ToString() != id.ToString()) continue;
                    if (message["error"] != null) throw new InvalidDataException();
                    return message["result"] as JsonObject ?? throw new InvalidDataException();
                }
                throw new EndOfStreamException();
            }
            var input = process.StandardInput;
            await input.WriteLineAsync("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"codex_quota_ring","title":"CodexRing","version":"development"}}}""");
            await Receive(1);
            await input.WriteLineAsync("""{"method":"initialized","params":{}}""");
            await input.WriteLineAsync("""{"id":2,"method":"account/rateLimits/read","params":{}}""");
            var limits = await Receive(2);
            JsonNode? account = null;
            try
            {
                await input.WriteLineAsync("""{"id":3,"method":"account/read","params":{"refreshToken":false}}""");
                account = (await Receive(3))?["account"];
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException)
            {
                // Account metadata is optional. Preserve valid quota data.
            }
            stop.ThrowIfCancellationRequested();
            return Snapshot.Parse(limits, account);
        }
        finally
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(500)) process.Kill(true);
        }
    }
}
