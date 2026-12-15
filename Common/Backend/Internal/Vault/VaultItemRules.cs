using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Contracts.Exceptions;

namespace PasswordManagerLocal.Common.Backend.Internal.Vault;

internal static class VaultItemRules
{
    internal static void ValidateExportIds(IReadOnlyList<Guid> ids, int maxCount, string fieldName)
    {
        if (ids.Count == 0 || ids.Count > maxCount ||
            ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Count)
        {
            throw new InvalidInputException([fieldName]);
        }
    }


    internal static List<T> SelectForExport<T>(
        IReadOnlyList<Guid> ids,
        IReadOnlyList<T> items,
        Func<T, Guid> getId,
        Func<Guid, Exception> notFound) where T : IntegrityCheckableBase
    {
        var selected = new List<T>(ids.Count);
        foreach (var id in ids)
        {
            var item = items.FirstOrDefault(candidate => getId(candidate) == id)
                ?? throw notFound(id);
            item.VerifyIntegrity();
            selected.Add(item);
        }

        return selected;
    }


    internal static string NormalizeColorCode(string colorCode) => colorCode.Trim().ToUpperInvariant();
}
