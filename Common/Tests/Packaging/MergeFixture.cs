using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.Packaging.Merging;

namespace PasswordManagerLocal.Common.Tests.Packaging;

internal sealed class MergeFixture : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "PmlPackageTests", Guid.NewGuid().ToString("N"));

    public MergeFixture()
    {
        Frontend = Path.Combine(_root, "frontend");
        Agent = Path.Combine(_root, "agent");
        Output = Path.Combine(_root, "output");
        Directory.CreateDirectory(Frontend);
        Directory.CreateDirectory(Agent);
    }

    public string Frontend { get; }
    public string Agent { get; }
    public string Output { get; }

    public void WriteFrontend(string relativePath, string content) => Write(Frontend, relativePath, content);


    public void WriteAgent(string relativePath, string content) => Write(Agent, relativePath, content);


    public MergeResult Merge() => new DeterministicDirectoryMerger().Merge(Frontend, Agent, Output);


    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }


    private static void Write(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
