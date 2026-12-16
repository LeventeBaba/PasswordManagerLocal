using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Xml.Linq;
using static PasswordManagerLocal.Common.Tests.Architecture.ThemeArchitectureAssertions;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class ControlThemeArchitectureTests
{
    [TestMethod]
    public void ButtonUsesAnApplicationOwnedSemanticControlTheme()
    {
        var root = TestRepository.Root;
        var themesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml");
        var themes = XDocument.Load(themesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var buttonTheme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type Button}");

        Assert.AreEqual("Button", (string?)buttonTheme.Attribute("TargetType"));
        var template = buttonTheme.Descendants(avalonia + "ControlTemplate").Single();
        var templateText = template.ToString(SaveOptions.DisableFormatting);
        foreach (var requiredBinding in new[]
                 {
                     "{TemplateBinding Content}",
                     "{TemplateBinding ContentTemplate}",
                     "{TemplateBinding Padding}",
                     "{TemplateBinding HorizontalContentAlignment}",
                     "{TemplateBinding VerticalContentAlignment}",
                     "RecognizesAccessKey=\"True\"",
                     "PART_FocusRing"
                 })
        {
            StringAssert.Contains(templateText, requiredBinding);
        }

        var themeText = buttonTheme.ToString(SaveOptions.DisableFormatting);
        foreach (var stateResource in new[]
                 {
                     "AppBrush.Surface.Subtle",
                     "AppBrush.Text.Primary",
                     "AppBrush.Border.Subtle",
                     "AppBrush.Focus"
                 })
        {
            StringAssert.Contains(themeText, stateResource);
        }

        foreach (var themeName in new[] { "Dark", "Light" })
        {
            var themeDictionary = XDocument.Load(Path.Combine(
                root, "Common", "Frontend", "Assets", "Themes", themeName + "Theme.axaml"));
            var resourceKeys = themeDictionary.Descendants()
                .Attributes(xaml + "Key")
                .Select(attribute => attribute.Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var stateResource in new[]
                     {
                         "AppBrush.Surface.Subtle",
                         "AppBrush.Text.Primary",
                         "AppBrush.Border.Subtle",
                         "AppBrush.Focus",
                         "AppBrush.Action.DisabledForeground",
                         "AppBrush.Action.Secondary.DisabledSurface",
                         "AppBrush.Action.Primary.DisabledSurface",
                         "AppBrush.Action.Danger.DisabledSurface"
                     })
            {
                Assert.IsTrue(resourceKeys.Contains(stateResource),
                    $"{themeName} is missing a Button state resource {stateResource}.");
            }
        }

        foreach (var stateSelector in new[] { ":pointerover", ":pressed", ":focus-visible" })
            StringAssert.Contains(themeText, stateSelector);

        var commonStylesPath = Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "CommonStyles.axaml");
        var commonStyles = XDocument.Load(commonStylesPath);
        var disabledButtonStyles = commonStyles.Descendants(avalonia + "Style")
            .Where(style => ((string?)style.Attribute("Selector"))?.Contains("Button") == true
                            && ((string?)style.Attribute("Selector"))?.Contains(":disabled") == true)
            .ToDictionary(style => (string)style.Attribute("Selector")!, StringComparer.Ordinal);

        AssertDisabledButtonStyle(disabledButtonStyles, "Button:disabled", new Dictionary<string, string>
        {
            ["Background"] = "{DynamicResource AppBrush.Action.Secondary.DisabledSurface}",
            ["Foreground"] = "{DynamicResource AppBrush.Action.DisabledForeground}",
            ["BorderBrush"] = "{DynamicResource AppBrush.Border.SubtleStrong}"
        });
        AssertDisabledButtonStyle(disabledButtonStyles, "Button.primary:disabled", new Dictionary<string, string>
        {
            ["Background"] = "{DynamicResource AppBrush.Action.Primary.DisabledSurface}",
            ["Foreground"] = "{DynamicResource AppBrush.Action.DisabledForeground}",
            ["BorderBrush"] = "{DynamicResource AppBrush.Action.Primary.DisabledSurface}"
        });
        AssertDisabledButtonStyle(disabledButtonStyles, "Button.danger:disabled", new Dictionary<string, string>
        {
            ["Background"] = "{DynamicResource AppBrush.Action.Danger.DisabledSurface}",
            ["Foreground"] = "{DynamicResource AppBrush.Action.DisabledForeground}",
            ["BorderBrush"] = "{DynamicResource AppBrush.Action.Danger.DisabledSurface}"
        });
    }


    private static void AssertDisabledButtonStyle(
        IReadOnlyDictionary<string, XElement> styles,
        string selector,
        IReadOnlyDictionary<string, string> expectedSetters)
    {
        Assert.IsTrue(styles.TryGetValue(selector, out var style),
            $"CommonStyles.axaml is missing the disabled Button style {selector}.");
        var setters = style!.Elements().Where(element => element.Name.LocalName == "Setter")
            .ToDictionary(
                setter => (string)setter.Attribute("Property")!,
                setter => (string)setter.Attribute("Value")!,
                StringComparer.Ordinal);
        foreach (var (property, value) in expectedSetters)
        {
            Assert.AreEqual(value, setters.GetValueOrDefault(property),
                $"Disabled Button style {selector} must use its semantic {property} resource.");
        }
        Assert.IsFalse(setters.ContainsKey("Opacity"),
            $"Disabled Button style {selector} must preserve label contrast without opacity fading.");
    }


    [TestMethod]
    public void CheckBoxUsesAnApplicationOwnedSemanticThemeWithSelectionAndFocusStates()
    {
        var root = TestRepository.Root;
        var themesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml");
        var themes = XDocument.Load(themesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var checkBoxTheme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type CheckBox}");

        Assert.AreEqual("CheckBox", (string?)checkBoxTheme.Attribute("TargetType"));
        var template = checkBoxTheme.Descendants(avalonia + "ControlTemplate").Single();
        var templateText = template.ToString(SaveOptions.DisableFormatting);
        foreach (var requiredPart in new[]
                 {
                     "TemplatedControl.IsTemplateFocusTarget=\"True\"",
                     "{TemplateBinding Content}",
                     "{TemplateBinding ContentTemplate}",
                     "{TemplateBinding Padding}",
                     "{TemplateBinding Foreground}",
                     "{TemplateBinding HorizontalContentAlignment}",
                     "{TemplateBinding VerticalContentAlignment}",
                     "PART_CheckBoxBorder",
                     "PART_CheckMark",
                     "PART_IndeterminateMark",
                     "PART_FocusRing",
                     "RecognizesAccessKey=\"True\""
                 })
        {
            StringAssert.Contains(templateText, requiredPart);
        }

        var themeText = checkBoxTheme.ToString(SaveOptions.DisableFormatting);
        foreach (var stateSelector in new[]
                 {
                     ":pointerover",
                     ":pressed",
                     ":checked",
                     ":indeterminate",
                     ":disabled",
                     ":focus"
                 })
        {
            StringAssert.Contains(themeText, stateSelector);
        }

        var requiredResources = new[]
        {
            "AppBrush.Action.Primary",
            "AppBrush.Action.PrimaryForeground",
            "AppBrush.Border.Emphasis",
            "AppBrush.Border.Subtle",
            "AppBrush.Border.SubtleStrong",
            "AppBrush.Focus",
            "AppBrush.Surface.Pressed",
            "AppBrush.Surface.SubtleEmphasis",
            "AppBrush.Text.Disabled",
            "AppBrush.Text.Primary"
        };
        foreach (var resource in requiredResources)
        {
            StringAssert.Contains(themeText, resource);
        }

        foreach (var themeName in new[] { "Dark", "Light" })
        {
            var themeDictionary = XDocument.Load(Path.Combine(
                root, "Common", "Frontend", "Assets", "Themes", themeName + "Theme.axaml"));
            var resourceKeys = themeDictionary.Descendants()
                .Attributes(xaml + "Key")
                .Select(attribute => attribute.Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var resource in requiredResources)
            {
                Assert.IsTrue(resourceKeys.Contains(resource),
                    $"{themeName} is missing the CheckBox theme resource {resource}.");
            }
        }

        var viewFiles = Directory.GetFiles(
            Path.Combine(root, "Common", "Frontend", "Views"), "*.axaml", SearchOption.AllDirectories);
        Assert.IsTrue(viewFiles.Any(path => XDocument.Load(path).Descendants(avalonia + "CheckBox").Any()),
            "The source audit expects the app's CheckBox control to remain represented in the UI.");
    }


    [TestMethod]
    public void ToggleSwitchUsesAnApplicationOwnedThemeWithRequiredPartsAndTouchStates()
    {
        var root = TestRepository.Root;
        var themesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml");
        var themes = XDocument.Load(themesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var switchTheme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type ToggleSwitch}");

        Assert.AreEqual("ToggleSwitch", (string?)switchTheme.Attribute("TargetType"));
        var template = switchTheme.Descendants(avalonia + "ControlTemplate").Single();
        var templateText = template.ToString(SaveOptions.DisableFormatting);
        foreach (var requiredPart in new[]
                 {
                     "TemplatedControl.IsTemplateFocusTarget=\"True\"",
                     "{TemplateBinding Content}",
                     "{TemplateBinding ContentTemplate}",
                     "{TemplateBinding OffContent}",
                     "{TemplateBinding OffContentTemplate}",
                     "{TemplateBinding OnContent}",
                     "{TemplateBinding OnContentTemplate}",
                     "PART_ContentPresenter",
                     "PART_OffContentPresenter",
                     "PART_OnContentPresenter",
                     "PART_SwitchKnob",
                     "PART_MovingKnobs"
                 })
        {
            StringAssert.Contains(templateText, requiredPart);
        }
        Assert.IsTrue(HasSetter(switchTheme, avalonia, "FocusAdorner", "{x:Null}"));

        var offContentPresenter = template.Descendants(avalonia + "ContentPresenter")
            .Single(presenter => (string?)presenter.Attribute(xaml + "Name") == "PART_OffContentPresenter");
        var onContentPresenter = template.Descendants(avalonia + "ContentPresenter")
            .Single(presenter => (string?)presenter.Attribute(xaml + "Name") == "PART_OnContentPresenter");
        Assert.AreEqual("0,0,2,0", (string?)offContentPresenter.Attribute("Margin"));
        Assert.AreEqual("0,0,2,0", (string?)onContentPresenter.Attribute("Margin"));
        Assert.IsFalse(template.Descendants().Any(element =>
            (string?)element.Attribute(xaml + "Name") == "PART_FocusRing" ||
            (string?)element.Attribute("Name") == "PART_FocusRing"));

        var focusVisibleStyle = switchTheme.Elements(avalonia + "Style")
            .Single(style => (string?)style.Attribute("Selector") ==
                "^:focus-visible /template/ Border#OuterBorder");
        Assert.IsTrue(HasSetter(focusVisibleStyle, avalonia,
            "BorderBrush", "{DynamicResource AppBrush.Focus}"));
        Assert.IsTrue(HasSetter(focusVisibleStyle, avalonia, "BorderThickness", "2"));

        var themeText = switchTheme.ToString(SaveOptions.DisableFormatting);
        foreach (var stateSelector in new[]
                 {
                     ":pointerover",
                     ":pressed",
                     ":dragging",
                     ":checked",
                     ":unchecked",
                     ":disabled",
                     ":focus-visible"
                 })
        {
            StringAssert.Contains(themeText, stateSelector);
        }

        var requiredResources = new[]
        {
            "AppBrush.Action.Primary",
            "AppBrush.Action.PrimaryForeground",
            "AppBrush.Border.Emphasis",
            "AppBrush.Border.SubtleStrong",
            "AppBrush.Focus",
            "AppBrush.Surface.Pressed",
            "AppBrush.Surface.SubtleEmphasis",
            "AppBrush.Text.Disabled",
            "AppBrush.Text.Primary",
            "AppBrush.Text.Secondary"
        };
        foreach (var resource in requiredResources)
        {
            StringAssert.Contains(themeText, resource);
        }
        StringAssert.Contains(themeText, "AppMetric.TouchTarget.Standard");

        foreach (var themeName in new[] { "Dark", "Light" })
        {
            var themeDictionary = XDocument.Load(Path.Combine(
                root, "Common", "Frontend", "Assets", "Themes", themeName + "Theme.axaml"));
            var resourceKeys = themeDictionary.Descendants()
                .Attributes(xaml + "Key")
                .Select(attribute => attribute.Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var resource in requiredResources)
            {
                Assert.IsTrue(resourceKeys.Contains(resource),
                    $"{themeName} is missing the ToggleSwitch theme resource {resource}.");
            }
        }

        var viewFiles = Directory.GetFiles(
            Path.Combine(root, "Common", "Frontend", "Views"), "*.axaml", SearchOption.AllDirectories);
        Assert.IsTrue(viewFiles.Any(path => XDocument.Load(path).Descendants(avalonia + "ToggleSwitch").Any()),
            "The source audit expects the app's ToggleSwitch control to remain represented in the UI.");
    }


    [TestMethod]
    public void PathIconUsesAnApplicationOwnedTemplateAndPreservesInheritedForeground()
    {
        var root = TestRepository.Root;
        var themesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml");
        var themes = XDocument.Load(themesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var pathIconTheme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type PathIcon}");

        Assert.AreEqual("PathIcon", (string?)pathIconTheme.Attribute("TargetType"));
        Assert.IsFalse(pathIconTheme.Elements(avalonia + "Setter").Any(setter =>
            (string?)setter.Attribute("Property") == "Foreground"),
            "PathIcon should inherit Foreground from its parent unless an instance overrides it.");
        var template = pathIconTheme.Descendants(avalonia + "ControlTemplate").Single();
        var viewbox = template.Elements(avalonia + "Viewbox").Single();
        Assert.AreEqual("Uniform", (string?)viewbox.Attribute("Stretch"));
        var path = viewbox.Elements(avalonia + "Path").Single();
        Assert.AreEqual("{TemplateBinding Data}", (string?)path.Attribute("Data"));
        Assert.AreEqual("{TemplateBinding Foreground}", (string?)path.Attribute("Fill"));
        Assert.AreEqual("Uniform", (string?)path.Attribute("Stretch"));
        var viewRoot = Path.Combine(root, "Common", "Frontend", "Views");
        var viewFiles = Directory.EnumerateFiles(viewRoot, "*.axaml", SearchOption.AllDirectories).ToArray();
        var viewIcons = viewFiles.SelectMany(file =>
                XDocument.Load(file).Descendants(avalonia + "PathIcon")
                    .Select(icon => (File: file, Icon: icon)))
            .ToArray();
        Assert.IsTrue(viewIcons.Length > 0,
            "The view icon inventory should be non-empty so the per-icon theme checks execute.");
        foreach (var (file, icon) in viewIcons)
        {
            var location = $"{Path.GetRelativePath(viewRoot, file)} PathIcon ({(string?)icon.Attribute("Data") ?? "no Data"})";
            Assert.IsNull(icon.Attribute("Theme"),
                $"{location} should use the application-owned default PathIcon theme.");

            var foreground = (string?)icon.Attribute("Foreground");
            if (foreground is not null)
            {
                Assert.AreEqual("{DynamicResource AppBrush.Status.Danger}", foreground,
                    $"{location} has an explicit semantic foreground override; other view icons inherit Foreground.");
            }
        }

        var scrollBarTheme = themes.Root.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type ScrollBar}");
        Assert.AreEqual(4, scrollBarTheme.Descendants(avalonia + "PathIcon").Count(),
            "The four ScrollBar arrow glyphs should use the application-owned PathIcon theme.");
    }


    [TestMethod]
    public void ExistingButtonVariantsKeepTheirLayoutIntentOnTheSharedTemplate()
    {
        var root = TestRepository.Root;
        var stylesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "CommonStyles.axaml");
        var styles = XDocument.Load(stylesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        var buttonVariants = styles.Descendants(avalonia + "Style")
            .Where(style => ((string?)style.Attribute("Selector")) is
                "Button.listItemContentButton" or "Button.mainNavigation")
            .ToArray();

        Assert.AreEqual(2, buttonVariants.Length);
        foreach (var style in buttonVariants)
        {
            Assert.IsFalse(style.Elements(avalonia + "Setter").Any(setter =>
                (string?)setter.Attribute("Property") == "Template"));
        }
        Assert.IsTrue(HasSetter(buttonVariants[0], avalonia,
            "HorizontalContentAlignment", "Stretch"));
        Assert.IsTrue(HasSetter(buttonVariants[1], avalonia,
            "CornerRadius", "8"));
    }


    [TestMethod]
    public void ProgressBarUsesAnApplicationOwnedThemeForDeterminateAndIndeterminateStates()
    {
        var root = TestRepository.Root;
        var themesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml");
        var themes = XDocument.Load(themesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var progressTheme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type ProgressBar}");

        Assert.AreEqual("ProgressBar", (string?)progressTheme.Attribute("TargetType"));
        var template = progressTheme.Descendants(avalonia + "ControlTemplate").Single();
        var indicator = template.Descendants(avalonia + "Border")
            .Single(border => (string?)border.Attribute("Name") == "PART_Indicator");
        Assert.AreEqual("PART_Indicator", (string?)indicator.Attribute("Name"));
        Assert.AreEqual("Stretch", (string?)indicator.Attribute("VerticalAlignment"));
        var indeterminateIndicator = template.Descendants(avalonia + "Border")
            .Single(border => (string?)border.Attribute("Name") == "PART_IndeterminateIndicator");
        Assert.AreEqual("Stretch", (string?)indeterminateIndicator.Attribute("VerticalAlignment"));

        var verticalDeterminateStyle = progressTheme.Elements(avalonia + "Style")
            .Single(style => (string?)style.Attribute("Selector") ==
                "^:vertical /template/ Border#PART_Indicator");
        Assert.IsTrue(HasSetter(verticalDeterminateStyle, avalonia, "HorizontalAlignment", "Stretch"));
        Assert.IsTrue(HasSetter(verticalDeterminateStyle, avalonia, "VerticalAlignment", "Bottom"));
        var verticalIndeterminateStyle = progressTheme.Elements(avalonia + "Style")
            .Single(style => (string?)style.Attribute("Selector") ==
                "^:vertical:indeterminate /template/ Border#PART_IndeterminateIndicator");
        Assert.IsTrue(HasSetter(verticalIndeterminateStyle, avalonia, "HorizontalAlignment", "Stretch"));
        Assert.IsTrue(HasSetter(verticalIndeterminateStyle, avalonia, "VerticalAlignment", "Top"));

        var themeText = progressTheme.ToString(SaveOptions.DisableFormatting);
        foreach (var requiredTemplateFeature in new[]
                 {
                     "PART_IndeterminateIndicator",
                     "TemplateSettings.ContainerWidth",
                     "TemplateSettings.IndeterminateStartingOffset",
                     "TemplateSettings.IndeterminateEndingOffset",
                     "TranslateTransform.X",
                     "TranslateTransform.Y"
                 })
        {
            StringAssert.Contains(themeText, requiredTemplateFeature);
        }

        foreach (var stateSelector in new[]
                 {
                     ":horizontal:indeterminate",
                     ":vertical:indeterminate",
                     ":disabled"
                 })
        {
            StringAssert.Contains(themeText, stateSelector);
        }

        var requiredResources = new[]
        {
            "AppBrush.Action.Primary",
            "AppBrush.Border.Subtle",
            "AppBrush.Surface.SubtleEmphasis",
            "AppBrush.Text.Disabled"
        };
        foreach (var resource in requiredResources)
            StringAssert.Contains(themeText, resource);

        foreach (var themeName in new[] { "Dark", "Light" })
        {
            var themeDictionary = XDocument.Load(Path.Combine(
                root, "Common", "Frontend", "Assets", "Themes", themeName + "Theme.axaml"));
            var resourceKeys = themeDictionary.Descendants()
                .Attributes(xaml + "Key")
                .Select(attribute => attribute.Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var resource in requiredResources)
            {
                Assert.IsTrue(resourceKeys.Contains(resource),
                    $"{themeName} is missing the ProgressBar theme resource {resource}.");
            }
        }

        var viewFiles = Directory.GetFiles(
            Path.Combine(root, "Common", "Frontend", "Views"), "*.axaml", SearchOption.AllDirectories);
        var progressBars = viewFiles.SelectMany(path => XDocument.Load(path).Descendants(avalonia + "ProgressBar"))
            .ToArray();
        Assert.IsTrue(progressBars.Length > 0, "The source audit expects ProgressBar controls in the UI.");
        Assert.IsTrue(progressBars.All(progressBar => (string?)progressBar.Attribute("IsIndeterminate") == "True"),
            "The current ProgressBar usages are indeterminate indicators.");
    }


    [TestMethod]
    public void ToolTipUsesAnApplicationOwnedThemeWithBoundedWrappingContent()
    {
        var root = TestRepository.Root;
        var themesPath = Path.Combine(root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml");
        var themes = XDocument.Load(themesPath);
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var toolTipTheme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(theme => (string?)theme.Attribute(xaml + "Key") == "{x:Type ToolTip}");

        Assert.AreEqual("ToolTip", (string?)toolTipTheme.Attribute("TargetType"));
        Assert.IsTrue(HasSetter(toolTipTheme, avalonia, "MaxWidth", "360"));
        var template = toolTipTheme.Descendants(avalonia + "ControlTemplate").Single();
        Assert.AreEqual(1, template.Descendants(avalonia + "Border").Count());
        var contentPresenter = template.Descendants(avalonia + "ContentPresenter")
            .Single(presenter => (string?)presenter.Attribute("Name") == "PART_ContentPresenter");
        foreach (var requiredBinding in new[]
                 {
                     "{TemplateBinding Content}",
                     "{TemplateBinding ContentTemplate}",
                     "{TemplateBinding Foreground}",
                     "{TemplateBinding Padding}",
                     "{TemplateBinding HorizontalContentAlignment}",
                     "{TemplateBinding VerticalContentAlignment}"
                 })
        {
            Assert.IsTrue(contentPresenter.Attributes().Any(attribute => attribute.Value == requiredBinding),
                $"The ToolTip presenter is missing {requiredBinding}.");
        }
        Assert.AreEqual("Wrap", (string?)contentPresenter.Attribute("TextWrapping"));

        var themeText = toolTipTheme.ToString(SaveOptions.DisableFormatting);
        var requiredResources = new[]
        {
            "AppBrush.Surface.Elevated",
            "AppBrush.Text.Primary",
            "AppBrush.Border.Default"
        };
        foreach (var resource in requiredResources)
            StringAssert.Contains(themeText, resource);

        foreach (var themeName in new[] { "Dark", "Light" })
        {
            var themeDictionary = XDocument.Load(Path.Combine(
                root, "Common", "Frontend", "Assets", "Themes", themeName + "Theme.axaml"));
            var resourceKeys = themeDictionary.Descendants()
                .Attributes(xaml + "Key")
                .Select(attribute => attribute.Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var resource in requiredResources)
            {
                Assert.IsTrue(resourceKeys.Contains(resource),
                    $"{themeName} is missing the ToolTip theme resource {resource}.");
            }
        }

        var viewFiles = Directory.GetFiles(
            Path.Combine(root, "Common", "Frontend", "Views"), "*.axaml", SearchOption.AllDirectories);
        var viewDocuments = viewFiles.Select(XDocument.Load).ToArray();
        Assert.IsTrue(viewDocuments.Any(document => document.Descendants().Attributes()
                .Any(attribute => attribute.Name.LocalName == "ToolTip.Tip")),
            "The source audit expects attached ToolTip.Tip usages in the UI.");
        Assert.IsTrue(viewDocuments.Any(document => document.Descendants().Attributes()
                .Any(attribute => attribute.Name.LocalName == "ToolTip.ShowOnDisabled" &&
                    attribute.Value == "True")),
            "The source audit expects disabled controls that intentionally retain their ToolTips.");
    }
}
