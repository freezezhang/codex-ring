using System;
using System.Threading;

namespace CodexRing;

// Each online session owns its token. Completions from a previous session stay cancelled.
internal sealed class Connectivity : IDisposable
{
    CancellationTokenSource session = new();
    public bool Offline { get; private set; }
    public CancellationToken Token => session.Token;

    public bool SetOffline(bool offline)
    {
        if (Offline == offline) return false;
        Offline = offline;
        if (offline) session.Cancel();
        else
        {
            session.Dispose();
            session = new();
        }
        return true;
    }
    public void Dispose()
    {
        session.Cancel();
        session.Dispose();
    }
}
