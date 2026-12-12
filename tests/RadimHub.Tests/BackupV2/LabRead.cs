using RadimHub.Restore;
using RadimHub.Backup;

internal sealed record Observation<T>(DateTimeOffset At, T? Value) where T : class;

internal sealed partial class LabProfile
{
    internal sealed class Reader
    {
        private readonly LabProfile _owner;
        internal Reader(LabProfile owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        private Observation<T> Observe<T>(Func<T> read) where T : class
        {
            var time = DateTimeOffset.UtcNow;
            try
            {
                _owner.InspectTree(false);
                if (!File.Exists(Path.Combine(_owner.Recovery, "restore.lock"))) return new(time, null);
                return new(time, read());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                or InvalidOperationException or ArgumentException or OverflowException or System.Text.Json.JsonException)
            { return new(time, null); }
        }

        private AutomaticBackups Evidence => new(_owner.Engine, _owner.Samples);
        internal Observation<ManagedIndex> Index() => Observe(() => Evidence.InspectManaged(_owner.SampleId));
        internal Observation<ManagedFootprint> Space() => Observe(() => Evidence.DescribeManaged(_owner.SampleId));
        internal Observation<RecoveryReport> Journal() => Observe(_owner.Coordinator.Diagnose);
        internal Observation<RecoveryArtifactKind[]> Inventory() => Observe(() =>
            RecoveryArtifacts.Inspect(new RestoreGate(_owner.Recovery)).Select(a => a.Kind).ToArray());
    }
}
