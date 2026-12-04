using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using St2Native.Core.Ast;

namespace SmalltalkBrowser;

public partial class MessageBrowseWindow : Window
{
    public sealed record ResultItem(MethodNode Method, string Display);

    private readonly Action<MethodNode> _navigate = _ => { };

    /// <summary>XAML / designer constructor.</summary>
    public MessageBrowseWindow()
    {
        InitializeComponent();
    }

    public MessageBrowseWindow(
        string title,
        string subtitle,
        IReadOnlyList<MethodNode> methods,
        Action<MethodNode> navigate) : this()
    {
        Title = title;
        SubtitleText.Text = subtitle;
        _navigate = navigate;

        ResultsList.ItemsSource = methods
            .Select(m => new ResultItem(
                m,
                $"{m.ClassName}{(m.IsClassSide ? " class" : "")}>>{m.Selector}"))
            .ToList();

        ResultsList.DoubleTapped += OnResultActivated;
        ResultsList.KeyDown += OnResultKeyDown;
    }

    private void OnResultKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return)
        {
            NavigateSelected();
            e.Handled = true;
        }
    }

    private void OnResultActivated(object? sender, RoutedEventArgs e) => NavigateSelected();

    private void NavigateSelected()
    {
        if (ResultsList.SelectedItem is ResultItem item)
        {
            _navigate(item.Method);
            Close();
        }
    }
}
