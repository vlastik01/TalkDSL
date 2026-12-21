using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio;

/// <summary>User's answer for one unknown <c>name:</c> message.</summary>
public sealed record DefinePropertyChoice(MissingWidgetProperty Missing, string? DefineOnClass);

/// <summary>
/// Asks, for each <c>name:</c> a widget class does not understand, whether to define it as a
/// property and on which class of the receiver's hierarchy. Shows which hosts read the property.
/// </summary>
public sealed class DefinePropertyWindow : Window
{
    private readonly List<(MissingWidgetProperty Missing, CheckBox Define, ComboBox ClassChoice)> _rows = new();

    public DefinePropertyWindow(IReadOnlyList<MissingWidgetProperty> missing)
    {
        Title = "Define widget properties";
        Width = 620;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 720;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#1E1E2E"));
        Foreground = new SolidColorBrush(Color.Parse("#CDD6F4"));

        var panel = new StackPanel { Margin = new Thickness(14), Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = "These messages are not understood by the widget class they are sent to. " +
                   "Define each one as a property, or go back and fix the code (a typo looks the same).",
            TextWrapping = TextWrapping.Wrap
        });

        foreach (var m in missing)
        {
            var box = new StackPanel { Spacing = 4 };
            var define = new CheckBox
            {
                Content = $"Define  {m.ReceiverClass}  >>  {m.Selector}",
                IsChecked = m.DidYouMean is null
            };
            var classChoice = new ComboBox
            {
                ItemsSource = m.Hierarchy,
                SelectedIndex = 0,
                MinWidth = 220
            };
            var hint = m.DidYouMean is null ? "" : $"  Did you mean '{m.DidYouMean}'?";
            var hosts = m.ReadByHosts.Count == 0
                ? "No host reads this property yet: it will be stored, and nothing will draw it until a host uses it."
                : "Read by hosts: " + string.Join(", ", m.ReadByHosts) + ".";
            box.Children.Add(define);
            box.Children.Add(new TextBlock { Text = "Define on class:" });
            box.Children.Add(classChoice);
            box.Children.Add(new TextBlock
            {
                Text = hint.TrimStart() + (hint.Length > 0 ? "  " : "") + hosts,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.Parse(m.ReadByHosts.Count == 0 ? "#F9E2AF" : "#A6ADC8"))
            });
            panel.Children.Add(new Border
            {
                BorderBrush = new SolidColorBrush(Color.Parse("#313244")),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10),
                Child = box
            });
            _rows.Add((m, define, classChoice));
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel save" };
        var save = new Button { Content = "Continue saving" };
        cancel.Click += (_, _) => Close(null);
        save.Click += (_, _) => Close(_rows
            .Select(r => new DefinePropertyChoice(r.Missing, r.Define.IsChecked == true ? r.ClassChoice.SelectedItem as string : null))
            .ToList());
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);

        Content = new ScrollViewer { Content = panel };
    }
}
