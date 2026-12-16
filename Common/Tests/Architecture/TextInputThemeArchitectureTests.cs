using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Xml.Linq;
using static PasswordManagerLocal.Common.Tests.Architecture.ThemeArchitectureAssertions;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class TextInputThemeArchitectureTests
{
    private static void AssertPasswordInputContracts(string viewRoot, XNamespace avalonia, XElement[] textBoxes)
    {
        (string View, string TextBinding)[] passwordFields =
        [
            ("Auth/LoginView.axaml", "{Binding Password}"),
            ("Auth/RegistrationView.axaml", "{Binding Password}"),
            ("Auth/RegistrationView.axaml", "{Binding ConfirmPassword}"),
            ("Pages/Passwords/PasswordEditorView.axaml", "{Binding EditorPassword, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}"),
            ("Pages/Profile/DeviceDisconnectView.axaml", "{Binding DisconnectDevicePassword}"),
            ("Pages/Profile/DeviceHistoryRecoveryDialogView.axaml", "{Binding HistoryRecoveryPassword}"),
            ("Pages/Profile/ProfileDeleteAccountView.axaml", "{Binding DeleteAccountPassword}"),
            ("Pages/Profile/ProfileMasterPasswordView.axaml", "{Binding CurrentPassword}"),
            ("Pages/Profile/ProfileMasterPasswordView.axaml", "{Binding NewPassword}"),
            ("Pages/Profile/ProfileMasterPasswordView.axaml", "{Binding ConfirmNewPassword}")
        ];
        foreach (var view in passwordFields.GroupBy(field => field.View))
        {
            var fields = XDocument.Load(Path.Combine(viewRoot, view.Key))
                .Descendants(avalonia + "TextBox").ToArray();
            foreach (var (_, binding) in view)
            {
                var field = fields.SingleOrDefault(box => (string?)box.Attribute("Text") == binding);
                Assert.IsNotNull(field, $"{view.Key} is missing the password field {binding}.");
                Assert.IsFalse(string.IsNullOrWhiteSpace((string?)field.Attribute("PasswordChar")),
                    $"{view.Key} must mask {binding}.");

                if (binding == "{Binding HistoryRecoveryPassword}")
                {
                    Assert.AreEqual("●", (string?)field.Attribute("PasswordChar"));
                    Assert.AreEqual("{Binding IsHistoryRecoveryPasswordVisible}", (string?)field.Attribute("RevealPassword"));
                }
            }
        }

        foreach (var field in textBoxes.Where(box => box.Attribute("PasswordChar") is not null))
        {
            Assert.IsNotNull(field.Attribute("Text"), "Password fields must retain their text binding.");
            Assert.AreEqual("Password", (string?)field.Attribute("TextInputOptions.ContentType"));
            Assert.AreEqual("True", (string?)field.Attribute("TextInputOptions.IsSensitive"));
            Assert.AreEqual("False", (string?)field.Attribute("TextInputOptions.AutoCapitalization"));
            Assert.AreEqual("False", (string?)field.Attribute("TextInputOptions.ShowSuggestions"));
        }
    }


    [TestMethod]
    public void TextBoxUsesAnApplicationOwnedEditingTemplateAndPreservesInputContracts()
    {
        var root = TestRepository.Root;
        var themesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml");
        var themes = XDocument.Load(themesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        var textBoxTheme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type TextBox}");
        Assert.AreEqual("TextBox", (string?)textBoxTheme.Attribute("TargetType"));
        foreach (var property in new[]
                 {
                     "Foreground", "Background", "CaretBrush", "BorderBrush", "SelectionBrush",
                     "SelectionForegroundBrush", "PlaceholderForeground", "BorderThickness", "CornerRadius",
                     "MinHeight", "MinWidth", "Padding", "FocusAdorner",
                     "ScrollViewer.IsScrollChainingEnabled", "ContextFlyout", "Template"
                 })
        {
            Assert.IsTrue(textBoxTheme.Elements(avalonia + "Setter")
                .Any(setter => (string?)setter.Attribute("Property") == property),
                $"The TextBox theme must define {property}.");
        }

        var template = textBoxTheme.Descendants(avalonia + "ControlTemplate").Single();
        var templateText = template.ToString(SaveOptions.DisableFormatting);
        foreach (var requiredPart in new[]
                 {
                     "PART_BorderElement",
                     "PART_InnerDockPanel",
                     "PART_FloatingPlaceholder",
                     "PART_ScrollViewer",
                     "PART_Placeholder",
                     "PART_TextPresenter",
                     "{TemplateBinding InnerLeftContent}",
                     "{TemplateBinding InnerRightContent}",
                     "{TemplateBinding Text, Mode=TwoWay}",
                     "{TemplateBinding CaretIndex}",
                     "{TemplateBinding SelectionStart}",
                     "{TemplateBinding SelectionEnd}",
                     "{TemplateBinding PasswordChar}",
                     "{TemplateBinding RevealPassword}",
                     "{TemplateBinding SelectionBrush}",
                     "{TemplateBinding SelectionForegroundBrush}",
                     "{TemplateBinding (ScrollViewer.HorizontalScrollBarVisibility)}",
                     "{TemplateBinding (ScrollViewer.VerticalScrollBarVisibility)}",
                     "BringIntoViewOnFocusChange",
                     "PreeditText"
                 })
        {
            StringAssert.Contains(templateText, requiredPart);
        }

        var themeText = textBoxTheme.ToString(SaveOptions.DisableFormatting);
        foreach (var requiredState in new[] { ":touch-mode", ":disabled", ":pointerover", ":focus", ":error", "UseFloatingPlaceholder", "registrationInvalid" })
            StringAssert.Contains(themeText, requiredState);

        var defaultContextFlyout = themes.Root.Elements(avalonia + "MenuFlyout")
            .Single(flyout => (string?)flyout.Attribute(xaml + "Key") == "AppTextBoxContextFlyout");
        var mobileContextFlyout = themes.Root.Elements(avalonia + "MenuFlyout")
            .Single(flyout => (string?)flyout.Attribute(xaml + "Key") == "AppTextBoxContextFlyoutMobile");
        Assert.AreEqual(3, defaultContextFlyout.Elements(avalonia + "MenuItem").Count());
        Assert.AreEqual(3, mobileContextFlyout.Elements(avalonia + "MenuItem").Count());
        foreach (var flyout in new[] { defaultContextFlyout, mobileContextFlyout })
        {
            foreach (var item in flyout.Elements(avalonia + "MenuItem"))
            {
                Assert.IsNotNull(item.Attribute("Header"));
                Assert.IsNotNull(item.Attribute("Command"));
                Assert.IsNotNull(item.Attribute("IsEnabled"));
            }
        }
        Assert.IsTrue((string?)mobileContextFlyout.Attribute("FlyoutPresenterTheme")
            == "{DynamicResource AppHorizontalTextMenuFlyoutPresenter}");
        Assert.IsTrue((string?)mobileContextFlyout.Attribute("ItemContainerTheme")
            == "{DynamicResource AppHorizontalTextMenuItem}");

        var resourceKeys = new[]
        {
            "AppBrush.Border.Default",
            "AppBrush.Border.Emphasis",
            "AppBrush.Border.SubtleStrong",
            "AppBrush.Focus",
            "AppBrush.Selection.Background",
            "AppBrush.Status.Danger",
            "AppBrush.Surface.Input",
            "AppBrush.Surface.Subtle",
            "AppBrush.Surface.SubtleEmphasis",
            "AppBrush.Text.Disabled",
            "AppBrush.Text.Primary",
            "AppBrush.Text.Secondary"
        };
        foreach (var themeName in new[] { "Dark", "Light" })
        {
            var themeDictionary = XDocument.Load(Path.Combine(
                root, "Common", "Frontend", "Assets", "Themes", themeName + "Theme.axaml"));
            var availableResources = themeDictionary.Descendants()
                .Attributes(xaml + "Key")
                .Select(attribute => attribute.Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var resource in resourceKeys)
            {
                Assert.IsTrue(availableResources.Contains(resource),
                    $"{themeName} is missing the TextBox semantic resource {resource}.");
            }
        }

        var viewRoot = Path.Combine(root, "Common", "Frontend", "Views");
        var textBoxes = Directory.EnumerateFiles(viewRoot, "*.axaml", SearchOption.AllDirectories)
            .SelectMany(path => XDocument.Load(path).Descendants(avalonia + "TextBox"))
            .ToArray();
        Assert.IsTrue(textBoxes.Length > 0,
            "The view audit must discover TextBoxes before checking their theme contracts.");
        Assert.IsTrue(textBoxes.All(textBox => textBox.Attribute("Theme") is null),
            "All view TextBoxes should inherit the application-owned default editing theme.");
        AssertPasswordInputContracts(viewRoot, avalonia, textBoxes);

        var watermarkedTextBoxSource = File.ReadAllText(Path.Combine(
            root, "Common", "Frontend", "Views", "Controls", "WatermarkWidthTextBox.cs"));
        StringAssert.Contains(watermarkedTextBoxSource, "StyleKeyOverride => typeof(TextBox)");
        var watermarkedControls = Directory.EnumerateFiles(viewRoot, "*.axaml", SearchOption.AllDirectories)
            .SelectMany(path => XDocument.Load(path).Descendants())
            .Count(element => element.Name.LocalName == "WatermarkWidthTextBox");
        Assert.AreEqual(4, watermarkedControls);

        var registrationView = XDocument.Load(Path.Combine(
            viewRoot, "Auth", "RegistrationView.axaml"));
        var invalidStyle = registrationView.Descendants(avalonia + "Style")
            .Single(style => (string?)style.Attribute("Selector") == "TextBox.registrationInvalid");
        Assert.IsTrue(HasSetter(invalidStyle, avalonia, "BorderBrush", "{DynamicResource AppBrush.Status.Danger}"));
    }
}
