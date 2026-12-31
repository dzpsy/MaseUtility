using System.Windows;
using System.Windows.Controls;

namespace Win11GamingOptimizer.Controls;

public class BentoTwoColumnPanel : Panel
{
    public static readonly DependencyProperty ColumnGapProperty =
        DependencyProperty.Register(nameof(ColumnGap), typeof(double), typeof(BentoTwoColumnPanel),
            new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty RowGapProperty =
        DependencyProperty.Register(nameof(RowGap), typeof(double), typeof(BentoTwoColumnPanel),
            new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double ColumnGap
    {
        get => (double)GetValue(ColumnGapProperty);
        set => SetValue(ColumnGapProperty, value);
    }

    public double RowGap
    {
        get => (double)GetValue(RowGapProperty);
        set => SetValue(RowGapProperty, value);
    }

    private static int GetColumnCount(double width)
    {
        if (width >= 1450) return 3;
        if (width >= 680) return 2;
        return 1;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int count = InternalChildren.Count;
        if (count == 0) return new Size(0, 0);

        double width = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        int cols = GetColumnCount(width);
        double totalGap = ColumnGap * (cols - 1);
        double colWidth = Math.Max(220, (width - totalGap) / cols);

        double totalHeight = 0;
        for (int i = 0; i < count; i += cols)
        {
            double rowH = 0;
            for (int c = 0; c < cols && i + c < count; c++)
            {
                var child = InternalChildren[i + c];
                child.Measure(new Size(colWidth, double.PositiveInfinity));
                rowH = Math.Max(rowH, child.DesiredSize.Height);
            }

            totalHeight += rowH;
            if (i + cols < count) totalHeight += RowGap;
        }

        return new Size(width, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int count = InternalChildren.Count;
        if (count == 0) return finalSize;

        int cols = GetColumnCount(finalSize.Width);
        double totalGap = ColumnGap * (cols - 1);
        double colWidth = Math.Max(220, (finalSize.Width - totalGap) / cols);

        double y = 0;
        for (int i = 0; i < count; i += cols)
        {
            double rowH = 0;
            for (int c = 0; c < cols && i + c < count; c++)
            {
                rowH = Math.Max(rowH, InternalChildren[i + c].DesiredSize.Height);
            }

            for (int c = 0; c < cols && i + c < count; c++)
            {
                double x = c * (colWidth + ColumnGap);
                InternalChildren[i + c].Arrange(new Rect(x, y, colWidth, rowH));
            }

            y += rowH + RowGap;
        }

        return finalSize;
    }
}
