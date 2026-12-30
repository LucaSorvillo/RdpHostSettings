using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace RdpHostSettings.Controls;

/// <summary>"Prima", freccia e "dopo": colonne uguali in tutte le righe, più strette solo se manca lo spazio.</summary>
public sealed partial class BeforeAfterPanel : Panel
{
    private const double MaxColumnWidth = 190;
    private const double ArrowWidth = 36;

    protected override Size MeasureOverride(Size availableSize)
    {
        var column = ColumnWidth(availableSize.Width);
        var height = 0.0;
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(i == 1 ? ArrowWidth : column, availableSize.Height));
            height = Math.Max(height, Children[i].DesiredSize.Height);
        }

        return new Size((2 * column) + ArrowWidth, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var column = ColumnWidth(finalSize.Width);
        var x = 0.0;
        for (var i = 0; i < Children.Count; i++)
        {
            var width = i == 1 ? ArrowWidth : column;
            Children[i].Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width;
        }

        return finalSize;
    }

    private static double ColumnWidth(double available) => Math.Clamp((available - ArrowWidth) / 2, 0, MaxColumnWidth);
}
