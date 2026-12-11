using Avalonia.Automation;
using Avalonia.Controls;
using FiveDo.Frontend.Avalonia.Accessibility;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the screen-reader label pass used by every desktop window (UX-44).</summary>
public sealed class AccessibilityLabelerTests
{
    [Fact]
    public void Apply_UsesTheToolTipWhenTheNameIsMissing()
    {
        var button = new Button { Content = "Open" };
        ToolTip.SetTip(button, "Open a disc image.");

        AccessibilityLabeler.Apply(button);

        Assert.Equal("Open a disc image.", AutomationProperties.GetName(button));
    }

    [Fact]
    public void Apply_KeepsAnExplicitNameAndAddsTheToolTipAsHelpText()
    {
        var button = new Button { Content = "Open" };
        AutomationProperties.SetName(button, "Boot disc");
        ToolTip.SetTip(button, "Choose a disc image and start it.");

        AccessibilityLabeler.Apply(button);

        Assert.Equal("Boot disc", AutomationProperties.GetName(button));
        Assert.Equal("Choose a disc image and start it.", AutomationProperties.GetHelpText(button));
    }

    [Fact]
    public void Apply_UsesThePlaceholderForATextBox()
    {
        var box = new TextBox { PlaceholderText = "Search games..." };

        AccessibilityLabeler.Apply(box);

        Assert.Equal("Search games...", AutomationProperties.GetName(box));
    }

    [Fact]
    public void Apply_DoesNotReplaceExplicitHelpText()
    {
        var button = new Button { Content = "Open" };
        AutomationProperties.SetName(button, "Boot disc");
        AutomationProperties.SetHelpText(button, "Press Enter to boot the selected disc.");
        ToolTip.SetTip(button, "Choose a disc image and start it.");

        AccessibilityLabeler.Apply(button);

        Assert.Equal("Press Enter to boot the selected disc.", AutomationProperties.GetHelpText(button));
    }

    [Fact]
    public void Apply_WalksLogicalChildren()
    {
        var panel = new StackPanel();
        var button = new Button { Content = "Open" };
        ToolTip.SetTip(button, "Open a disc image.");
        panel.Children.Add(button);

        AccessibilityLabeler.Apply(panel);

        Assert.Equal("Open a disc image.", AutomationProperties.GetName(button));
    }
}
