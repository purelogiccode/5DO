using System;
using System.Collections.Generic;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace FiveDo.Frontend.Avalonia.Accessibility;

/// <summary>
/// Fills in screen-reader names and help text from the labels and tooltips a window
/// already carries. Explicit <see cref="AutomationProperties.NameProperty"/> values and
/// help text always win, so a control can override the inferred text.
/// </summary>
internal static class AccessibilityLabeler
{
    /// <summary>Applies inferred automation names to a window's logical tree.</summary>
    /// <param name="root">Root logical element, usually a window.</param>
    internal static void Apply(ILogical root)
    {
        ArgumentNullException.ThrowIfNull(root);

        var pending = new Stack<ILogical>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            ILogical node = pending.Pop();
            if (node is Control control)
            {
                Label(control);
            }

            foreach (ILogical child in node.GetLogicalChildren())
            {
                pending.Push(child);
            }
        }
    }

    private static void Label(Control control)
    {
        string? toolTip = ToolTip.GetTip(control) as string;
        string? name = AutomationProperties.GetName(control);
        if (string.IsNullOrWhiteSpace(name))
        {
            string? inferred = toolTip;
            if (string.IsNullOrWhiteSpace(inferred) && control is TextBox textBox)
            {
                inferred = textBox.PlaceholderText;
            }

            if (!string.IsNullOrWhiteSpace(inferred))
            {
                AutomationProperties.SetName(control, inferred);
                name = inferred;
            }
        }

        string? helpText = AutomationProperties.GetHelpText(control);
        if (string.IsNullOrWhiteSpace(helpText)
            && !string.IsNullOrWhiteSpace(toolTip)
            && !string.Equals(toolTip, name, StringComparison.Ordinal))
        {
            AutomationProperties.SetHelpText(control, toolTip);
        }
    }
}
