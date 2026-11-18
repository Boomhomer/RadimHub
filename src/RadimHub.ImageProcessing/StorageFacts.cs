namespace RadimHub.ImageProcessing;

internal enum StorageTransport { Local, Smb, OtherRemote }
internal enum StorageUse { ReadSource, PublishNew }
internal enum StorageCaseMode { Unknown, Insensitive, Sensitive }
internal readonly record struct StorageIdentity(string Domain, WindowsFileSafety.Identity File);

internal sealed record StorageFacts(string Path, bool Normalized, StorageTransport Transport,
    string Domain, string? FileSystem, StorageCaseMode CaseMode, uint Protocol, ushort Major, ushort Minor, ushort Revision, uint RemoteFlags)
{
    internal bool Remote => Transport != StorageTransport.Local;
    internal StorageIdentity Identity(Microsoft.Win32.SafeHandles.SafeFileHandle handle) => new(Domain, WindowsFileSafety.Id(handle));
    internal void Require(StorageUse use, RemoteLabScope? lab)
    {
        // No production remote profile has completed the required C4d qualification.
        // The scoped internal lab authorization cannot be enabled by public settings.
        if (Remote)
        {
            Validation.Require(Transport == StorageTransport.Smb && lab?.Allows(this, use) == true,
                ImageErrorCode.UnsupportedFeature, use == StorageUse.ReadSource
                    ? "Síťové dávkové čtení čeká na dokončení SMB kvalifikace identit a zámků; úložiště nebylo změněno."
                    : "Vytváření výsledků na tomto sdílení nemá dokončenou SMB kvalifikaci no-replace publikace.");
        }
        if (use == StorageUse.PublishNew)
        {
            Validation.Require(Normalized, ImageErrorCode.UnsupportedFeature, "Nelze bezpečně určit vyřešený cílový adresář.");
            Validation.Require(CaseMode == StorageCaseMode.Insensitive || Remote && lab?.CaseInsensitiveNamesChecked == true,
                ImageErrorCode.UnsupportedFeature, "Publikace vyžaduje ověřená case-insensitive pravidla cílového adresáře.");
            Validation.Require(Remote || FileSystem == "NTFS", ImageErrorCode.UnsupportedFeature,
                "Tento souborový systém nemá ověřenou publikaci nových výsledků; lze použít jiný podporovaný cíl.");
        }
    }
}

// Integration-lab scope, never a production allowlist inferred from a server name,
// filesystem label or protocol version. Real exported roots only; no global bypass.
internal sealed record RemoteLabScope(string Root, bool ReadLocksChecked, bool NoReplaceChecked, bool CaseInsensitiveNamesChecked)
{
    internal bool Allows(StorageFacts facts, StorageUse use) => ReadLocksChecked &&
        (string.Equals(facts.Path.TrimEnd('\\'), Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ||
         facts.Path.StartsWith(Root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) &&
        (use == StorageUse.ReadSource || NoReplaceChecked && CaseInsensitiveNamesChecked);
}
