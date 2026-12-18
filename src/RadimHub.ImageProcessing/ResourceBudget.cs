using System.Globalization;
using System.Runtime.InteropServices;

namespace RadimHub.ImageProcessing;

/// <summary>Point-in-time snapshot of physical RAM and cache volume free space.</summary>
internal readonly record struct ResourceSnapshot(long TotalPhysicalBytes, long AvailablePhysicalBytes, long AvailableDiskBytes);

/// <summary>Probe for system RAM and cache volume disk space (mockable in tests without exhausting real host resources).</summary>
internal interface IResourceProbe
{
    ResourceSnapshot Sample(string cachePath);
}

internal sealed class SystemResourceProbe : IResourceProbe
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public ResourceSnapshot Sample(string cachePath)
    {
        long totalRam = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        long availRam = totalRam / 2;
        if (OperatingSystem.IsWindows())
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status))
            {
                totalRam = (long)Math.Min((ulong)long.MaxValue, status.TotalPhys);
                availRam = (long)Math.Min((ulong)long.MaxValue, status.AvailPhys);
            }
        }
        long availDisk = 8L * 1024 * 1024 * 1024;
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(cachePath));
            if (!string.IsNullOrEmpty(root))
                availDisk = new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return new(Math.Max(1, totalRam), Math.Max(0, availRam), Math.Max(0, availDisk));
    }
}

/// <summary>Estimated resource footprint of one native image operation.</summary>
internal readonly record struct OperationCost(long RamBytes, long MinRamBytes, long DiskBytes, bool IsLarge, string Label)
{
    internal const long LargePixelThreshold = 16_000_000;
    internal const long LargeInputBytesThreshold = 64L * 1024 * 1024;

    internal static OperationCost Lightweight(string label = "inspekce") =>
        new(32L * 1024 * 1024, 16L * 1024 * 1024, 8L * 1024 * 1024, IsLarge: false, label);

    /// <summary>
    /// Estimates peak RAM and temporary disk cache from image pixels (not compressed file bytes alone),
    /// accounting for Q8 RGBA pixel cache, intermediate transform buffers, and optional disk spill.
    /// </summary>
    internal static OperationCost ForImage(long totalPixels, long inputBytes, long nativeMemoryCeiling,
        bool hasOutputSpool, bool hasTargetSearch, string label = "konverze")
    {
        long safePixels = Math.Max(1, totalPixels);
        // Q8 RGBA (~4 B/px) × 3 (source + transform intermediate + encoder scratch) + 48 MiB baseline overhead.
        long workingRam = checked(safePixels * 12L + 48L * 1024 * 1024);
        long minRam = checked(Math.Min(workingRam, Math.Max(64L * 1024 * 1024, safePixels * 4L + 32L * 1024 * 1024)));
        long ramBytes = Math.Min(workingRam, Math.Max(minRam, nativeMemoryCeiling));

        long spillDisk = workingRam > nativeMemoryCeiling
            ? checked((workingRam - nativeMemoryCeiling) + safePixels * 4L)
            : 0;
        long spoolEstimate = hasOutputSpool
            ? Math.Clamp(Math.Max(inputBytes, safePixels), 8L * 1024 * 1024, 512L * 1024 * 1024) * (hasTargetSearch ? 2 : 1)
            : 0;
        long diskBytes = checked(spillDisk + spoolEstimate);
        bool isLarge = safePixels > LargePixelThreshold || inputBytes > LargeInputBytesThreshold || workingRam > nativeMemoryCeiling / 2;
        return new(ramBytes, minRam, diskBytes, isLarge, label);
    }
}

internal readonly record struct NativeCeilings(long MemoryBytes, long DiskBytes);

/// <summary>
/// Process-wide adaptive resource budget shared across all ImageProcessing consumers (Prism, Synapse/ImageDownloading, previews).
/// Serializes large operations while allowing small operations to run concurrently within conservative RAM and disk limits.
/// </summary>
internal sealed class ResourceBudget
{
    internal const long MinNativeMemoryBytes = 256L * 1024 * 1024;
    internal const long MaxNativeMemoryBytes = 4L * 1024 * 1024 * 1024;
    internal const long MinNativeDiskBytes = 256L * 1024 * 1024;
    internal const long MaxNativeDiskBytes = 8L * 1024 * 1024 * 1024;
    internal const long DefaultDiskReserveBytes = 2L * 1024 * 1024 * 1024;
    internal const long DefaultRamHeadroomBytes = 512L * 1024 * 1024;

