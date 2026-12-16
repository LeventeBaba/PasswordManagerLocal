using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Xml.Linq;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class ColorAndThemeResourceArchitectureTests
{
    [TestMethod]
    public void ApplicationKeepsLoginThemesGlobalAndLoadsFeatureThemesOnDemand()
    {
        var root = TestRepository.Root;
        var app = XDocument.Load(Path.Combine(root, "Common", "Frontend", "App.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        var includedDictionaries = app.Descendants(avalonia + "ResourceInclude")
            .Select(include => (string?)include.Attribute("Source"))
            .Where(source => source is not null)
            .ToHashSet(StringComparer.Ordinal);
        Assert.IsTrue(includedDictionaries.Contains(
            "avares://PasswordManagerLocal.Common.Frontend/Assets/Styles/ControlThemes.axaml"));
        Assert.IsFalse(includedDictionaries.Contains(
            "avares://PasswordManagerLocal.Common.Frontend/Assets/Styles/ColorPickerThemes.axaml"));
        Assert.IsFalse(includedDictionaries.Contains(
            "avares://PasswordManagerLocal.Common.Frontend/Assets/Styles/FeatureControlThemes.axaml"));
        var colorPicker = XDocument.Load(Path.Combine(root, "Common", "Frontend", "Views",
            "Pages", "Passwords", "PasswordColorPickerView.axaml"));
        Assert.IsTrue(colorPicker.Descendants(avalonia + "ResourceInclude").Any(include =>
            (string?)include.Attribute("Source") ==
            "avares://PasswordManagerLocal.Common.Frontend/Assets/Styles/ColorPickerThemes.axaml"));
        var controlThemes = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "ControlThemes.axaml"));
        var colorPickerThemes = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "ColorPickerThemes.axaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var featureThemes = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "FeatureControlThemes.axaml"));
        var defaultThemeKeys = new[] { controlThemes, featureThemes, colorPickerThemes }
            .SelectMany(dictionary => dictionary.Root!.Elements(avalonia + "ControlTheme"))
            .Select(theme => (string?)theme.Attribute(xaml + "Key"))
            .Where(key => key?.StartsWith("{x:Type ", StringComparison.Ordinal) == true)
            .ToArray();
        Assert.AreEqual(defaultThemeKeys.Length, defaultThemeKeys.Distinct(StringComparer.Ordinal).Count(),
            "Each implicit control theme must have one owner across the dictionaries.");
        Assert.AreEqual(28, defaultThemeKeys.Length,
            "Twenty-eight app-owned default control themes should cover the migrated control families and desktop/Android popup roots.");
    }


    [TestMethod]
    public void ColorViewUsesAnApplicationOwnedTemplateAndPreservesTheColorEditingContract()
    {
        var root = TestRepository.Root;
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace primitives = "using:Avalonia.Controls.Primitives";
        var themes = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "ColorPickerThemes.axaml"));
        var theme = themes.Root!.Elements(avalonia + "ControlTheme")
            .Single(item => (string?)item.Attribute(xaml + "Key") == "{x:Type ColorView}");

        Assert.AreEqual("ColorView", (string?)theme.Attribute("TargetType"));
        var template = theme.Descendants(avalonia + "ControlTemplate").Single();
        var tabControl = template.Descendants(avalonia + "TabControl")
            .Single(control => (string?)control.Attribute(xaml + "Name") == "PART_TabControl");
        Assert.AreEqual(
            "{Binding SelectedIndex, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}",
            (string?)tabControl.Attribute("SelectedIndex"));

        Assert.IsTrue(template.Descendants(avalonia + "TextBox")
            .Any(control => (string?)control.Attribute(xaml + "Name") == "PART_HexTextBox"),
            "ColorView uses PART_HexTextBox to synchronize and validate hexadecimal colors.");
        Assert.IsTrue(template.Descendants(primitives + "ColorSpectrum").Any(),
            "ColorView must retain the editable color spectrum.");
        Assert.IsTrue(template.Descendants(primitives + "ColorSlider").Count() >= 5,
            "ColorView must retain the spectrum and component sliders.");
        Assert.IsTrue(template.Descendants(primitives + "ColorPreviewer").Any(),
            "ColorView must retain the current-color preview.");

        foreach (var property in new[]
                 {
                     "IsColorSpectrumVisible",
                     "IsColorPaletteVisible",
                     "IsColorComponentsVisible",
                     "IsColorModelVisible",
                     "IsAlphaEnabled",
                     "IsAlphaVisible",
                     "IsColorPreviewVisible",
                     "ColorSpectrumComponents",
                     "ColorSpectrumShape",
                     "HsvColor"
                 })
        {
            Assert.IsTrue(template.Descendants().Any(element =>
                    element.Attributes().Any(attribute => attribute.Value.Contains(
                        property, StringComparison.Ordinal))),
                $"The ColorView template must continue forwarding {property}.");
        }
    }


    [TestMethod]
    public void ColorPickerSlidersAndComponentEditorsUseApplicationOwnedThemes()
    {
        var root = TestRepository.Root;
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace primitives = "using:Avalonia.Controls.Primitives";
        var themes = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "ColorPickerThemes.axaml"));
        var dictionary = themes.Root!;
        var sliderTheme = dictionary.Elements(avalonia + "ControlTheme")
            .Single(item => (string?)item.Attribute(xaml + "Key") == "{x:Type ColorSlider}");
        Assert.AreEqual("ColorSlider", (string?)sliderTheme.Attribute("TargetType"));
        Assert.IsTrue(sliderTheme.Elements(avalonia + "Style")
            .Any(style => (string?)style.Attribute("Selector") == "^:horizontal"));
        Assert.IsTrue(sliderTheme.Elements(avalonia + "Style")
            .Any(style => (string?)style.Attribute("Selector") == "^:vertical"));
        var sliderTemplates = sliderTheme.Descendants(avalonia + "ControlTemplate")
            .Where(template => (string?)template.Attribute("TargetType") == "ColorSlider")
            .ToList();
        Assert.AreEqual(2, sliderTemplates.Count,
            "The app-owned ColorSlider theme needs horizontal and vertical templates.");
        foreach (var sliderTemplate in sliderTemplates)
        {
            var partNames = sliderTemplate.Descendants()
                .Select(element => (string?)element.Attribute("Name") ??
                                   (string?)element.Attribute(xaml + "Name"))
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
            foreach (var requiredPart in new[]
                     { "PART_Track", "PART_DecreaseButton", "PART_IncreaseButton", "ColorSliderThumb" })
            {
                Assert.IsTrue(partNames.Contains(requiredPart),
                    $"The ColorSlider template must retain {requiredPart}.");
            }
        }
        Assert.IsTrue(sliderTheme.Descendants(avalonia + "Thumb")
            .Any(thumb => (string?)thumb.Attribute("Theme") ==
                          "{DynamicResource AppColorSliderThumbTheme}"));

        var colorView = dictionary.Elements(avalonia + "ControlTheme")
            .Single(item => (string?)item.Attribute(xaml + "Key") == "{x:Type ColorView}");
        var paletteList = colorView.Descendants(avalonia + "ListBox").Single();
        Assert.AreEqual("{StaticResource ColorViewPaletteListBoxTheme}",
            (string?)paletteList.Attribute("Theme"));
        Assert.AreEqual("{StaticResource ColorViewPaletteListBoxItemTheme}",
            (string?)paletteList.Attribute("ItemContainerTheme"));
        var modelRadioButtons = colorView.Descendants(avalonia + "RadioButton").ToList();
        Assert.AreEqual(2, modelRadioButtons.Count,
            "ColorView must retain the RGB and HSV model selectors.");
        foreach (var radioButton in modelRadioButtons)
        {
            Assert.AreEqual("{StaticResource ColorViewColorModelRadioButtonTheme}",
                (string?)radioButton.Attribute("Theme"),
                "Color model selectors must not depend on a global theme fallback.");
        }
        foreach (var (themeKey, targetType) in new[]
                 {
                     ("ColorViewPaletteListBoxTheme", "ListBox"),
                     ("ColorViewPaletteListBoxItemTheme", "ListBoxItem"),
                     ("ColorViewColorModelRadioButtonTheme", "RadioButton"),
                     ("ColorViewNumericUpDownTheme", "NumericUpDown")
                 })
        {
            var localTheme = dictionary.Elements(avalonia + "ControlTheme")
                .Single(item => (string?)item.Attribute(xaml + "Key") == themeKey);
            Assert.AreEqual(targetType, (string?)localTheme.Attribute("TargetType"));
            Assert.IsTrue(localTheme.Elements(avalonia + "Setter")
                .Any(setter => (string?)setter.Attribute("Property") == "Template"),
                $"The ColorView {targetType} theme must supply its own control template.");
        }

        var numericFields = colorView.Descendants(avalonia + "NumericUpDown").ToList();
        Assert.AreEqual(4, numericFields.Count,
            "ColorView has four numeric component editors.");
        foreach (var numericField in numericFields)
        {
            Assert.AreEqual("{StaticResource ColorViewNumericUpDownTheme}",
                (string?)numericField.Attribute("Theme"));
            Assert.AreEqual("False", (string?)numericField.Attribute("ShowButtonSpinner"));
        }

        var numericTheme = dictionary.Elements(avalonia + "ControlTheme")
            .Single(item => (string?)item.Attribute(xaml + "Key") == "ColorViewNumericUpDownTheme");
        var numericTemplate = numericTheme.Descendants(avalonia + "ControlTemplate").Single();
        Assert.IsTrue(numericTemplate.Descendants(avalonia + "TextBox")
            .Any(textBox => (string?)textBox.Attribute("Name") == "PART_TextBox"
                || (string?)textBox.Attribute(xaml + "Name") == "PART_TextBox"),
            "NumericUpDown must retain the text editor part required for value editing.");
        Assert.IsTrue(numericTemplate.Descendants(avalonia + "ButtonSpinner")
            .Any(spinner => (string?)spinner.Attribute("Name") == "PART_Spinner"),
            "NumericUpDown must retain its spinner hook for AllowSpin input.");
        Assert.IsTrue(numericTemplate.Descendants(avalonia + "TextBox")
            .Any(textBox => ((string?)textBox.Attribute("Text"))?.Contains(
                "{TemplateBinding Text, Mode=TwoWay}", StringComparison.Ordinal) == true));
    }


    [TestMethod]
    public void ColorPickerSharedVisualResourcesUseTheApplicationPalette()
    {
        var root = TestRepository.Root;
        var colorPickerThemesPath = Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "ColorPickerThemes.axaml");
        var colorPickerThemes = XDocument.Load(colorPickerThemesPath);
        var resourceMarkup = colorPickerThemes.Root!.DescendantsAndSelf()
            .SelectMany(element => element.Attributes())
            .Select(attribute => attribute.Value)
            .Where(value => value.Contains("{DynamicResource ", StringComparison.Ordinal) ||
                            value.Contains("{StaticResource ", StringComparison.Ordinal));

        Assert.IsTrue(resourceMarkup.Any(value =>
            value.Contains("{DynamicResource AppBrush.Selection.Border}", StringComparison.Ordinal)));
        Assert.IsTrue(resourceMarkup.Any(value =>
            value.Contains("{DynamicResource AppMetric.CornerRadius.Control}", StringComparison.Ordinal)));

        var sharedResources = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "SharedUiResources.axaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var sharedResourceKeys = sharedResources.Descendants()
            .Attributes(xaml + "Key")
            .Select(attribute => attribute.Value)
            .ToHashSet(StringComparer.Ordinal);
        Assert.IsTrue(sharedResources.Descendants()
            .Attributes(xaml + "Key")
            .Any(attribute => attribute.Value == "AppMetric.CornerRadius.Control"),
            "ColorPicker control corners should use the app-owned shared radius metric.");
        Assert.IsTrue(sharedResourceKeys.Contains("ColorSpectrumSelectorLightBrush"));
        Assert.IsTrue(sharedResourceKeys.Contains("ColorSpectrumSelectorDarkBrush"));

        foreach (var themeName in new[] { "Dark", "Light" })
        {
            var themeDictionary = XDocument.Load(Path.Combine(
                root, "Common", "Frontend", "Assets", "Themes", themeName + "Theme.axaml"));
            var keys = themeDictionary.Descendants()
                .Attributes(xaml + "Key")
                .Select(attribute => attribute.Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var paletteResource in new[]
                     {
                         "AppBrush.Action.Primary", "AppBrush.Border.Default", "AppBrush.Border.Emphasis",
                         "AppBrush.Navigation.Selected", "AppBrush.Selection.Background", "AppBrush.Selection.Border",
                         "AppBrush.Selection.HoverBackground", "AppBrush.Selection.HoverBorder",
                         "AppBrush.Surface.Elevated", "AppBrush.Surface.Hover", "AppBrush.Surface.Input",
                         "AppBrush.Surface.Pressed", "AppBrush.Text.Disabled", "AppBrush.Text.Primary",
                         "AppBrush.Text.Secondary"
                     })
            {
                Assert.IsTrue(keys.Contains(paletteResource),
                    $"{themeName} is missing the ColorPicker palette resource {paletteResource}.");
            }
        }
    }


    [TestMethod]
    public void ColorSpectrumUsesAnApplicationOwnedTemplateAndPreservesItsInteractionParts()
    {
        var root = TestRepository.Root;
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var themes = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "ColorPickerThemes.axaml"));
        var dictionary = themes.Root!;
        var theme = dictionary.Elements(avalonia + "ControlTheme")
            .Single(item => (string?)item.Attribute(xaml + "Key") == "{x:Type ColorSpectrum}");

        Assert.AreEqual("ColorSpectrum", (string?)theme.Attribute("TargetType"));
        var template = theme.Descendants(avalonia + "ControlTemplate").Single();
        var partNames = template.Descendants()
            .Select(element => (string?)element.Attribute(xaml + "Name"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        foreach (var requiredPart in new[]
                 {
                     "PART_LayoutRoot",
                     "PART_SizingPanel",
                     "PART_SpectrumRectangle",
                     "PART_SpectrumOverlayRectangle",
                     "PART_SpectrumEllipse",
                     "PART_SpectrumOverlayEllipse",
                     "PART_InputTarget",
                     "PART_SelectionEllipsePanel",
                     "FocusEllipse",
                     "SelectionEllipse",
                     "BorderRectangle",
                     "BorderEllipse"
                 })
        {
            Assert.IsTrue(partNames.Contains(requiredPart),
                $"ColorSpectrum must retain its {requiredPart} template part.");
        }

        var styleSelectors = theme.Descendants(avalonia + "Style")
            .Select(style => (string?)style.Attribute("Selector"))
            .OfType<string>()
            .ToArray();
        foreach (var requiredSelector in new[]
                 {
                     "^:focus-visible /template/ Ellipse#FocusEllipse",
                     "^:light-selector /template/ Ellipse#FocusEllipse",
                     "^:light-selector /template/ Ellipse#SelectionEllipse",
                     "^:pointerover /template/ Ellipse#SelectionEllipse",
                     "^:large-selector /template/ Panel#PART_SelectionEllipsePanel"
                 })
        {
            Assert.IsTrue(styleSelectors.Contains(requiredSelector, StringComparer.Ordinal),
                $"ColorSpectrum must retain its {requiredSelector} state selector.");
        }

        var sharedResources = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "SharedUiResources.axaml"));
        var resourceKeys = dictionary.Elements()
            .Concat(sharedResources.Root!.Elements())
            .Select(element => (string?)element.Attribute(xaml + "Key"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        foreach (var requiredResource in new[]
                 {
                     "EnumToBoolConverter",
                     "ColorSpectrumTopLeftCornerRadiusConverter",
                     "ColorSpectrumBottomRightCornerRadiusConverter",
                     "ColorSpectrumSelectorLightBrush",
                     "ColorSpectrumSelectorDarkBrush"
                 })
        {
            Assert.IsTrue(resourceKeys.Contains(requiredResource),
                $"ColorSpectrum must use the app-owned {requiredResource} resource.");
        }

        var themeText = theme.ToString();
        StringAssert.Contains(themeText, "DynamicResource AppBrush.Border.Subtle");
    }


    [TestMethod]
    public void ColorPreviewerUsesApplicationOwnedTemplateAndCheckeredBrush()
    {
        var root = TestRepository.Root;
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var themes = XDocument.Load(Path.Combine(
            root, "Common", "Frontend", "Assets", "Styles", "ColorPickerThemes.axaml"));
        var dictionary = themes.Root!;
        var theme = dictionary.Elements(avalonia + "ControlTheme")
            .Single(item => (string?)item.Attribute(xaml + "Key") == "{x:Type ColorPreviewer}");

        Assert.AreEqual("ColorPreviewer", (string?)theme.Attribute("TargetType"));
        var template = theme.Descendants(avalonia + "ControlTemplate").Single();
        var partNames = template.Descendants()
            .Select(element => (string?)element.Attribute(xaml + "Name"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        foreach (var requiredPart in new[]
                 {
                     "PART_AccentDecrement2Border",
                     "PART_AccentDecrement1Border",
                     "PART_AccentIncrement1Border",
                     "PART_AccentIncrement2Border"
                 })
        {
            Assert.IsTrue(partNames.Contains(requiredPart),
                $"ColorPreviewer must retain its {requiredPart} template part.");
        }

        var resourceKeys = dictionary.Elements()
            .Select(element => (string?)element.Attribute(xaml + "Key"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        foreach (var requiredResource in new[]
                 {
                     "AppColorPreviewerAccentColorConverter",
                     "AppColorPreviewerToBrushConverter",
                     "ColorPreviewerLeftCornerRadiusFilterConverter",
                     "ColorPreviewerRightCornerRadiusFilterConverter",
                     "ColorPreviewerAccentSectionWidth",
                     "ColorPreviewerAccentSectionHeight",
                     "AppColorPickerCheckeredBackgroundBrush"
                 })
        {
            Assert.IsTrue(resourceKeys.Contains(requiredResource),
                $"ColorPreviewer must use the app-owned {requiredResource} resource.");
        }

        var cornerRadiusSetter = theme.Elements(avalonia + "Setter")
            .Single(setter => (string?)setter.Attribute("Property") == "CornerRadius");
        Assert.AreEqual("{DynamicResource AppMetric.CornerRadius.Control}",
            (string?)cornerRadiusSetter.Attribute("Value"));
        Assert.IsTrue(template.Descendants(avalonia + "Border")
            .Any(border => (string?)border.Attribute("BoxShadow") == "0 0 10 2 #BF000000"),
            "The main color preview should retain its drop shadow.");

        var templateAttributeValues = template.DescendantsAndSelf()
            .SelectMany(element => element.Attributes())
            .Select(attribute => attribute.Value)
            .ToArray();
        Assert.IsTrue(templateAttributeValues.Any(value =>
            value.Contains("AppColorPickerCheckeredBackgroundBrush", StringComparison.Ordinal)));
        Assert.IsFalse(templateAttributeValues.Any(value =>
            value.Contains("{StaticResource AccentColorConverter}", StringComparison.Ordinal)));
    }
}
