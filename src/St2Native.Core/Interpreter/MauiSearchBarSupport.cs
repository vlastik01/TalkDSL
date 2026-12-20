using System.Text;

namespace St2Native.Core.Interpreter;

/// <summary>
/// ControlGallery <c>SearchBarDemoPage</c> — search declared .NET MAUI property names.
/// Live does not load Microsoft.Maui.Controls; use a curated catalog that covers the sample
/// hints (<c>Color</c>, <c>Margin</c>) and common VisualElement / View properties.
/// </summary>
internal static class MauiSearchBarSupport
{
    private static readonly Lazy<IReadOnlyList<(string DeclaringType, string PropertyName, string PropertyType)>> Catalog =
        new(BuildCatalog);

    public static string SearchProperties(string? searchText)
    {
        var q = (searchText ?? "").Trim();
        if (string.IsNullOrEmpty(q))
        {
            return "No .NET MAUI properties with the name of  were found";
        }

        var hits = Catalog.Value
            .Where(e => string.Equals(e.PropertyName, q, StringComparison.Ordinal))
            .ToList();

        if (hits.Count == 0)
        {
            return $"No .NET MAUI properties with the name of {q} were found";
        }

        var sb = new StringBuilder("The ");
        for (var i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            sb.Append($"{hit.DeclaringType} type defines a property named {q} of type {hit.PropertyType}");
            if (i < hits.Count - 1)
                sb.Append("; and the ");
        }

        sb.Append('.');
        return sb.ToString();
    }

