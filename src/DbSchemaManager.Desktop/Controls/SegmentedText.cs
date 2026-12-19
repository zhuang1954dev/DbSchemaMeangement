using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.Controls;

/// <summary>以等寬字型顯示一行文字，<see cref="TextSegment.Highlight"/> 的部分加上底色；不折行。</summary>
public sealed class SegmentedText : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<TextSegment>?> SegmentsProperty =
        AvaloniaProperty.Register<SegmentedText, IReadOnlyList<TextSegment>?>(nameof(Segments));

    public static readonly StyledProperty<IBrush?> HighlightBrushProperty =
        AvaloniaProperty.Register<SegmentedText, IBrush?>(nameof(HighlightBrush));

    static SegmentedText()
    {
        SegmentsProperty.Changed.AddClassHandler<SegmentedText>((t, _) => t.Rebuild());
        HighlightBrushProperty.Changed.AddClassHandler<SegmentedText>((t, _) => t.Rebuild());
    }

    public SegmentedText()
    {
        FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, monospace");
        FontSize = 12;
        TextWrapping = TextWrapping.NoWrap;
    }

    public IReadOnlyList<TextSegment>? Segments
    {
        get => GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public IBrush? HighlightBrush
    {
        get => GetValue(HighlightBrushProperty);
        set => SetValue(HighlightBrushProperty, value);
    }

    private void Rebuild()
    {
        Inlines ??= new InlineCollection();
        Inlines.Clear();
        foreach (var segment in Segments ?? [])
        {
            var run = new Run(segment.Text);
            if (segment.Highlight)
            {
                run.Background = HighlightBrush;
            }

            Inlines.Add(run);
        }
    }
}
