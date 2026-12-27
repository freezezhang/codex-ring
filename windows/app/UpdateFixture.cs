#if UPDATE_FIXTURE
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace CodexRing;

sealed partial class RingWindow
{
    // Only built by isolated upgrade tests. No external requests, user settings or account reads.
    sealed class LocalRelease(Version version) : HttpMessageHandler
    {
        public int Downloads;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            var asset=Updates.Asset(version);
            string url=request.RequestUri!.AbsoluteUri;
            string exe=$"https://github.com/freezezhang/codex-ring/releases/download/v{version}/{asset}";
            HttpContent content;
            if (url=="https://api.github.com/repos/freezezhang/codex-ring/releases/latest")
                content=new StringContent($$"""{"tag_name":"v{{version}}","assets":[{"name":"{{asset}}"},{"name":"{{asset}}.sig"}]}""");
            else if (url==exe || url==exe+".sig")
            {
                Downloads++;
                content=new StreamContent(File.OpenRead(Path.Combine(AppContext.BaseDirectory,asset+url[exe.Length..])));
            }
            else throw new InvalidOperationException();
            return Task.FromResult(new HttpResponseMessage { Content=content });
        }
    }

    static int ExerciseAutomaticUpdate(Version desired)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        var window=new RingWindow(true);
        var source=new LocalRelease(desired);
        using var client=new HttpClient(source);
        async void Run()
        {
            window.p.Updates=true;
            window.p.Install=false;
            await window.CheckUpdates(fixture:client);
            if (source.Downloads!=0 || window.offered?.Version!=desired) { app.Shutdown(16); return; }
            window.UpdatePreference(false,true);
            await window.CheckUpdates(fixture:client);
            app.Shutdown(source.Downloads==2 && window.staged==desired &&
                window.UpdateActionLabel==window.L("restartUpdate") ? 0 : 17);
        }
        app.Dispatcher.BeginInvoke((Action)Run);
        return app.Run();
    }
}
#endif
