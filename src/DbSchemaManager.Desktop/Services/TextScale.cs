using Avalonia.Controls;

namespace DbSchemaManager.Desktop.Services;

/// <summary>依文字大小百分比更新字體大小資源；畫面上的字體大小一律以 DynamicResource 綁定 Fs&lt;大小&gt;。</summary>
public static class TextScale
{
    private static readonly double[] Sizes = [11, 11.5, 12, 13, 14, 16, 17, 18, 19, 26];

    public static void Apply(IResourceDictionary resources, int percent)
    {
        var scale = percent / 100.0;
        foreach (var size in Sizes)
        {
            resources["Fs" + size.ToString(System.Globalization.CultureInfo.InvariantCulture)] = size * scale;
        }

        resources["ControlContentThemeFontSize"] = 14 * scale;
        resources["ToolTipContentThemeFontSize"] = 12 * scale;
    }
}
