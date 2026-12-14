namespace PasswordManagerLocal.Common.Backend.Persistence.Migrations;

internal sealed record PromotionIntent(int SourceVersion, int TargetVersion, string SourceDatabase, string TargetDatabase,
    string SourceConfiguration, string TargetConfiguration)
{
    public string Encode() => FormattableString.Invariant(
        $"PML-schema-intent-1\n{SourceVersion}\n{TargetVersion}\n{SourceDatabase}\n{TargetDatabase}\n{SourceConfiguration}\n{TargetConfiguration}");
}
