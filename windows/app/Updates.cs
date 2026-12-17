using System;
using System.IO;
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

    static readonly HttpClient downloads = new(new HttpClientHandler { AllowAutoRedirect = true,
        MaxAutomaticRedirections = 4 }) { Timeout = TimeSpan.FromMinutes(5) };

    public static async Task Stage(Version version, CancellationToken token)
    {
        if (PublicKey == null || Environment.ProcessPath is not {} current ||
            !Path.GetFileName(current).Equals("CodexRing.exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException();
        string filename = $"CodexRing-{version}-Windows-x64.exe";
        string address = $"https://github.com/freezezhang/codex-ring/releases/download/v{version}/{filename}";
        byte[] signature = await downloads.GetByteArrayAsync(address+".sig",token);
        string temp = current + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            using var remote = await downloads.GetStreamAsync(address,token);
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
            // The running image remains mapped. Windows uses the replacement on the next launch.
            File.Replace(temp,current,current+".previous");
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
