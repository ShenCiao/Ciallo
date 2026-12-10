using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Ciallo.Widget;

internal static class FieldTextMetrics
{
    // A multi-line sample measures its widest line, using the same shaping as the editor.
    internal static double Width(TemplatedControl field, string samples)
    {
        var face = new Typeface(field.FontFamily, field.FontStyle, field.FontWeight, field.FontStretch);
        using var layout = new TextLayout(samples, face, field.FontSize, null,
            letterSpacing: field.LetterSpacing, fontFeatures: field.FontFeatures);
        return layout.WidthIncludingTrailingWhitespace;
    }

    internal static bool IsFontProperty(AvaloniaProperty p) =>
        p == TemplatedControl.FontFamilyProperty || p == TemplatedControl.FontSizeProperty ||
        p == TemplatedControl.FontStyleProperty || p == TemplatedControl.FontWeightProperty ||
        p == TemplatedControl.FontStretchProperty || p == TemplatedControl.LetterSpacingProperty || p == TemplatedControl.FontFeaturesProperty;
}
