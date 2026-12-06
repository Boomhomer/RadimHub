using System.Security.Cryptography;
using System.Text;
using global::Rozcestnik;

namespace RadimHub.Modules.Rozcestnik;

/// <summary>Data file and instance mutex of one Rozcestník store. Production uses the original location and mutex.</summary>
internal sealed record RozcestnikLocation(string FilePath, string MutexName)
{
    public static RozcestnikLocation Of(string? dataFile)
    {
        string path = Path.GetFullPath(dataFile ?? AppPaths.LinksFilePath);
        return new(path, dataFile is null ? AppInstance.MutexName :
            @"Local\RadimHub.Rozcestnik.Test-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()))));
    }
}

/// <summary>
/// Coordinates restore with the instance mutex. An open module of this process holds the mutex on its UI thread
/// for the whole session; restore may then proceed only while that module is frozen. Without an in-process holder
/// the restore operation owns the mutex on its own thread for the duration of one mutating call and refuses,
/// without waiting, a mutex held by a separate process.
/// </summary>
internal static class RozcestnikLease
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, Session> Sessions = new(StringComparer.Ordinal);

    private sealed class Session { public bool Frozen; }

    public static void Open(string mutexName)
    {
        lock (Sync) Sessions[mutexName] = new();
    }

    public static void Close(string mutexName)
    {
        lock (Sync) Sessions.Remove(mutexName);
    }

    public static void Freeze(string mutexName, bool frozen)
    {
        lock (Sync) if (Sessions.TryGetValue(mutexName, out var session)) session.Frozen = frozen;
    }

    /// <summary>Refuses an unfrozen in-process session or a mutex owned elsewhere. Never waits.</summary>
    public static IDisposable Acquire(string mutexName)
    {
        lock (Sync)
        {
            if (Sessions.TryGetValue(mutexName, out var session))
                return session.Frozen ? Nothing.Instance :
                    throw new IOException("Pathfinder je otevřený a nebyl pro obnovu zmrazen. Obnova ho nezmění.");
            var mutex = new Mutex(false, mutexName);
            try
            {
                bool owned;
                try { owned = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { owned = true; } // The previous holder ended; ownership passed here.
                if (!owned) throw new IOException("Datový soubor Pathfinderu používá jiný proces. Obnova ho nezmění.");
                return new Owned(mutex);
            }
            catch
            {
                mutex.Dispose();
                throw;
            }
        }
    }

    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing Instance = new();
        public void Dispose() { }
    }

    private sealed class Owned(Mutex mutex) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            try { mutex.ReleaseMutex(); }
            finally { mutex.Dispose(); }
        }
    }
}
