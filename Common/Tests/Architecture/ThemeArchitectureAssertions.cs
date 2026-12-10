using System.Xml.Linq;

namespace PasswordManagerLocal.Common.Tests.Architecture;

internal static class ThemeArchitectureAssertions
{
    internal static bool HasSetter(XElement style, XNamespace avalonia, string property, string value) =>
        style.Elements(avalonia + "Setter").Any(setter =>
            (string?)setter.Attribute("Property") == property &&
            (string?)setter.Attribute("Value") == value);
}
