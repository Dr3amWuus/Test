using System.Diagnostics;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RigCheck.Core;

namespace RigCheck.UI;

/// <summary>What the user chose: sections switched off and the earlier run to compare with (or null).</summary>
public sealed record ReportChoice(HashSet<string> Excluded, RunSummary? Compare);

/// <summary>
/// "PDF-Bericht – Inhalt wählen": the user picks the sections of the report, can look at a preview in the
/// browser and then creates the PDF. Returns the excluded section keys, or null if cancelled.
/// </summary>
public sealed class ReportDialog : Window
{
    private readonly Dictionary<string, CheckBox> _boxes = new();
    private readonly Func<ReportChoice, string>? _buildHtml;
    private readonly ComboBox _compare;
    private readonly List<RunSummary> _earlier;
    private readonly TextBlock _info = new() { FontSize = 11.5, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap };

    /// <summary>Sections a customer usually needs (button "Nur das Wichtigste").</summary>
    private static readonly string[] Essentials = { "assessment", "compare", "inventory", "system", "drives", "drivers", "crashes", "overview", "perf", "charts" };

    public ReportDialog(ICollection<string> excluded, Func<ReportChoice, string>? buildHtml, List<RunSummary> earlier, string? preselectId = null)
    {
        _buildHtml = buildHtml;
        _earlier = earlier;
        Title = "PDF-Bericht – Inhalt wählen";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.Bg;

        var list = new StackPanel { Spacing = 2 };
        foreach (var (key, label, hint) in Report.Sections)
        {
            var box = new CheckBox
            {
                IsChecked = !excluded.Contains(key),
                Content = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text },
                        new TextBlock { Text = hint, FontSize = 11.5, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap },
                    },
                },
            };
            _boxes[key] = box;
            list.Children.Add(box);
        }

        Button Btn(string text, Action click, bool primary = false)
        {
            var b = new Button { Content = text, Padding = new Thickness(14, 6), FontSize = 12.5 };
            if (primary) { b.Background = Palette.GreenDark; b.Foreground = Brushes.White; b.FontWeight = FontWeight.SemiBold; }
            b.Click += (_, _) => click();
            return b;
        }

        var quick = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children =
            {
                Btn("Alles", () => Set(_ => true)),
                Btn("Nur das Wichtigste", () => Set(k => Essentials.Contains(k))),
                Btn("Nichts", () => Set(_ => false)),
            },
        };

        // before / after: earlier runs of this PC
        _compare = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12.5 };
        _compare.Items.Add("Kein Vergleich");
        foreach (var e in earlier) _compare.Items.Add("Vorher: " + e.Label);
        _compare.SelectedIndex = preselectId != null && earlier.FindIndex(e => e.Id == preselectId) is int pi and >= 0 ? pi + 1 : 0;
        var compareBox = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Vorher / Nachher – vergleichen mit einem früheren Test dieses PCs:", FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text },
                earlier.Count > 0 ? _compare : new TextBlock
                {
                    Text = "Noch kein früherer Test dieses PCs gespeichert (ab Version 5 wird jeder Test für den Vergleich aufbewahrt).",
                    FontSize = 11.5, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap,
                },
            },
        };

        var preview = Btn("Vorschau im Browser", Preview);
        preview.IsEnabled = buildHtml != null;
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 8 };
        var cancel = Btn("Abbrechen", () => Close(null));
        var create = Btn("PDF erstellen", () => Close(Choice()), primary: true);
        bottom.Children.Add(preview);
        Grid.SetColumn(cancel, 2); bottom.Children.Add(cancel);
        Grid.SetColumn(create, 3); bottom.Children.Add(create);

        Content = new Border
        {
            Padding = new Thickness(22, 18),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Was soll in den Bericht?", FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text },
                    new TextBlock
                    {
                        Text = "Immer enthalten: Kopf mit Gesamtergebnis (Ampel), die Kennwerte und – falls ausgefüllt – Kunde und Notizen. " +
                               "Die Auswahl wird gespeichert und auch für den automatischen Bericht nach Testende verwendet.",
                        FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap,
                    },
                    compareBox,
                    quick,
                    new Border
                    {
                        Background = Palette.Card, BorderBrush = Palette.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8),
                        Child = new ScrollViewer { Content = list, MaxHeight = 430 },
                    },
                    _info,
                    bottom,
                },
            },
        };
    }

    private void Set(Func<string, bool> on)
    {
        foreach (var (k, b) in _boxes) b.IsChecked = on(k);
    }

    public HashSet<string> Excluded() => _boxes.Where(b => b.Value.IsChecked != true).Select(b => b.Key).ToHashSet();

    public ReportChoice Choice() => new(Excluded(), _compare.SelectedIndex > 0 ? _earlier[_compare.SelectedIndex - 1] : null);

    private void Preview()
    {
        if (_buildHtml == null) return;
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "RigCheck-Berichtsvorschau.html");
            File.WriteAllText(path, _buildHtml(Choice()), Encoding.UTF8);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            _info.Text = "Vorschau im Browser geöffnet – Auswahl ändern und erneut auf „Vorschau“ klicken, bis es passt.";
        }
        catch (Exception ex) { _info.Text = "Vorschau konnte nicht geöffnet werden: " + ex.Message; }
    }
}
