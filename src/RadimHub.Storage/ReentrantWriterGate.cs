namespace RadimHub.Storage;

/// <summary>
/// Makes a non-reentrant writer gate, such as the shared restore gate, reentrant on the thread that holds it. The outermost
/// scope acquires the gate once; nested writers of the same thread join that lease instead of acquiring the gate again.
/// Stores that write together (for example settings, their profile library and a migration spanning both) must share one
/// instance. Another thread is refused while the gate is held, as the underlying gate would refuse it.
/// <para>
/// Ownership is bound to the acquiring thread. A lease must be released on that thread and must not be held across
/// <c>await</c> or handed to other threads: a continuation can resume elsewhere, where its nested writers would be refused
/// and its release would be rejected. Releasing from another thread throws <see cref="InvalidOperationException"/> and
/// leaves the lease and the gate held, so the owner can still release it; nothing is released on the wrong thread.
/// </para>
/// </summary>
public sealed class ReentrantWriterGate(Func<IDisposable> enter)
{
    private readonly Func<IDisposable> _enter = enter ?? throw new ArgumentNullException(nameof(enter));
    private readonly object _lock = new();
    private Thread? _owner;
    private int _depth;
    private IDisposable? _lease;

    /// <summary>True when the calling thread holds the gate.</summary>
    public bool IsHeld { get { lock (_lock) return _owner == Thread.CurrentThread; } }

    public IDisposable Enter()
    {
        lock (_lock)
        {
            if (_owner == Thread.CurrentThread)
            {
                _depth++;
                return new Lease(this, Thread.CurrentThread);
            }
            if (_owner is not null) throw new IOException("Zápis právě probíhá v jiném vlákně.");
        }
        IDisposable lease = _enter();
        lock (_lock)
        {
            if (_owner is not null)
            {
                lease.Dispose();
                throw new IOException("Zápis právě probíhá v jiném vlákně.");
            }
            _owner = Thread.CurrentThread;
            _depth = 1;
            _lease = lease;
        }
        return new Lease(this, Thread.CurrentThread);
    }

    private void Exit(Thread owner)
    {
        IDisposable? release = null;
        lock (_lock)
        {
            if (_owner != owner || owner != Thread.CurrentThread)
                throw new InvalidOperationException("Zápůjčku brány zápisů lze uvolnit jen ve vlákně, které ji získalo. Nedržte ji přes await.");
            if (--_depth > 0) return;
            release = _lease;
            _lease = null;
            _owner = null;
        }
        release?.Dispose();
    }

    private sealed class Lease(ReentrantWriterGate gate, Thread owner) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            try { gate.Exit(owner); }
            catch
            {
                Volatile.Write(ref _released, 0);
                throw;
            }
        }
    }
}