    private sealed class Waiter(OperationCost cost)
    {
        internal OperationCost Cost { get; } = cost;
        internal TaskCompletionSource<Lease> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationTokenRegistration CancelReg { get; set; }
        internal bool Settled;
    }

    internal sealed class Lease : IDisposable
    {
        private ResourceBudget? _owner;
        private readonly OperationCost _cost;
        internal Lease(ResourceBudget owner, OperationCost cost) { _owner = owner; _cost = cost; }
        public void Dispose()
        {
            ResourceBudget? owner = Interlocked.Exchange(ref _owner, null);
            owner?.Release(_cost);
        }
    }

    private readonly object _sync = new();
    private readonly LinkedList<Waiter> _waiters = new();
    private readonly Func<string> _cachePath;
    private IResourceProbe _probe;
    private long _nativeMemoryCeiling;
    private long _nativeDiskCeiling;
    private int _maxSmallConcurrency;
    private int _activeCount;
    private bool _largeActive;
    private int _largeWaiters;
    private long _reservedRam;
    private long _reservedDisk;
    private int _peakActive;
    private long _peakReservedRam;
    private long _peakReservedDisk;

    internal ResourceBudget(Func<string> cachePath, IResourceProbe? probe = null, int? maxSmallConcurrency = null)
    {
        _cachePath = cachePath;
        _probe = probe ?? new SystemResourceProbe();
        _maxSmallConcurrency = maxSmallConcurrency ?? Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        var ceilings = ComputeNativeCeilings(_probe.Sample(SafeCachePath()));
        _nativeMemoryCeiling = ceilings.MemoryBytes;
        _nativeDiskCeiling = ceilings.DiskBytes;
    }

    internal long NativeMemoryCeiling => Volatile.Read(ref _nativeMemoryCeiling);
    internal long NativeDiskCeiling => Volatile.Read(ref _nativeDiskCeiling);
    internal int MaxSmallConcurrency => _maxSmallConcurrency;
    internal int ActiveCount { get { lock (_sync) return _activeCount; } }
    internal int PeakActive { get { lock (_sync) return _peakActive; } }
    internal long ReservedRam { get { lock (_sync) return _reservedRam; } }
    internal long ReservedDisk { get { lock (_sync) return _reservedDisk; } }
    internal long PeakReservedRam { get { lock (_sync) return _peakReservedRam; } }
    internal long PeakReservedDisk { get { lock (_sync) return _peakReservedDisk; } }

    internal void ResetStatsForTest()
    {
        lock (_sync) { _peakActive = _activeCount; _peakReservedRam = _reservedRam; _peakReservedDisk = _reservedDisk; }
    }

    internal NativeCeilings ConfigureFromHost()
    {
        var ceilings = ComputeNativeCeilings(_probe.Sample(SafeCachePath()));
        lock (_sync)
        {
            _nativeMemoryCeiling = ceilings.MemoryBytes;
            _nativeDiskCeiling = ceilings.DiskBytes;
        }
        return ceilings;
    }

    /// <summary>Replaces the probe for deterministic low-RAM / low-disk tests without exhausting real host resources.</summary>
    internal IDisposable OverrideProbeForTest(IResourceProbe probe, long? memoryCeiling = null, long? diskCeiling = null)
    {
        IResourceProbe previous;
        long prevMem, prevDisk;
        lock (_sync)
        {
            previous = _probe;
            prevMem = _nativeMemoryCeiling;
            prevDisk = _nativeDiskCeiling;
            _probe = probe;
            if (memoryCeiling.HasValue) _nativeMemoryCeiling = memoryCeiling.Value;
            if (diskCeiling.HasValue) _nativeDiskCeiling = diskCeiling.Value;
        }
        return new ProbeRestore(this, previous, prevMem, prevDisk);
    }

