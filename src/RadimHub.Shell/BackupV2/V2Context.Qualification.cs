using System.Runtime.Versioning;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Restore;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Shell.BackupV2;

[SupportedOSPlatform("windows")]
internal sealed partial class V2Context
{
    internal static string QualificationEnvironment => Hash(Encode(new
    {
        Protocol = RestoreProof.Replace, ShellTransfer.PayloadVersion,
        Modules = new[] { typeof(V2Context), typeof(ShellTransfer), typeof(HubPaths), typeof(RestoreCoordinator),
            typeof(AutomaticBackups), typeof(RadimHub.Storage.DocumentFile) }.Select(t => t.Module.ModuleVersionId).ToArray(),
        OS = Environment.OSVersion.VersionString, Runtime = Environment.Version.ToString(), Environment.Is64BitProcess
    }));

    internal async Task<(ManagedIndex Index, bool Residue)> QualifyShellAsync(long revision, Guid id,
        CancellationToken token, Action<ManagedPoint>? checkpoint = null)
    {
        Check();
        if (SampleEvidence) throw new InvalidDataException();
        token.ThrowIfCancellationRequested();
        var owner = new AutomaticBackups(Engine, Managed) { Checkpoint = checkpoint };
        var state = owner.InspectManaged(ProfileId);
        var item = state.Backups.Single(b => b.Id == id);
        if (state.Revision != revision || state.Capture != null || state.Deleting != null || !item.Complete ||
            item.HistoricalRevision != null || item.Sequence == null || item.CapturedUtc == null ||
            item.Payloads is not [{ Id: BackupComponentIds.Shell, Version: ShellTransfer.PayloadVersion }] ||
            !state.Plans.Any(p => p.Policy.Id == item.Plan && p.Policy.Scope == item.Scope))
            throw new InvalidDataException("Kvalifikace vyžaduje úplnou zálohu samotného Shellu.");
        using var stable = await owner.OpenManagedAsync(ProfileId, id, token).ConfigureAwait(false);
        using var ws = QualificationWorkspace.CreateSynthetic(owner, ProfileId, new RestoreGate(Recovery), Grant.Parent,
            Source, Target, Stage, Archives);
        var paths = new HubPaths(ws.Targets);
        RestoreGate.EnsurePrivateRoot(paths.ShellDirectory, exclusive: true);
        var registry = new ComponentRegistry([new ShellComponentProvider(paths)]);
        var gate = new RestoreGate(ws.Recovery);
        var planner = new RestorePlanner(new BackupEngine(registry.Backups), registry.Targets);
        var coordinator = new RestoreCoordinator(gate, planner);
        ManagedIndex saved;
        await using (var preview = await planner.PreviewV2Async(Path.Combine(Managed, item.Name), ws.Staging, ws.Recovery,
            [BackupComponentIds.Shell], RestoreMode.Replace, token: token).ConfigureAwait(false))
        {
            var steps = preview.LegacyProjection.Steps;
            if (steps.Length != 2 || preview.Disk.Count != 0 || preview.UnknownCapacity.Count != 0 ||
                !steps.Any(s => s.Target is ShellSettingsTarget) || !steps.Any(s => s.Target is ShellScheduleTarget))
                throw new InvalidDataException();
            new ManagedCoverage().Qualify(coordinator, preview, ws, token);
            RestoreGate.RequireNoPendingRecovery(ws.Recovery);
            var results = new List<string>();
            foreach (var step in steps.OrderBy(s => s.TargetId, StringComparer.Ordinal))
            {
                var document = (DocumentRestoreTarget)step.Target;
                using var file = BackupContentReader.OpenStableFile(document.FilePath);
                var actual = document.ReadRevision();
                if (actual != document.ExpectedRevision(step.Preview.Candidate, preview.Operation) || !actual.Exists)
                    throw new InvalidDataException("Výsledek obnovy se liší od potvrzeného dokumentu.");
                results.Add(Hash(Encode(new { step.TargetId, actual })));
            }
            var restored = ShellTransfer.Capture(paths);
            _ = ShellTransfer.ToSettings(restored);
            _ = ShellTransfer.ToSchedule(restored, null);
            Check();
            saved = await owner.RecordQualificationAsync(ProfileId, revision, id, preview.Operation,
                RestoreProof.Bind(item), QualificationEnvironment, Hash(Encode(new { results, restored })), token).ConfigureAwait(false);
        }
        ws.Dispose();
        return (saved, ws.Residue);
    }
}
