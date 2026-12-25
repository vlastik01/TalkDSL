using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using St2Native.Core.Interpreter;

namespace TalkDSL.Studio;

/// <summary>
/// HOST_PARITY: TabBarSelectionSlide — MAUI Mac Catalyst floating capsule: selection thumb and
/// outer chrome both morph like Liquid Glass water (leading edge races, trailing edge lags; bar flexes).
/// Dock <c>#bottom</c> under <c>fillHeight:</c>.
/// </summary>
internal sealed class LiveTabBarControl : Border
{
    private static readonly TimeSpan LiquidDuration = TimeSpan.FromMilliseconds(280);
    private const double TabSlotWidth = 76;
    private const double StretchFactor = 0.62;
    /// <summary>How far the outer capsule flexes horizontally mid-hop (MAUI floating bar jelly).</summary>
    private const double ChromeFlexX = 0.055;
    /// <summary>Vertical squash of the outer capsule at peak stretch.</summary>
    private const double ChromeFlexY = 0.045;
    /// <summary>Extra padding the chrome gains mid-hop so the capsule visibly swells.</summary>
    private const double ChromePadBoost = 5.0;
    /// <summary>Nudge the selection bubble up inside the capsule (MAUI lens sits slightly high).</summary>
    private const double ThumbLift = 3.0;

    private static readonly IBrush ChromeFill = new SolidColorBrush(Color.Parse("#F5F3F9"));
    private static readonly IBrush ThumbFill = new SolidColorBrush(Color.Parse("#E4E1EB"));
    private static readonly Color LabelColor = Color.Parse("#17151F");
    private static readonly Thickness ChromePadRest = new(8, 6, 8, 6);

    private readonly Border _chrome = new()
    {
        Background = ChromeFill,
        CornerRadius = new CornerRadius(32),
        BorderBrush = new SolidColorBrush(Color.Parse("#E3E0EC")),
        BorderThickness = new Thickness(1),
        Padding = ChromePadRest,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        BoxShadow = BoxShadows.Parse("0 2 10 0 #12000000"),
        RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
    };

    private readonly ScaleTransform _chromeScale = new(1, 1);
    private readonly TranslateTransform _chromeTx = new();

