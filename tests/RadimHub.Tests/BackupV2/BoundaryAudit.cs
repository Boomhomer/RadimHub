using System.Collections.Immutable;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

// SPB-V2-07B-INT-1: a static call-site audit of the Shell assembly. Every method body outside RadimHub.Shell.BackupV2 is
// decoded; none may refer to a type, method or field of that namespace or to a writing V2 engine entry. Being internal is
// not the boundary: this proves that no production path of the Shell (Program, ShellComposition, MainForm, Settings,
// scheduler) can reach the internal composition, so only the explicit test entry can create it.
internal static class BoundaryAudit
{
    internal const string Internal = "RadimHub.Shell.BackupV2";
    private static readonly string[] Writing =
    [
        "ExportV2InternalAsync", "ImportV2InternalAsync", "PreviewV2Async", "ApplyV2", "MigrateManaged", "CaptureManagedAsync", "DecideManagedAsync",
        "RetainManagedAsync", "PinManaged", "ConfigureManaged", "RunManagedAsync", "CheckManagedAsync", "RecoverCaptureAsync", "RecoverRemovalAsync", "TransferManagedAsync", "DecideExternalAsync", "RecordQualificationAsync", "RevokeQualification",
        "Qualify", "CreateSynthetic"
    ];
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields()
        .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(c => c.Value);

    internal sealed record Finding(string Method, string Target);

    // INT-5: the managed flow stays test-only until its gates (external NeedsDecision, persistent coverage, sidecar policy)
    // are met. Not even the internal composition or its pages may call a writing managed entry; reading is allowed.
    private static readonly string[] Managed =
    [
        "MigrateManaged", "ConfigureManaged", "CaptureManagedAsync", "DecideManagedAsync", "RetainManagedAsync", "PinManaged",
        "RunManagedAsync", "CheckManagedAsync", "RecoverCaptureAsync", "RecoverRemovalAsync", "TransferManagedAsync", "DecideExternalAsync", "RecordQualificationAsync", "RevokeQualification", "CreateSynthetic", "Qualify"
    ];

    /// <summary>
    /// SPB-V2-07B-FIN-1: the explicit allowlist of writing managed calls from inside the internal composition. Each entry names
    /// the normalized caller (outer type and source method; async state machines and lambdas belong to the method that
    /// declares them) and the exact target. Nothing is allowed by folder name, by being internal or by a marker. Empty until
    /// a FIN capability with its guard is wired; every addition is documented in BACKUP_FORMAT_V2_07B_FINAL.md.
    /// </summary>
    internal static readonly (string Caller, string Target)[] Allowed =
    [
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::MigrateManaged"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::RecoverCaptureAsync"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::RecoverRemovalAsync"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::ConfigureManaged"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::CaptureManagedAsync"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::RunManagedAsync"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::PinManaged"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::DecideManagedAsync"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::RevokeQualification"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::RetainManagedAsync"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::TransferManagedAsync"),
        (Internal + ".V2Session::ChangeManaged", "RadimHub.Backup.AutomaticBackups::DecideExternalAsync"),
        (Internal + ".V2Context::QualifyShellAsync", "RadimHub.Restore.QualificationWorkspace::CreateSynthetic"),
        (Internal + ".V2Context::QualifyShellAsync", "RadimHub.Restore.ManagedCoverage::Qualify"),
        (Internal + ".V2Context::QualifyShellAsync", "RadimHub.Backup.AutomaticBackups::RecordQualificationAsync"),
        // SPB-V2-ACTIVATE-RELEASE: the shared managed flow moved to V2Session (above); the production timer runs one cycle.
        (Internal + ".V2Live::CheckScheduledAsync", "RadimHub.Shell.ShellBackupScheduler::CheckManagedAsync")
    ];

    /// <summary>Maps a finding to the source method that declares it (see <see cref="Allowed"/>).</summary>
    internal static string Caller(Finding finding)
    {
        int split = finding.Method.IndexOf("::", StringComparison.Ordinal);
        string owner = finding.Method[..split], method = finding.Method[(split + 2)..];
        int nested = owner.IndexOf('/');
        if (nested < 0) return finding.Method;
        var declared = System.Text.RegularExpressions.Regex.Match(owner[(nested + 1)..] + "::" + method, "<([A-Za-z0-9_]+)>");
        return owner[..nested] + "::" + (declared.Success ? declared.Groups[1].Value : owner[(nested + 1)..] + "." + method);
    }

    /// <summary>
    /// Compares the writing managed calls in <paramref name="scope"/> with an allowlist in both directions: a call that is not
    /// listed is unexpected, and a listed entry without its call is stale (the list must describe the binary exactly).
    /// </summary>
    internal static (Finding[] Unexpected, (string Caller, string Target)[] Missing, int Found) CheckInternal(string assembly,
        string scope = Internal + ".", (string Caller, string Target)[]? allowed = null)
    {
        allowed ??= Allowed;
        var found = ScanInternal(assembly, scope);
        var unexpected = found.Where(f => !allowed.Contains((Caller(f), f.Target))).ToArray();
        var missing = allowed.Where(a => !found.Any(f => (Caller(f), f.Target) == a)).ToArray();
        return (unexpected, missing, found.Length);
    }

