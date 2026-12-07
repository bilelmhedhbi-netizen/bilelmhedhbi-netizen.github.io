namespace MedicalAppMobile;

// Couleurs de l'application de bureau (theme sombre vert)
public static class Theme
{
    public static readonly Color Bg = Color.FromArgb("#091113");
    public static readonly Color Surface = Color.FromArgb("#111E21");
    public static readonly Color Input = Color.FromArgb("#16272A");
    public static readonly Color Border = Color.FromArgb("#25393C");
    public static readonly Color Text = Color.FromArgb("#EEF5F3");
    public static readonly Color Muted = Color.FromArgb("#93ABA7");
    public static readonly Color Accent = Color.FromArgb("#4FC495");
    public static readonly Color AccentDark = Color.FromArgb("#06120D");
    public static readonly Color Visit = Color.FromArgb("#F08A24");
    public static readonly Color Selected = Color.FromArgb("#183A31");
    public static readonly Color Warn = Color.FromArgb("#F2B866");
    public static readonly Color Error = Color.FromArgb("#EF7680");

    public static ResourceDictionary Build()
    {
        var rd = new ResourceDictionary();
        rd.Add(new Style(typeof(ContentPage)) { Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Bg } } });
        rd.Add(new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = Text }, new Setter { Property = Label.FontSizeProperty, Value = 15d } } });
        return rd;
    }

    public static Label L(string text, double size = 15, Color? color = null, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        TextColor = color ?? Text,
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        LineBreakMode = LineBreakMode.WordWrap
    };

    public static Border Card(View content, Color? stroke = null) => new()
    {
        Content = content,
        BackgroundColor = Surface,
        Stroke = stroke ?? Border,
        StrokeThickness = 1,
        Padding = new Thickness(14, 12),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }
    };

    public static Border Chip(string text, Color color) => new()
    {
        Content = new Label { Text = text, FontSize = 12, TextColor = color, FontAttributes = FontAttributes.Bold },
        Stroke = color,
        StrokeThickness = 1,
        Padding = new Thickness(8, 3),
        BackgroundColor = Colors.Transparent,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 4 }
    };
}