    private readonly Canvas _layer = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        ClipToBounds = true,
        MinHeight = 54
    };

    private readonly Border _thumb = new()
    {
        CornerRadius = new CornerRadius(26),
        Background = ThumbFill,
        IsHitTestVisible = false
    };

    private readonly Grid _row = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        ColumnDefinitions = new ColumnDefinitions()
    };

    private readonly TranslateTransform _thumbTx = new();
    private DispatcherTimer? _liquidTimer;
    private int _selectedIndex;
    private int _fromIndex = -1;
    private int _itemCount;
    private bool _pendingSlide;
    private bool _slideRunning;
    private double _thumbBaseW = 70;
    private double _thumbBaseH = 52;

    public LiveTabBarControl()
    {
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(14, 8, 14, 14);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        _chrome.RenderTransform = new TransformGroup
        {
            Children = { _chromeScale, _chromeTx }
        };
        _thumb.RenderTransform = _thumbTx;
        _layer.Children.Add(_thumb);
        _layer.Children.Add(_row);
        _chrome.Child = _layer;
        Child = _chrome;
        LayoutUpdated += OnLayoutUpdated;
    }

    /// <param name="previousIndex">Index before this rebuild (−1 = no slide).</param>
    public void Bind(
        IReadOnlyList<object?> items,
        string selectedName,
        Color selectedColor,
        Color unselectedColor,
        StBlock? onSelect,
        string circleGlyph,
        int previousIndex,
        FontFamily? iconFont = null,
        FontFamily? labelFont = null)
    {
        _itemCount = items.Count;
        _row.ColumnDefinitions.Clear();
        _row.Children.Clear();

        for (var i = 0; i < items.Count; i++)
            _row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(TabSlotWidth)));

        var selectedIdx = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var name = TabName(items[i]);
            if (string.Equals(name, selectedName, StringComparison.Ordinal))
                selectedIdx = i;
        }

        var clusterW = Math.Max(TabSlotWidth, items.Count * TabSlotWidth);
        _layer.Width = clusterW;
        _row.Width = clusterW;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var name = TabName(item);
            var selected = i == selectedIdx;
            var iconColor = selected ? selectedColor : unselectedColor;
            var cell = BuildTabCell(name, iconColor, LabelColor, circleGlyph, iconFont, labelFont);
            var captured = item;
            cell.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed)
                    onSelect?.Value(captured);
            };
            Grid.SetColumn(cell, i);
            _row.Children.Add(cell);
        }

        _fromIndex = previousIndex;
        _selectedIndex = selectedIdx;
        _pendingSlide = previousIndex >= 0 && previousIndex != selectedIdx && previousIndex < items.Count;
        InvalidateArrange();
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_itemCount <= 0 || _layer.Bounds.Width <= 1)
            return;

        var cellW = TabSlotWidth;
        _thumbBaseW = Math.Max(56, cellW - 6);
        _thumbBaseH = Math.Max(48, _row.Bounds.Height > 0 ? _row.Bounds.Height : 52);

        var targetX = (_selectedIndex + 0.5) * cellW - _thumbBaseW / 2.0;
        Canvas.SetTop(_thumb, ThumbTop(_thumbBaseH));
        Canvas.SetLeft(_thumb, 0);

        if (_pendingSlide && _fromIndex >= 0)
        {
            _pendingSlide = false;
            var fromX = (_fromIndex + 0.5) * cellW - _thumbBaseW / 2.0;
            StartLiquidMorph(fromX, targetX);
            return;
        }

        if (_slideRunning)
            return;

        ResetChromePose();
        _thumb.Width = _thumbBaseW;
        _thumb.Height = _thumbBaseH;
        _thumbTx.X = targetX;
    }

    /// <summary>
    /// MAUI / UITabBar Liquid Glass: selection pill + floating capsule both flex like water —
    /// leading edge races, trailing edge lags; the outer bar swells and leans with the hop.
    /// </summary>
    private void StartLiquidMorph(double fromX, double toX)
    {
        _liquidTimer?.Stop();
        _slideRunning = true;

        var baseW = _thumbBaseW;
        var baseH = _thumbBaseH;
        var fromLeft = fromX;
        var fromRight = fromX + baseW;
        var toLeft = toX;
        var toRight = toX + baseW;
        var movingRight = toX >= fromX;
        var dir = movingRight ? 1.0 : -1.0;
        var distance = Math.Abs(toX - fromX);
        var started = DateTime.UtcNow;

        _thumb.Width = baseW;
        _thumb.Height = baseH;
        _thumbTx.X = fromX;
        ResetChromePose();

        _liquidTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _liquidTimer.Tick += (_, _) =>
        {
            var elapsed = DateTime.UtcNow - started;
            var t = Math.Clamp(elapsed.TotalMilliseconds / LiquidDuration.TotalMilliseconds, 0, 1);
            var wave = Math.Sin(Math.PI * t); // 0→1→0 envelope

            // Asymmetric easings: lead races out, trail catches up (water blob).
            var leadT = EaseOutCubic(t);
            var trailT = EaseInCubic(t);

            double left;
            double right;
            if (movingRight)
            {
                left = Lerp(fromLeft, toLeft, trailT);
                right = Lerp(fromRight, toRight, leadT);
            }
            else
            {
                left = Lerp(fromLeft, toLeft, leadT);
                right = Lerp(fromRight, toRight, trailT);
            }

            var midBoost = wave * distance * StretchFactor * 0.35;
            var width = Math.Max(baseW * 0.85, right - left + midBoost);
            var center = (left + right) / 2.0;
            var x = center - width / 2.0;
            var squash = 1.0 - 0.1 * wave;

            _thumb.Width = width;
            _thumb.Height = baseH * squash;
            _thumbTx.X = x;
            Canvas.SetTop(_thumb, ThumbTop(_thumb.Height));

            // Outer capsule flexes with the hop (MAUI floating Liquid Glass bar).
            // Stretch along travel, squash vertically, lean toward the destination, swell padding.
            var flex = wave;
            _chromeScale.ScaleX = 1.0 + ChromeFlexX * flex;
            _chromeScale.ScaleY = 1.0 - ChromeFlexY * flex;
            _chromeTx.X = dir * Math.Min(10.0, distance * 0.08) * flex;
            var pad = ChromePadBoost * flex;
            _chrome.Padding = new Thickness(
                ChromePadRest.Left + (movingRight ? pad * 0.35 : pad),
                ChromePadRest.Top + pad * 0.35,
                ChromePadRest.Right + (movingRight ? pad : pad * 0.35),
                ChromePadRest.Bottom + pad * 0.35);
            // Softer shadow at peak swell so the bar feels lifted.
            var shadowBlur = 10 + 6 * flex;
            var shadowY = 2 + 2 * flex;
            _chrome.BoxShadow = BoxShadows.Parse($"0 {shadowY:0.#} {shadowBlur:0.#} 0 #18000000");

            if (t >= 1.0)
            {
                _liquidTimer.Stop();
                _liquidTimer = null;
                _thumb.Width = baseW;
                _thumb.Height = baseH;
                _thumbTx.X = toX;
                Canvas.SetTop(_thumb, ThumbTop(baseH));
                ResetChromePose();
                _slideRunning = false;
            }
        };
        _liquidTimer.Start();
    }

    private double ThumbTop(double thumbHeight) =>
        Math.Max(0, (_layer.Bounds.Height - thumbHeight) / 2.0 - ThumbLift);

    private void ResetChromePose()
    {
        _chromeScale.ScaleX = 1;
        _chromeScale.ScaleY = 1;
        _chromeTx.X = 0;
        _chromeTx.Y = 0;
        _chrome.Padding = ChromePadRest;
        _chrome.BoxShadow = BoxShadows.Parse("0 2 10 0 #12000000");
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double EaseOutCubic(double t)
    {
        var u = 1.0 - t;
        return 1.0 - u * u * u;
    }

    private static double EaseInCubic(double t) => t * t * t;

    private static Control BuildTabCell(
        string name,
        Color iconColor,
        Color labelColor,
        string glyph,
        FontFamily? iconFont,
        FontFamily? labelFont)
    {
        var iconBrush = new SolidColorBrush(iconColor);
        var labelBrush = new SolidColorBrush(labelColor);
        Control icon;
        if (iconFont is not null)
        {
            icon = new TextBlock
            {
                Text = glyph,
                FontSize = 22,
                FontFamily = iconFont,
                Foreground = iconBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
        }
        else
        {
            icon = new Avalonia.Controls.Shapes.Ellipse
            {
                Width = 20,
                Height = 20,
                Fill = iconBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            };
        }

        var label = new TextBlock
        {
            Text = name,
            FontSize = 11,
            FontFamily = labelFont ?? FontFamily.Default,
            FontWeight = FontWeight.SemiBold,
            Foreground = labelBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center
        };
        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Children = { icon, label }
        };
        return new Border
        {
            Background = Brushes.Transparent,
            Width = TabSlotWidth,
            Padding = new Thickness(4, 4),
            Child = stack,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
    }

    private static string TabName(object? item)
    {
        if (item is Dictionary<object, object?> dict)
        {
            foreach (var key in new object[] { new StSymbol("name"), "name", "Name" })
            {
                if (dict.TryGetValue(key, out var v) && v is not null)
                    return v.ToString() ?? "";
            }
        }

        return item?.ToString() ?? "";
    }
}