    private sealed class ProbeRestore(ResourceBudget budget, IResourceProbe prev, long mem, long disk) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) != 0) return;
            lock (budget._sync)
            {
                budget._probe = prev;
                budget._nativeMemoryCeiling = mem;
                budget._nativeDiskCeiling = disk;
            }
        }
    }

    internal static NativeCeilings ComputeNativeCeilings(ResourceSnapshot snapshot)
    {
        long ramReserve = Math.Max(2L * 1024 * 1024 * 1024, snapshot.TotalPhysicalBytes / 4);
        long maxByTotal = Math.Max(MinNativeMemoryBytes, snapshot.TotalPhysicalBytes - ramReserve);
        long maxByAvail = Math.Max(MinNativeMemoryBytes, snapshot.AvailablePhysicalBytes - DefaultRamHeadroomBytes);
        long memory = Math.Clamp(Math.Min(maxByTotal, maxByAvail), MinNativeMemoryBytes, MaxNativeMemoryBytes);
        long freeAfterReserve = Math.Max(0, snapshot.AvailableDiskBytes - DefaultDiskReserveBytes);
        long disk = Math.Clamp(freeAfterReserve, MinNativeDiskBytes, MaxNativeDiskBytes);
        return new(memory, disk);
    }

    internal ValueTask<Lease> AcquireAsync(OperationCost cost, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Waiter? waiter = null;
        lock (_sync)
        {
            var (ramBudget, diskBudget) = CurrentBudgetsLocked();
            EnsureCanEverFitLocked(cost, ramBudget, diskBudget);
            if (CanStartLocked(cost, ramBudget, diskBudget))
            {
                ReserveLocked(cost);
                return ValueTask.FromResult(new Lease(this, cost));
            }
            waiter = new Waiter(cost);
            var node = _waiters.AddLast(waiter);
            if (cost.IsLarge) _largeWaiters++;
            waiter.CancelReg = token.Register(() => CancelWaiter(node, token));
        }
        return new ValueTask<Lease>(waiter.Ready.Task);
    }

    private string SafeCachePath()
    {
        try { return _cachePath(); }
        catch { return Path.GetTempPath(); }
    }

    private (long RamBudget, long DiskBudget) CurrentBudgetsLocked()
    {
        ResourceSnapshot snap = _probe.Sample(SafeCachePath());
        // Available RAM + currently reserved by our own active operations represents total usable RAM pool.
        long liveRam = Math.Max(0, snap.AvailablePhysicalBytes - DefaultRamHeadroomBytes) + _reservedRam;
        long ramBudget = Math.Min(_nativeMemoryCeiling, liveRam);
        long liveDisk = Math.Max(0, snap.AvailableDiskBytes - DefaultDiskReserveBytes) + _reservedDisk;
        long diskBudget = Math.Min(_nativeDiskCeiling, liveDisk);
        return (ramBudget, diskBudget);
    }

    private static void EnsureCanEverFitLocked(OperationCost cost, long ramBudget, long diskBudget)
    {
        if (cost.MinRamBytes > ramBudget)
        {
            throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
                $"Nedostatek dostupné paměti RAM pro operaci ({cost.Label}): odhad minimálně {Validation.FormatBytes(cost.MinRamBytes)}, bezpečný rozpočet je {Validation.FormatBytes(Math.Max(0, ramBudget))}. Zavřete ostatní aplikace nebo obrázek předem zmenšete.");
        }
        if (cost.DiskBytes > diskBudget)
        {
            throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
                $"Nedostatek volného místa pro dočasnou diskovou cache ({cost.Label}): potřeba přibližně {Validation.FormatBytes(cost.DiskBytes)}, dostupný rozpočet při zachování 2 GiB rezervy je {Validation.FormatBytes(Math.Max(0, diskBudget))}. Uvolněte místo na disku dočasných souborů.");
        }
    }

    private bool CanStartLocked(OperationCost cost, long ramBudget, long diskBudget)
    {
        if (_largeActive) return false;
        if (cost.IsLarge) return _activeCount == 0;
        if (_largeWaiters > 0) return false;
        if (_activeCount >= _maxSmallConcurrency) return false;
        if (_activeCount > 0)
        {
            if (_reservedRam + cost.RamBytes > ramBudget) return false;
            if (_reservedDisk + cost.DiskBytes > diskBudget) return false;
        }
        return true;
    }

    private void ReserveLocked(OperationCost cost)
    {
        _activeCount++;
        if (cost.IsLarge) _largeActive = true;
        _reservedRam += cost.RamBytes;
        _reservedDisk += cost.DiskBytes;
        if (_activeCount > _peakActive) _peakActive = _activeCount;
        if (_reservedRam > _peakReservedRam) _peakReservedRam = _reservedRam;
        if (_reservedDisk > _peakReservedDisk) _peakReservedDisk = _reservedDisk;
    }

    private void Release(OperationCost cost)
    {
        List<(Waiter Waiter, Lease? Lease, Exception? Error)>? wake = null;
        lock (_sync)
        {
            _activeCount = Math.Max(0, _activeCount - 1);
            if (cost.IsLarge) _largeActive = false;
            _reservedRam = Math.Max(0, _reservedRam - cost.RamBytes);
            _reservedDisk = Math.Max(0, _reservedDisk - cost.DiskBytes);
            wake = PumpWaitersLocked();
        }
        DispatchWake(wake);
    }

    private void CancelWaiter(LinkedListNode<Waiter> node, CancellationToken token)
    {
        Waiter waiter = node.Value;
        List<(Waiter Waiter, Lease? Lease, Exception? Error)>? wake = null;
        bool canceledNow = false;
        lock (_sync)
        {
            if (!waiter.Settled)
            {
                waiter.Settled = true;
                canceledNow = true;
                if (waiter.Cost.IsLarge) _largeWaiters = Math.Max(0, _largeWaiters - 1);
                if (node.List == _waiters) _waiters.Remove(node);
                wake = PumpWaitersLocked();
            }
        }
        if (canceledNow)
        {
            waiter.CancelReg.Dispose();
            waiter.Ready.TrySetCanceled(token);
        }
        DispatchWake(wake);
    }

    private List<(Waiter Waiter, Lease? Lease, Exception? Error)>? PumpWaitersLocked()
    {
        if (_waiters.Count == 0) return null;
        var (ramBudget, diskBudget) = CurrentBudgetsLocked();
        List<(Waiter Waiter, Lease? Lease, Exception? Error)>? wake = null;
        var node = _waiters.First;
        while (node is not null)
        {
            var next = node.Next;
            Waiter w = node.Value;
            if (w.Settled) { _waiters.Remove(node); node = next; continue; }
            try
            {
                EnsureCanEverFitLocked(w.Cost, ramBudget, diskBudget);
            }
            catch (ProcessingFailure failure)
            {
                w.Settled = true;
                if (w.Cost.IsLarge) _largeWaiters = Math.Max(0, _largeWaiters - 1);
                _waiters.Remove(node);
                (wake ??= []).Add((w, null, failure));
                node = next;
                continue;
            }
            if (CanStartLocked(w.Cost, ramBudget, diskBudget))
            {
                w.Settled = true;
                if (w.Cost.IsLarge) _largeWaiters = Math.Max(0, _largeWaiters - 1);
                _waiters.Remove(node);
                ReserveLocked(w.Cost);
                (wake ??= []).Add((w, new Lease(this, w.Cost), null));
                if (_largeActive) break;
            }
            else if (w.Cost.IsLarge)
            {
                // Preserve FIFO priority for waiting large operations so small ones don't starve them.
                break;
            }
            node = next;
        }
        return wake;
    }

    private static void DispatchWake(List<(Waiter Waiter, Lease? Lease, Exception? Error)>? wake)
    {
        if (wake is null) return;
        foreach (var (waiter, lease, error) in wake)
        {
            waiter.CancelReg.Dispose();
            if (error is not null) waiter.Ready.TrySetException(error);
            else if (lease is not null && !waiter.Ready.TrySetResult(lease)) lease.Dispose();
        }
    }
}
