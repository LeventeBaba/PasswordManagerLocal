namespace PasswordManagerLocal.Windows.Packaging.Analysis;

public sealed record StagedCollisionAnalysis(
    string SchemaVersion,
    IReadOnlyList<StagedCollision> Collisions,
    IReadOnlyList<string> CopyUsedAssemblies);
