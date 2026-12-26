using System;
using System.IO;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CodexRing;

static class Updates
{
    // An unsigned preview is intentionally unable to enroll itself in a signing channel.
    public static readonly string? PublicKey = ReadKey();
    static string? ReadKey()
    {
        using var stream = typeof(Updates).Assembly.GetManifestResourceStream("CodexRing.UpdateKey");
        if (stream == null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }

    public static byte[] Manifest(string filename, byte[] digest) =>
        Encoding.ASCII.GetBytes(filename + "\n" + Convert.ToHexString(digest) + "\n");

    public static bool Verify(string publicKey, string filename, byte[] digest, byte[] signature)
    {
        using var verifier = ECDsa.Create();
        verifier.ImportFromPem(publicKey);
        return verifier.VerifyData(Manifest(filename,digest),signature,HashAlgorithmName.SHA256);
    }

    internal static string Asset(Version version) => $"CodexRing-{version}-Windows-x64.exe";
    internal record Release(Version Version,bool Signed);
    internal static Release? Candidate(JsonNode? json,Version installed)
    {
        if (json is not JsonObject || json["draft"]?.GetValue<bool>()==true ||
            json["prerelease"]?.GetValue<bool>()==true || json["assets"] is not JsonArray assets) return null;
        var tag = json["tag_name"]?.ToString();
        if (tag==null || !tag.StartsWith('v') || !Version.TryParse(tag[1..],out var version) ||
            version.Build<0 || version.Revision>=0 || tag!="v"+version || version<=installed) return null;
        string name = Asset(version);
        var names = assets.OfType<JsonObject>().Select(a=>a["name"]?.ToString()).ToArray();
        return names.Contains(name) ? new(version,names.Contains(name+".sig")) : null;
    }

    internal static async Task<Release?> Latest(HttpClient client,Version installed,CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.github.com/repos/freezezhang/codex-ring/releases/latest");
        request.Headers.UserAgent.ParseAdd("CodexRing/" + installed);
        using var response = await client.SendAsync(request,token);
        response.EnsureSuccessStatusCode();
        return Candidate(JsonNode.Parse(await response.Content.ReadAsStringAsync(token)),installed);
    }

    static readonly HttpClient downloads = new(new HttpClientHandler { AllowAutoRedirect = true,
        MaxAutomaticRedirections = 4 }) { Timeout = TimeSpan.FromMinutes(5) };

    public static async Task Stage(Version version, CancellationToken token)
    {
        if (PublicKey == null || Environment.ProcessPath is not {} current ||
            !Path.GetFileName(current).Equals("CodexRing.exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException();
        string filename = Asset(version);
        string address = $"https://github.com/freezezhang/codex-ring/releases/download/v{version}/{filename}";
        byte[] signature = await downloads.GetByteArrayAsync(address+".sig",token);
        using var remote = await downloads.GetStreamAsync(address,token);
        await Install(current,version,signature,remote,token);
    }

    internal static async Task Install(string current,Version version,byte[] signature,Stream remote,CancellationToken token
#if UPDATE_FIXTURE
        , bool failAfterInstall = false
#endif
    )
    {
        if (PublicKey==null || version<=typeof(Updates).Assembly.GetName().Version) throw new InvalidOperationException();
        string filename=Asset(version);
        string temp = current + "." + Guid.NewGuid().ToString("N") + ".pending.exe";
        try
        {
            await using (var file = new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await remote.ReadAsync(buffer,token)) != 0)
                {
                    if (file.Length + read > 350L*1024*1024) throw new InvalidDataException();
                    await file.WriteAsync(buffer.AsMemory(0,read),token);
                }
                file.Position = 0;
                var digest = await SHA256.HashDataAsync(file,token);
                if (!Verify(PublicKey,filename,digest,signature)) throw new CryptographicException();
                file.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            // Keep the verified bytes locked against writers during the health check.
            using (var locked = new FileStream(temp,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if (!Verify(PublicKey,filename,await SHA256.HashDataAsync(locked,token),signature))
                    throw new CryptographicException();
                await CheckPackage(temp,version,token);
            }
            token.ThrowIfCancellationRequested();
            var backup = current+".previous";
            // Windows can rename a mapped image, but ReplaceFile needs write access to it.
            using var verified = new FileStream(temp,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            if (!Verify(PublicKey,filename,await SHA256.HashDataAsync(verified,token),signature))
                throw new CryptographicException();
            File.Move(current,backup,true);
            bool installed=false;
            try
            {
                File.Move(temp,current);
                installed=true;
#if UPDATE_FIXTURE
                if (failAfterInstall) throw new InvalidDataException("Simulated post-install failure");
#endif
                await CheckPackage(current,version,CancellationToken.None);
            }
            catch
            {
                if (installed) File.Move(current,temp);
                File.Move(backup,current);
                throw;
            }
        }
        finally
        {
            for (int attempt=0;File.Exists(temp);attempt++)
            {
                try { File.Delete(temp); break; }
                catch (IOException) when (attempt<8) { await Task.Delay(150); }
            }
        }
    }

    static async Task CheckPackage(string path,Version version,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        using var child=Process.Start(new ProcessStartInfo(path,"--check-package "+version) {
            WorkingDirectory=Path.GetDirectoryName(path)!, UseShellExecute=false, CreateNoWindow=true
        }) ?? throw new IOException();
        try
        {
            await child.WaitForExitAsync(deadline.Token);
            if (child.ExitCode!=0) throw new InvalidDataException("Package self-check failed");
        }
        finally { if (!child.HasExited) child.Kill(true); }
    }
}
