namespace PasswordManagerLocal.Windows.Packaging.Merging;

public sealed class PackagingCollisionException : InvalidOperationException
{
    public PackagingCollisionException(string message) : base(message)
    {
    }
}
