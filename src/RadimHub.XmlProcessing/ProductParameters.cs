namespace RadimHub.XmlProcessing;

/// <summary>A profile-local binding in the shared product parameter collection.</summary>
public sealed record ProductParameter(MappingField Binding, string Unit = "", bool SkipEmpty = true, string ComparisonKey = "");

/// <summary>Values of one named parameter in a specific record.</summary>
public sealed record ProductParameterValue(Guid Id, string Name, string Path, Interpretation Type, string Unit,
    string[] Original, string[] Interpreted, string[] Issues, bool SkipEmpty, UnitProvenance[]? UnitValues,
    string ComparisonKey, UnitTarget? PhysicalTarget)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IndexedOmission[]? Omissions { get; init; }
}

public static class ProductParameterLimits
{
    public const int Definitions = 64;
    public const int ValuesPerParameter = 8;
    public const int ValueCharacters = 4096;
    public const int NameCharacters = 128;
    public const int UnitCharacters = 32;
    public const string Category = "parameter";

    public static bool IsCollection(MappingField field) => field.Parameters != null;

    internal static void Validate(MappingField owner, ProductParameter[] parameters)
    {
        MappingRules.Require(owner is { Category: Category, Type: Interpretation.Text, Selector: ".", Required: false,
                Normalization: null, Policy: Multiplicity.All } && (owner.Transforms?.Length ?? 0) == 0 &&
            parameters.Length is > 0 and <= Definitions &&
            parameters.All(p => p is { Binding: { Parameters: null, Category: null, Required: false },
                Unit.Length: <= UnitCharacters, ComparisonKey.Length: <= 64 } &&
                p.ComparisonKey==p.ComparisonKey.Trim() &&
                p.Binding.Name is { Length: > 0 and <= NameCharacters } && p.Binding.Name.Trim().Length != 0 &&
                p.Binding.CountLimit <= ValuesPerParameter && p.Binding.ValueLimit <= ValueCharacters &&
                (p.Binding.Normalization == null || p.Unit == PhysicalUnits.Find(p.Binding.Normalization.Target.UnitId)?.Symbol)),
            "ProductParameterLimits");
        var keys=parameters.Select(p=>p.ComparisonKey).Where(k=>k.Length>0).ToArray();
        MappingRules.Require(keys.Distinct(StringComparer.Ordinal).Count()==keys.Length,"ProductParameterComparisonKey");
    }

    public static ProductParameterValue Describe(ProductParameter definition, string path, FieldValues values) =>
        new(definition.Binding.FieldId, definition.Binding.Name, path, definition.Binding.Type, definition.Unit,
            values.Original, values.Interpreted, DiagnosticIssues(definition,values), definition.SkipEmpty, values.UnitValues,
            definition.ComparisonKey,definition.Binding.Normalization?.Target);

    public static string[] DiagnosticIssues(ProductParameter definition,FieldValues values) =>
        definition.Unit.Length>0 && definition.Binding.Normalization==null && values.Interpreted.Any(v=>!string.IsNullOrWhiteSpace(v))
            ? [..values.Issues,"ParameterUnitUnverified"] : values.Issues;
}
