using SharpConsoleUI;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Parsing;
using SharpConsoleUI.Themes;

namespace Cxbooks.UI;

/// <summary>The colors of the app.</summary>
public static class Look
{
    public static readonly Color Back = Rgb(12, 15, 26);
    public static readonly Color Panel = Rgb(20, 25, 41);
    public static readonly Color Chosen = Rgb(28, 35, 58);
    public static readonly Color Field = Rgb(32, 40, 64);
    public static readonly Color Faint = Rgb(52, 61, 88);
    public static readonly Color Dim = Rgb(112, 124, 156);
    public static readonly Color Text = Rgb(176, 185, 208);
    public static readonly Color Ink = Rgb(214, 221, 238);
    public static readonly Color Dark = Rgb(18, 14, 4);
    public static readonly Color Amber = Rgb(255, 190, 80);
    public static readonly Color Cyan = Rgb(84, 210, 232);
    public static readonly Color Rose = Rgb(255, 98, 130);
    public static readonly Color Deep = Rgb(30, 90, 140);
    public static readonly Color White = Rgb(255, 255, 255);

    /// <summary>One color for each line of the X-ray.</summary>
    public static readonly Color[] Strands =
    [
        Amber, Rose, Cyan, Rgb(190, 140, 255), Rgb(110, 225, 150), Rgb(255, 140, 70), Rgb(120, 160, 255),
        Rgb(240, 220, 110), Rgb(255, 150, 200), Rgb(90, 200, 180),
    ];

    public static Color Rgb(int r, int g, int b) => new((byte)r, (byte)g, (byte)b);

    /// <summary>Markup for a text in a color. The text may have brackets of its own.</summary>
    public static string In(this string text, Color color) => $"[{color.ToMarkup()}]{MarkupParser.Escape(text)}[/]";

    /// <summary>Markup for a bold text.</summary>
    public static string Bold(this string text) => $"[bold]{MarkupParser.Escape(text)}[/]";

    /// <summary>A text that fits into a number of columns.</summary>
    public static string Cut(this string text, int columns)
    {
        if (columns < 1) return "";
        return MarkupParser.StripLength(MarkupParser.Escape(text)) <= columns || text.Length <= columns ? text : text[..(columns - 1)] + "…";
    }

    /// <summary>The theme for the dialogs.</summary>
    public static ITheme Theme() => SharpConsoleUI.Themes.Theme.From(new ModernGrayTheme()).WithName("cxbooks").With(t =>
    {
        t.PrimaryColor = Amber;
        t.WindowBackgroundColor = Panel;
        t.WindowForegroundColor = Ink;
        t.ModalBackgroundColor = Panel;
        t.ModalBorderForegroundColor = Cyan;
        t.ActiveBorderForegroundColor = Cyan;
        t.ModalTitleForegroundColor = Amber;
        t.ActiveTitleForegroundColor = Amber;
        t.SeparatorForegroundColor = Faint;
        t.ToolbarBackgroundColor = Panel;
        t.ButtonBackgroundColor = Field;
        t.ButtonForegroundColor = Ink;
        t.ButtonFocusedBackgroundColor = Amber;
        t.ButtonFocusedForegroundColor = Dark;
        t.ListBackgroundColor = Panel;
        t.ListForegroundColor = Ink;
        t.ListFocusedForegroundColor = Ink;
        t.ListSelectedBackgroundColor = Amber;
        t.ListSelectedForegroundColor = Dark;
        t.ListUnfocusedHighlightBackgroundColor = Field;
        t.ListUnfocusedHighlightForegroundColor = Ink;
        t.TreeBackgroundColor = Panel;
        t.PromptInputBackgroundColor = Field;
        t.PromptInputForegroundColor = Ink;
        t.CheckboxBackgroundColor = Panel;
        t.CheckboxForegroundColor = Ink;
        t.CheckboxCheckmarkColor = Amber;
        t.CheckboxFocusedBackgroundColor = Field;
        t.CheckboxFocusedForegroundColor = Ink;
        t.SliderTrackColor = Faint;
        t.SliderFilledTrackColor = Cyan;
        t.SliderThumbColor = Ink;
        t.SliderFocusedThumbColor = Amber;
        t.ScrollbarThumbColor = Cyan;
        t.ScrollbarTrackColor = Faint;
    }).Build();
}
