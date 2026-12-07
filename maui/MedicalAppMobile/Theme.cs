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

    public static readonly Color VisitSoft = Color.FromArgb("#F7C996");
    public static readonly Color Esp = Color.FromArgb("#4FC495");
    public static readonly Color Remb = Color.FromArgb("#5B9BD5");
    public static readonly Color Distance = Color.FromArgb("#8DB8DE");
    public static readonly Color Ctrl = Color.FromArgb("#B9ADE6");

    public static Button Btn(string text, Action onClick, Color? bg = null, Color? fg = null, double size = 14)
    {
        var b = new Button
        {
            Text = text, FontSize = size, CornerRadius = 6, Padding = new Thickness(12, 8), MinimumHeightRequest = 40,
            BackgroundColor = bg ?? Input, TextColor = fg ?? Text, BorderColor = Border, BorderWidth = bg == null ? 1 : 0
        };
        b.Clicked += (_, _) => onClick();
        return b;
    }

    public static Button Primary(string text, Action onClick) => Btn(text, onClick, Accent, AccentDark);
    public static Button Danger(string text, Action onClick) => Btn(text, onClick, Colors.Transparent, Error, 13);

    public static Entry E(string? text, string placeholder = "", Keyboard? kb = null) => new()
    {
        Text = text ?? "", Placeholder = placeholder, Keyboard = kb ?? Keyboard.Text, FontSize = 15,
        TextColor = Text, PlaceholderColor = Muted, BackgroundColor = Input
    };

    public static Editor Ed(string? text, double minHeight = 120) => new()
    {
        Text = text ?? "", FontSize = 15, TextColor = Text, BackgroundColor = Input, AutoSize = EditorAutoSizeOption.TextChanges,
        MinimumHeightRequest = minHeight, Keyboard = Keyboard.Create(KeyboardFlags.CapitalizeSentence | KeyboardFlags.Spellcheck)
    };

    public static DatePicker Date(DateTime value) => new() { Date = value, Format = "dd/MM/yyyy", TextColor = Text, BackgroundColor = Input, FontSize = 15 };

    public static View Field(string label, View v) => new VerticalStackLayout { Spacing = 3, Children = { L(label, 12, Muted, true), v } };

    // Case a cocher avec libelle cliquable
    public static View Check(string text, bool on, out CheckBox cb, Color? color = null)
    {
        var box = new CheckBox { IsChecked = on, Color = color ?? Accent, VerticalOptions = LayoutOptions.Center };
        var lab = L(text, 15);
        lab.VerticalOptions = LayoutOptions.Center;
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => box.IsChecked = !box.IsChecked;
        lab.GestureRecognizers.Add(tap);
        cb = box;
        return new HorizontalStackLayout { Spacing = 2, Children = { box, lab } };
    }

    public static Grid Cols(double spacing, params View[] views)
    {
        var g = new Grid { ColumnSpacing = spacing };
        for (int i = 0; i < views.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            g.Add(views[i], i, 0);
        }
        return g;
    }

    // Boutons de choix (un seul actif)
    public static View Seg(string[] names, int selected, Action<int> onPick, Color? on = null)
    {
        var views = new View[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            int k = i;
            bool sel = i == selected;
            var b = Btn(names[i], () => onPick(k), sel ? (on ?? Accent) : Input, sel ? AccentDark : Text, 13);
            b.Padding = new Thickness(4, 6);
            views[i] = b;
        }
        return Cols(6, views);
    }

    public static Border Pill(string text, Color color, Action? onTap = null, bool filled = false)
    {
        var b = new Border
        {
            Content = new Label { Text = text, FontSize = 12, TextColor = filled ? AccentDark : color, FontAttributes = FontAttributes.Bold },
            Stroke = color, StrokeThickness = 1, Padding = new Thickness(9, 4), BackgroundColor = filled ? color : Colors.Transparent,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, VerticalOptions = LayoutOptions.Center
        };
        if (onTap != null)
        {
            var t = new TapGestureRecognizer();
            t.Tapped += (_, _) => onTap();
            b.GestureRecognizers.Add(t);
        }
        return b;
    }

    public static void OnTap(View v, Action a)
    {
        var t = new TapGestureRecognizer();
        t.Tapped += (_, _) => a();
        v.GestureRecognizers.Add(t);
    }

    public static Label Group(string text) => new() { Text = text, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Muted, Margin = new Thickness(2, 10, 0, 2) };

    public static NavigationPage Nav(Page root, string title, string icon) => new(root) { Title = title, IconImageSource = icon, BarBackgroundColor = Surface, BarTextColor = Text };
}
