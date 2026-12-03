using System.Security.Cryptography;
using System.Text;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Kinds of items in the XML restore graph. The order is the deterministic planning order:
/// definitions come before the items that refer to them.
/// </summary>
internal enum XmlItemKind
{
    Category, SchemaGroup, Field, Group, Feed, Source, Profile, LocalBinding, Revision, Policy,
    Workspace, EnrichmentPreset, ExportProfile, ImageProfile
}

/// <summary>
/// Domain identity of one restore item. <see cref="Id"/> is the stored stable ID; owner-scoped kinds
/// (local bindings of a mapping profile, the policy of a feed) carry their owner, and categories carry
/// their text key, which stays the real identity. Record equality compares the key ordinally, which is
/// the SQLite BINARY collation of <c>SemanticCategories.key</c>.
/// </summary>
internal sealed record XmlIdentity(XmlItemKind Kind, Guid Id, Guid? Owner = null, string? Key = null)
{
    internal const string CatalogTarget = "xmlfeedexplorer.catalog";
    internal const string WorkspaceTarget = "xmlfeedexplorer.workspace";

    internal static XmlIdentity Category(string key) => new(XmlItemKind.Category, XmlIdentityIds.Derive(XmlItemKind.Category, null, key), Key: key);
    internal static XmlIdentity LocalBinding(Guid profile, Guid field) => new(XmlItemKind.LocalBinding, field, profile);
    internal static XmlIdentity Policy(Guid feed) => new(XmlItemKind.Policy, feed, feed);
    internal static XmlIdentity Workspace { get; } = new(XmlItemKind.Workspace, XmlIdentityIds.Derive(XmlItemKind.Workspace, null, "workspace"));

    /// <summary>Restore target that owns this item.</summary>
    internal string TargetId => Kind >= XmlItemKind.Workspace ? WorkspaceTarget : CatalogTarget;

    /// <summary>
    /// The GUID used in <c>ConflictKey</c> and <c>RestoreChange</c>. Plain kinds use their stored ID.
    /// Owner-scoped kinds derive one from kind, owner and ID, because the bare GUID of a local binding is
    /// not unique across profiles. Derived IDs live in a separate namespace (UUID version 8).
    /// </summary>
    internal Guid ConflictId => Kind switch
    {
        XmlItemKind.LocalBinding or XmlItemKind.Policy => XmlIdentityIds.Derive(Kind, Owner, Id.ToString("D")),
        _ => Id
    };

    public override string ToString() => Kind switch
    {
        XmlItemKind.Category => $"{Kind}:{Key}",
        XmlItemKind.LocalBinding => $"{Kind}:{Owner:D}/{Id:D}",
        _ => $"{Kind}:{Id:D}"
    };
}

/// <summary>
/// Deterministic IDs for identities without their own GUID. The value depends only on a fixed
/// namespace label, the kind name, the owner and the UTF-8 key. It does not depend on the process,
/// the platform, the culture or the order of items. The result is an RFC 9562 version 8 UUID, so it
/// never equals a stored version 4 GUID, and graphs still check every derived value for collisions.
/// </summary>
internal static class XmlIdentityIds
{
    private const string Namespace = "radimhub.xmlfeedexplorer.restore-identity/v1";

    internal static Guid Derive(XmlItemKind kind, Guid? owner, string key)
    {
        string text = string.Join('\0', Namespace, kind.ToString(), owner?.ToString("D") ?? "", key);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(text), hash);
        // Big-endian layout: byte 6 holds the version nibble, byte 8 the variant bits.
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }

    internal static bool IsDerived(Guid id) => id.Version == 8 && (id.Variant & 0b1100) == 0b1000;
}

/// <summary>Comparison rule of a uniqueness constraint, matching the store that enforces it.</summary>
internal enum XmlCollation
{
    /// <summary>Exact match, SQLite BINARY.</summary>
    Ordinal,
    /// <summary>SQLite NOCASE: folds only ASCII letters.</summary>
    AsciiNoCase,
    /// <summary>.NET <see cref="StringComparer.OrdinalIgnoreCase"/>, used by workspace libraries.</summary>
    OrdinalIgnoreCase
}

/// <summary>
/// One uniqueness constraint value. <see cref="Constraint"/> names the constraint; a per-parent
/// constraint is scoped by the item's parent as it is after remapping. The value is compared by the
/// collation of that constraint only, never by a global normalization. <see cref="Member"/> names the
/// content property holding the value, which a copy may change.
/// </summary>
internal sealed record XmlUniqueKey(string Constraint, string Value, XmlCollation Collation, bool PerParent = false,
    string? Member = null)
{
    internal string Scope(XmlIdentity? parent) => PerParent ? $"{Constraint}/{parent}" : Constraint;

    internal string Normalized => Collation switch
    {
        XmlCollation.Ordinal => Value,
        XmlCollation.AsciiNoCase => string.Create(Value.Length, Value, static (span, value) =>
        {
            for (int i = 0; i < value.Length; i++)
                span[i] = value[i] is >= 'A' and <= 'Z' ? (char)(value[i] + 32) : value[i];
        }),
        _ => Value.ToUpperInvariant()
    };
}