    private static IReadOnlyList<(string DeclaringType, string PropertyName, string PropertyType)> BuildCatalog()
    {
        // Subset of Microsoft.Maui.Controls VisualElement / View / layout / shape APIs.
        return
        [
            ("VisualElement", "Margin", "Thickness"),
            ("VisualElement", "BackgroundColor", "Color"),
            ("VisualElement", "HeightRequest", "Double"),
            ("VisualElement", "WidthRequest", "Double"),
            ("VisualElement", "MinimumHeightRequest", "Double"),
            ("VisualElement", "MinimumWidthRequest", "Double"),
            ("VisualElement", "MaximumHeightRequest", "Double"),
            ("VisualElement", "MaximumWidthRequest", "Double"),
            ("VisualElement", "IsVisible", "Boolean"),
            ("VisualElement", "Opacity", "Double"),
            ("VisualElement", "Rotation", "Double"),
            ("VisualElement", "RotationX", "Double"),
            ("VisualElement", "RotationY", "Double"),
            ("VisualElement", "Scale", "Double"),
            ("VisualElement", "ScaleX", "Double"),
            ("VisualElement", "ScaleY", "Double"),
            ("VisualElement", "TranslationX", "Double"),
            ("VisualElement", "TranslationY", "Double"),
            ("VisualElement", "AnchorX", "Double"),
            ("VisualElement", "AnchorY", "Double"),
            ("VisualElement", "InputTransparent", "Boolean"),
            ("VisualElement", "ZIndex", "Int32"),
            ("VisualElement", "Shadow", "Shadow"),
            ("VisualElement", "Clip", "Geometry"),
            ("VisualElement", "FlowDirection", "FlowDirection"),
            ("View", "HorizontalOptions", "LayoutOptions"),
            ("View", "VerticalOptions", "LayoutOptions"),
            ("View", "Margin", "Thickness"),
            ("Layout", "Padding", "Thickness"),
            ("Layout", "IsClippedToBounds", "Boolean"),
            ("StackBase", "Spacing", "Double"),
            ("Grid", "RowSpacing", "Double"),
            ("Grid", "ColumnSpacing", "Double"),
            ("Label", "Text", "String"),
            ("Label", "TextColor", "Color"),
            ("Label", "FontSize", "Double"),
            ("Label", "FontFamily", "String"),
            ("Label", "CharacterSpacing", "Double"),
            ("Label", "LineHeight", "Double"),
            ("Button", "Text", "String"),
            ("Button", "TextColor", "Color"),
            ("Button", "CornerRadius", "Int32"),
            ("Button", "BorderColor", "Color"),
            ("Button", "BorderWidth", "Double"),
            ("Entry", "Text", "String"),
            ("Entry", "Placeholder", "String"),
            ("Entry", "PlaceholderColor", "Color"),
            ("Entry", "TextColor", "Color"),
            ("Entry", "IsPassword", "Boolean"),
            ("Editor", "Text", "String"),
            ("Editor", "Placeholder", "String"),
            ("Editor", "TextColor", "Color"),
            ("SearchBar", "Text", "String"),
            ("SearchBar", "Placeholder", "String"),
            ("SearchBar", "PlaceholderColor", "Color"),
            ("SearchBar", "CancelButtonColor", "Color"),
            ("BoxView", "Color", "Color"),
            ("BoxView", "CornerRadius", "CornerRadius"),
            ("Border", "Stroke", "Brush"),
            ("Border", "StrokeThickness", "Double"),
            ("Border", "BackgroundColor", "Color"),
            ("Border", "Padding", "Thickness"),
            ("Image", "Source", "ImageSource"),
            ("Image", "Aspect", "Aspect"),
            ("ImageButton", "Source", "ImageSource"),
            ("ImageButton", "CornerRadius", "Int32"),
            ("ProgressBar", "Progress", "Double"),
            ("ProgressBar", "ProgressColor", "Color"),
            ("Slider", "Value", "Double"),
            ("Slider", "Minimum", "Double"),
            ("Slider", "Maximum", "Double"),
            ("Slider", "MinimumTrackColor", "Color"),
            ("Slider", "MaximumTrackColor", "Color"),
            ("Slider", "ThumbColor", "Color"),
            ("Switch", "IsToggled", "Boolean"),
            ("Switch", "OnColor", "Color"),
            ("Switch", "ThumbColor", "Color"),
            ("CheckBox", "IsChecked", "Boolean"),
            ("CheckBox", "Color", "Color"),
            ("RadioButton", "IsChecked", "Boolean"),
            ("RadioButton", "GroupName", "String"),
            ("RadioButton", "TextColor", "Color"),
            ("Picker", "Title", "String"),
            ("Picker", "SelectedIndex", "Int32"),
            ("Picker", "SelectedItem", "Object"),
            ("DatePicker", "Date", "DateTime"),
            ("TimePicker", "Time", "TimeSpan"),
            ("Spinner", "IsRunning", "Boolean"),
            ("Spinner", "Color", "Color"),
            ("ActivityIndicator", "IsRunning", "Boolean"),
            ("ActivityIndicator", "Color", "Color"),
            ("Frame", "BorderColor", "Color"),
            ("Frame", "CornerRadius", "Single"),
            ("Frame", "HasShadow", "Boolean"),
            ("ScrollView", "Orientation", "ScrollOrientation"),
            ("ContentPage", "Title", "String"),
            ("ContentPage", "BackgroundColor", "Color"),
            ("ContentPage", "Padding", "Thickness"),
            ("Shell", "FlyoutBackgroundColor", "Color"),
            ("Shell", "FlyoutBackground", "Brush"),
            ("NavigationPage", "BarBackgroundColor", "Color"),
            ("NavigationPage", "BarTextColor", "Color"),
            ("TabbedPage", "BarBackgroundColor", "Color"),
            ("TabbedPage", "BarTextColor", "Color"),
            ("Span", "Text", "String"),
            ("Span", "TextColor", "Color"),
            ("Span", "FontSize", "Double"),
            ("Shape", "Fill", "Brush"),
            ("Shape", "Stroke", "Brush"),
            ("Shape", "StrokeThickness", "Double"),
            ("Ellipse", "Fill", "Brush"),
            ("Rectangle", "Fill", "Brush"),
            ("Path", "Data", "Geometry"),
            ("Line", "X1", "Double"),
            ("Line", "Y1", "Double"),
            ("Line", "X2", "Double"),
            ("Line", "Y2", "Double"),
            ("Polygon", "Points", "PointCollection"),
            ("Polyline", "Points", "PointCollection"),
        ];
    }
}
