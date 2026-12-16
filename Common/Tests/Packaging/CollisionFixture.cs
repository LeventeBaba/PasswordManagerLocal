using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PasswordManagerLocal.Common.Tests.Packaging;

internal sealed class CollisionFixture : IDisposable
{
    public CollisionFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "PmlCollisionTests", Guid.NewGuid().ToString("N"));
        Frontend = Path.Combine(Root, "frontend");
        Agent = Path.Combine(Root, "agent");
        Directory.CreateDirectory(Frontend);
        Directory.CreateDirectory(Agent);
    }

    public string Root { get; }
    public string Frontend { get; }
    public string Agent { get; }

    public void WriteFrontend(string relativePath, string content) => Write(Frontend, relativePath, content);


    public void WriteAgent(string relativePath, string content) => Write(Agent, relativePath, content);


    public void Dispose()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }


    private static void Write(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
