using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace SLLM.Cli.Rendering;

internal static class TuiTheme
{
    internal static readonly Color Background = new("#111113");
    internal static readonly Color Surface = new("#1B1B1F");
    internal static readonly Color Selection = new("#302124");
    internal static readonly Color Separator = new("#29292F");
    internal static readonly Color Accent = new("#BD4848");
    internal static readonly Color FocusedAccent = new("#D65B5B");
    internal static readonly Color Text = new("#D4D4D8");
    internal static readonly Color Secondary = new("#85858D");
    internal static readonly Color Muted = new("#686870");
    internal static readonly Color Success = new("#82A58E");
    internal static readonly Color DiffAdded = new("#72D68B");
    internal static readonly Color DiffRemoved = new("#F67878");
    internal static readonly Color Warning = new("#C9A45C");

    internal static Attribute Ink(Color foreground, TextStyle style = TextStyle.None)
        => new(foreground, Background, style);

    internal static void Apply(View view, Color background, Color? foreground = null, bool control = false)
    {
        var normal = new Attribute(foreground ?? Text, background);
        var selected = new Attribute(Text, Selection);
        var hot = new Attribute(FocusedAccent, Selection);
        var scheme = new Scheme(normal)
        {
            Normal = normal,
            HotNormal = new(Accent, background),
            Focus = control ? selected : normal,
            HotFocus = control ? hot : new(FocusedAccent, background),
            Active = selected,
            HotActive = hot,
            Highlight = selected,
            Editable = normal,
            ReadOnly = normal,
            Disabled = new(Muted, background)
        };
        view.SetScheme(scheme);
    }
}