using System;
using System.IO;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CodexRing;

static class Updates
{
    // Only a build-time trust anchor can authorize the next executable.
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

    internal static bool ShouldInstall(Release? release,bool automaticCheck,bool automaticInstall,bool trusted) =>
        automaticCheck && automaticInstall && trusted && release is { Signed:true };

    // The public key must survive the upgrade. Normalize PEM formatting before comparing.
    internal static string KeyId(string? key)
    {
        if (key==null) return "none";
        using var verifier=ECDsa.Create();
        verifier.ImportFromPem(key);
        return Convert.ToHexString(SHA256.HashData(verifier.ExportSubjectPublicKeyInfo()));
    }

    internal static bool AppFilename(string? path)
    {
        var name=Path.GetFileName(path);
        if (string.Equals(name,"CodexRing.exe",StringComparison.OrdinalIgnoreCase)) return true;
        if (name==null || !name.StartsWith("CodexRing-",StringComparison.OrdinalIgnoreCase)) return false;
        var parts=name.Split('-');
        return parts.Length==4 && Version.TryParse(parts[1],out var v) && v.Build>=0 && v.Revision<0 &&
            name.Equals(Asset(v),StringComparison.OrdinalIgnoreCase);
    }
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

    const string Releases="https://github.com/freezezhang/codex-ring/releases";

    // The API quota is shared by everyone behind the same public IP. GitHub also
    // publishes the latest stable tag as a redirect. Never follow an arbitrary URL.
    static async Task<Release?> LatestFromRedirect(HttpClient client,Version installed,CancellationToken token)
    {
        using var redirect=await client.GetAsync(Releases+"/latest",HttpCompletionOption.ResponseHeadersRead,token);
        const string prefix=Releases+"/tag/v";
        if (redirect.StatusCode!=HttpStatusCode.Found ||
            redirect.Headers.Location is not {IsAbsoluteUri:true} location ||
            !location.AbsoluteUri.StartsWith(prefix,StringComparison.Ordinal) ||
            !Version.TryParse(location.AbsoluteUri[prefix.Length..],out var version) ||
            version.Build<0 || version.Revision>=0 || location.AbsoluteUri!=prefix+version)
            throw new HttpRequestException("Invalid release tag");
        if (version<=installed) return null;

        async Task<bool> Exists(string asset)
        {
            using var request=new HttpRequestMessage(HttpMethod.Head,$"{Releases}/download/v{version}/{asset}");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
            if (response.StatusCode==HttpStatusCode.NotFound) return false;
            if (response.StatusCode==HttpStatusCode.Found &&
                response.Headers.Location is { IsAbsoluteUri:true, Scheme:"https", Host:"release-assets.githubusercontent.com" })
                return true;
            response.EnsureSuccessStatusCode();
            return true;
        }
        var name=Asset(version);
        return await Exists(name) ? new(version,await Exists(name+".sig")) : null;
    }

    internal static async Task<Release?> Latest(HttpClient client,Version installed,CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.github.com/repos/freezezhang/codex-ring/releases/latest");
        request.Headers.UserAgent.ParseAdd("CodexRing/" + installed);
        using var response = await client.SendAsync(request,token);
        if (response.StatusCode==HttpStatusCode.TooManyRequests ||
            response.StatusCode==HttpStatusCode.Forbidden &&
            response.Headers.TryGetValues("X-RateLimit-Remaining",out var remaining) && remaining.Contains("0"))
            return await LatestFromRedirect(client,installed,token);
        response.EnsureSuccessStatusCode();
        return Candidate(JsonNode.Parse(await response.Content.ReadAsStringAsync(token)),installed);
    }

    static readonly HttpClient downloads = new(new HttpClientHandler { AllowAutoRedirect = true,
        MaxAutomaticRedirections = 4 }) { Timeout = TimeSpan.FromMinutes(5) };

    internal static bool MachineInstall(string? path)
    {
        bool Matches(Environment.SpecialFolder folder)
        {
            var root = Environment.GetFolderPath(folder);
            return root.Length > 0 && string.Equals(path,Path.Combine(root,"CodexRing","CodexRing.exe"),
                StringComparison.OrdinalIgnoreCase);
        }
        // Older installations may still receive in-place updates before migration.
        return Matches(Environment.SpecialFolder.ProgramFiles) || Matches(Environment.SpecialFolder.ProgramFilesX86);
    }

    static bool Elevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    // The elevated process only accepts a version. Both the destination and the
    // release URL are fixed, and Install still verifies the embedded update key.
    internal static int StageMachineUpdate(string text)
    {
        if (!MachineInstall(Environment.ProcessPath) || !Elevated() ||
            !Version.TryParse(text,out var version) || version.Build < 0 || version.Revision >= 0 ||
            version.ToString()!=text || version<=typeof(Updates).Assembly.GetName().Version) return 2;
        try
        {
            Stage(version,CancellationToken.None).GetAwaiter().GetResult();
            return 0;
        }
        catch (CryptographicException) { return 12; }
        catch (InvalidDataException) { return 12; }
        catch (Exception) { return 13; }
    }

    public static async Task Stage(Version version, CancellationToken token, HttpClient? client=null)
    {
        if (PublicKey == null || Environment.ProcessPath is not {} current ||
            !AppFilename(current))
            throw new InvalidOperationException();
        if (MachineInstall(current) && !Elevated())
        {
            token.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(current,"--stage-machine-update "+version) {
                UseShellExecute=true, Verb="runas", WorkingDirectory=Path.GetDirectoryName(current)!
            };
            using var child = await Task.Run(()=>Process.Start(start),token) ?? throw new IOException();
            // Do not interrupt replacement or rollback after the user grants consent.
            await child.WaitForExitAsync();
            if (child.ExitCode==12) throw new CryptographicException();
            if (child.ExitCode!=0) throw new IOException("Update was not installed");
            return;
        }
        string filename = Asset(version);
        string address = $"{Releases}/download/v{version}/{filename}";
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        client ??= downloads;
        using var signatureStream=await client.GetStreamAsync(address+".sig",deadline.Token);
        using var verifier=ECDsa.Create();
        verifier.ImportFromPem(PublicKey);
        byte[] signature=new byte[2*((verifier.KeySize+7)/8)];
        await signatureStream.ReadExactlyAsync(signature,deadline.Token);
        if (await signatureStream.ReadAsync(new byte[1],deadline.Token)!=0) throw new CryptographicException();
        using var remote = await client.GetStreamAsync(address,deadline.Token);
        await Install(current,version,signature,remote,deadline.Token);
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
            token.ThrowIfCancellationRequested();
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
        using var child=Process.Start(new ProcessStartInfo(path,"--check-package "+version+" "+KeyId(PublicKey)) {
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
