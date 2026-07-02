namespace Bookaroo.Core.Localization;

/// <summary>Fixed UI/paper strings per language. Falls back to English for unknown languages.</summary>
public sealed record L
{
    public required string Abstract { get; init; }
    public required string Conclusions { get; init; }
    public required string Bibliography { get; init; }
    public required string LocalCopy { get; init; }
    public required string GeneratedOn { get; init; }
    public required string AccessedOn { get; init; }

    public static L For(string language) => language.ToLowerInvariant() switch
    {
        "it" => new L
        {
            Abstract = "Sommario",
            Conclusions = "Conclusioni",
            Bibliography = "Bibliografia",
            LocalCopy = "copia locale",
            GeneratedOn = "Generato il",
            AccessedOn = "consultato il",
        },
        _ => new L
        {
            Abstract = "Abstract",
            Conclusions = "Conclusions",
            Bibliography = "Bibliography",
            LocalCopy = "local copy",
            GeneratedOn = "Generated on",
            AccessedOn = "accessed on",
        },
    };
}
