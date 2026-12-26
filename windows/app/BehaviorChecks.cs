using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CodexRing;

// Exercises the production dispatcher and controls with a fixed clock and no live I/O.
sealed partial class RingWindow
{
    static void Check(bool success,string name)
    {
        if (!success) throw new InvalidOperationException(name);
    }

    async Task CheckQueries()
    {
        var saved = data;
        testTime = Now;
        last = default;
        async Task Fails(Exception error,string key)
        {
            var previous = last;
            testFetch = _ => Task.FromException<Snapshot>(error);
            await Refresh();
            Check(last == previous && State == L(key) && Live.Length == 0,"F04 "+key);
        }
        await Fails(new FileNotFoundException(),"status.missingCLI");
        testFetch = _ => Task.FromResult(saved);
        await Refresh();
        Check(last == Now,"F04 success");
        testTime = Now.AddSeconds(5);
        await Fails(new UnauthorizedAccessException(),"signedOut");
        await Fails(new IOException(),"status.connection");
        await Fails(new InvalidDataException(),"status.protocolError");
        await Fails(new OperationCanceledException(),"status.timeout");
        testFetch = _ => Task.FromResult(Snapshot.Empty);
        await Refresh();
        Check(State == L("status.noData"),"F04 empty");
        testFetch = _ => Task.FromResult(new Snapshot(new(){["codex"]=[new(300,77,Now)]},"","",0,[]));
        await Refresh();
        Check(State == L("status.expired"),"F04 expiry");
        testFetch = _ => Task.FromResult(saved);
        await Refresh();
        int requests = 0;
        CancellationToken captured = default;
        var held = new TaskCompletionSource<Snapshot>();
        testFetch = token => { requests++; captured=token; return held.Task; };
        var pending = Refresh();
        ManualRefresh();
        ManualRefresh();
        Check(requests == 1,"F07 concurrent refresh");
        SetDebug(true);
        held.SetResult(Snapshot.Empty);
        await pending;
        Check(captured.IsCancellationRequested && data == saved && State == L("status.debug") &&
            data.Cards.Length == 2,"D02 debug isolation");
        testFetch = _ => { requests++; return Task.FromResult(saved); };
        SetDebug(false);
        Check(!debug && requests == 2 && Live.Length == 2,"D02 resume");
        testFetch = null;
        testTime = null;
        Apply();
    }
}