    /// <summary>Writing managed calls made from inside the internal namespace, before the allowlist is applied.</summary>
    internal static Finding[] ScanInternal(string assembly, string scope = Internal + ".")
    {
        using var stream = File.OpenRead(assembly);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        var names = new Names(md);
        var findings = new List<Finding>();
        foreach (var typeHandle in md.TypeDefinitions)
        {
            string owner = names.Outer(typeHandle);
            if (!owner.StartsWith(scope, StringComparison.Ordinal)) continue;
            foreach (var methodHandle in md.GetTypeDefinition(typeHandle).GetMethods())
            {
                var method = md.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0) continue;
                foreach (var token in Tokens(pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!))
                    if (names.Called(token) is { } called && Managed.Contains(called.Name))
                        findings.Add(new(owner + "::" + md.GetString(method.Name), called.Owner + "::" + called.Name));
            }
        }
        return [.. findings];
    }

    // Tolerated only while nothing in the Shell calls it. Empty since SPB-V2-ACTIVATE-RELEASE: the former dormant
    // ShellBackupScheduler::CheckManagedAsync now has a production caller and is listed in Production instead.
    private static readonly string[] Dormant = [];

    /// <summary>
    /// SPB-V2-ACTIVATE-RELEASE: the exact production entries outside the internal namespace (normalized caller as in
    /// <see cref="Allowed"/>, exact target). Only the production composition creates <c>V2Live</c>, hands its pages to Settings
    /// and its check to the timer; the scheduler's managed cycle is the one writing V2 call outside the namespace. Nothing is
    /// allowed by prefix; an entry without its call is stale (see <see cref="ProductionMissing"/>). Documented in
    /// BACKUP_FORMAT_V2_ACTIVATE_RELEASE.md.
    /// </summary>
    internal static readonly (string Caller, string Target)[] Production =
    [
        ("RadimHub.Shell.ShellComposition::CreateShell", Internal + ".V2Live::.ctor"),
        ("RadimHub.Shell.ShellComposition::CreateShell", Internal + ".V2Live::Pages"),
        ("RadimHub.Shell.ShellComposition::CreateShell", Internal + ".V2Live::ReadAutomaticStatus"),
        ("RadimHub.Shell.ShellComposition::CreateShell", Internal + ".V2Live::CheckScheduledAsync"),
        // MEM-02C: Memoir saves before a manual backup; SPB-V2-CLEANUP-00: an unsaved Calendar note is asked about.
        ("RadimHub.Shell.ShellComposition::CreateShell", Internal + ".V2Live::set_SaveMemoir"),
        ("RadimHub.Shell.ShellComposition::CreateShell", Internal + ".V2Session::set_CalendarDraft"),
        ("RadimHub.Shell.ShellBackupScheduler::CheckManagedAsync", "RadimHub.Backup.AutomaticBackups::CheckManagedAsync")
    ];

    /// <summary>Production entries listed in <see cref="Production"/> whose call is no longer in the assembly.</summary>
    internal static (string Caller, string Target)[] ProductionMissing(string assembly)
    {
        var found = Scan(assembly, raw: true).Findings.Select(f => (Caller(f), f.Target)).ToHashSet();
        return Production.Where(p => !found.Contains(p)).ToArray();
    }

    /// <summary>Returns every forbidden reference from outside the internal namespace, and how many internal types exist.</summary>
    internal static (Finding[] Findings, int InternalTypes, int Methods, string[] Dormant) Scan(string assembly, bool raw = false)
    {
        using var stream = File.OpenRead(assembly);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        var names = new Names(md);
        var findings = new List<Finding>();
        var callers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        int internalTypes = 0, methods = 0;
        foreach (var typeHandle in md.TypeDefinitions)
        {
            string owner = names.Outer(typeHandle);
            if (owner.StartsWith(Internal + ".", StringComparison.Ordinal)) { internalTypes++; continue; }
            var type = md.GetTypeDefinition(typeHandle);
            foreach (var methodHandle in type.GetMethods())
            {
                var method = md.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0) continue;
                methods++;
                string where = owner + "::" + md.GetString(method.Name);
                foreach (var token in Tokens(pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!))
                {
                    if (names.Forbidden(token) is { } target) findings.Add(new(where, target));
                    if (names.Callee(token) is { } callee)
                    {
                        if (!callers.TryGetValue(callee, out var list)) callers[callee] = list = [];
                        list.Add(where);
                    }
                }
            }
        }
        // A dormant method's own findings are tolerated only while no other method calls it; its own body and async state
        // machine and lambdas (compiler-generated members of the same type named <Name>) do not count as callers. Once
        // anything else calls it, its findings fail the audit again.
        static bool Own(string dormant, string method)
        {
            int split = dormant.IndexOf("::", StringComparison.Ordinal);
            string type = dormant[..split], name = "<" + dormant[(split + 2)..] + ">";
            return method == dormant || method.StartsWith(type + "/<", StringComparison.Ordinal) &&
                method[type.Length..].Contains(name, StringComparison.Ordinal);
        }
        var dormant = Dormant.Where(m => !callers.TryGetValue(m, out var list) || list.All(c => Own(m, c))).ToArray();
        var kept = findings.Where(f => !dormant.Any(m => Own(m, f.Method)) &&
            (raw || !Production.Contains((Caller(f), f.Target)))).ToArray();
        return (kept, internalTypes, methods, dormant);
    }

    private static IEnumerable<int> Tokens(byte[] il)
    {
        for (int i = 0; i < il.Length;)
        {
            short value = il[i] == 0xFE ? (short)(0xFE00 | il[i + 1]) : il[i];
            i += il[i] == 0xFE ? 2 : 1;
            var code = Codes[value];
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar: i += 1; break;
                case OperandType.InlineVar: i += 2; break;
                case OperandType.InlineI8 or OperandType.InlineR: i += 8; break;
                case OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(il, i); break;
                case OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType:
                    yield return BitConverter.ToInt32(il, i);
                    i += 4;
                    break;
                default: i += 4; break; // InlineI, InlineBrTarget, InlineSig, InlineString, ShortInlineR
            }
        }
    }

    private sealed class Names(MetadataReader md) : ISignatureTypeProvider<string, object?>
    {
        internal string Outer(TypeDefinitionHandle handle)
        {
            var type = md.GetTypeDefinition(handle);
            var declaring = type.GetDeclaringType();
            return declaring.IsNil ? md.GetString(type.Namespace) + "." + md.GetString(type.Name) : Outer(declaring) + "/" + md.GetString(type.Name);
        }

        private string Of(EntityHandle handle) => handle.Kind switch
        {
            HandleKind.TypeDefinition => Outer((TypeDefinitionHandle)handle),
            HandleKind.TypeReference => GetTypeFromReference(md, (TypeReferenceHandle)handle, 0),
            HandleKind.TypeSpecification => md.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(this, null),
            HandleKind.MethodDefinition => Outer(md.GetMethodDefinition((MethodDefinitionHandle)handle).GetDeclaringType()),
            HandleKind.FieldDefinition => Outer(md.GetFieldDefinition((FieldDefinitionHandle)handle).GetDeclaringType()),
            _ => ""
        };

        internal string? Callee(int token)
        {
            var handle = MetadataTokens.EntityHandle(token);
            if (handle.Kind == HandleKind.MethodSpecification)
                return Callee(MetadataTokens.GetToken(md.GetMethodSpecification((MethodSpecificationHandle)handle).Method));
            return handle.Kind == HandleKind.MethodDefinition
                ? Of(handle) + "::" + md.GetString(md.GetMethodDefinition((MethodDefinitionHandle)handle).Name) : null;
        }

        internal (string Owner, string Name)? Called(int token)
        {
            var handle = MetadataTokens.EntityHandle(token);
            switch (handle.Kind)
            {
                case HandleKind.MethodSpecification:
                    return Called(MetadataTokens.GetToken(md.GetMethodSpecification((MethodSpecificationHandle)handle).Method));
                case HandleKind.MemberReference:
                    var member = md.GetMemberReference((MemberReferenceHandle)handle);
                    return (Of(member.Parent), md.GetString(member.Name));
                case HandleKind.MethodDefinition:
                    return (Of(handle), md.GetString(md.GetMethodDefinition((MethodDefinitionHandle)handle).Name));
                default: return null;
            }
        }

        internal string? Forbidden(int token)
        {
            var handle = MetadataTokens.EntityHandle(token);
            string name = "", owner;
            switch (handle.Kind)
            {
                case HandleKind.MethodSpecification:
                    return Forbidden(MetadataTokens.GetToken(md.GetMethodSpecification((MethodSpecificationHandle)handle).Method));
                case HandleKind.MemberReference:
                    var member = md.GetMemberReference((MemberReferenceHandle)handle);
                    name = md.GetString(member.Name);
                    owner = Of(member.Parent);
                    break;
                case HandleKind.MethodDefinition:
                    name = md.GetString(md.GetMethodDefinition((MethodDefinitionHandle)handle).Name);
                    owner = Of(handle);
                    break;
                default:
                    owner = Of(handle);
                    break;
            }
            if (owner.Contains(Internal + ".", StringComparison.Ordinal)) return owner + "::" + name;
            return Writing.Contains(name) ? owner + "::" + name : null;
        }

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Outer(handle);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            string prefix = type.ResolutionScope.Kind == HandleKind.TypeReference
                ? GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0) + "/" : reader.GetString(type.Namespace) + ".";
            return prefix + reader.GetString(type.Name);
        }
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
            genericType + "<" + string.Join(",", typeArguments) + ">";
        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetPinnedType(string elementType) => elementType;
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetGenericMethodParameter(object? context, int index) => "!!" + index;
        public string GetGenericTypeParameter(object? context, int index) => "!" + index;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
        public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    }
}
