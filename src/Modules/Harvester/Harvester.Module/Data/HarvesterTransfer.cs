using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Harvester.Data;

/// <summary>Backup V2 adapter and restore target: the list and the output folder. Downloaded files are never included.</summary>
public static class HarvesterTransfer
{
    public const int PayloadVersion = 1;
    public const string TargetId = "harvester.list";

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create<HarvesterDocument>(HarvesterServices.ComponentId, PayloadVersion,
        _ => ValueTask.FromResult(new HarvesterServices(directory).Read().Portable()), HarvesterDocument.Validate);

    public static IRestoreTarget Restore(string directory) => new ListTarget(directory);

    private sealed class ListTarget(string directory) : DocumentRestoreTarget(HarvesterServices.ComponentId, HarvesterTransfer.TargetId, HarvesterServices.PathOf(directory))
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
        {
            if (input.PayloadVersion != PayloadVersion) throw new InvalidDataException("Nepodporovaná verze zálohy Harvesteru.");
            HarvesterDocument incoming;
            try { incoming = input.Payload.Deserialize<HarvesterDocument>(HarvesterDocument.Json) ?? throw new InvalidDataException("Záloha Harvesteru je prázdná."); }
            catch (JsonException error) { throw new InvalidDataException("Zálohu Harvesteru nelze přečíst.", error); }
            HarvesterDocument.Validate(incoming);
            var (revision, bytes) = ReadCurrent();
            var local = bytes is null ? HarvesterDocument.Empty : HarvesterDocument.Decode(bytes);
            string? output = UsableHere(incoming.OutputDirectory);
            // Merging keeps the local products and adds the missing ones.
            var next = mode == RestoreMode.Replace ? incoming.Portable() with { OutputDirectory = output } : local with
            {
                OutputDirectory = local.OutputDirectory ?? output,
                Products = [.. local.Products, .. incoming.Portable().Products.ExceptBy(local.Products.Select(product => product.Code), product => product.Code, StringComparer.OrdinalIgnoreCase)]
            };
            HarvesterDocument.Validate(next);
            return new(revision, next.Encode(), [new(Guid.Empty, RestoreChangeKind.Changed, $"Produkty Harvesteru: {local.Products.Count}", $"Produkty Harvesteru: {next.Products.Count}")], []);
        }

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => HarvesterDocument.Decode(candidate);

        /// <summary>A folder of another computer is dropped. A network folder is dropped without asking the network.</summary>
        private static string? UsableHere(string? path) => path is not null && !path.StartsWith(@"\\", StringComparison.Ordinal) && Directory.Exists(path) ? path : null;
    }
}
