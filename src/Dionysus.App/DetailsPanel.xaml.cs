// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Dionysus.App;

// A long text (like everything a build did) behind a header. Only the header shows until it is clicked. The icon next to it
// copies the whole text.
public partial class DetailsPanel : UserControl
{
    private string _plainText = ""; // what the icon copies

    public DetailsPanel()
    {
        InitializeComponent();
    }

    // Puts in a new text, closed again
    public void Show(string header, string text)
    {
        HeaderText.Text = header;
        _plainText = text;
        DetailsText.Inlines.Clear();
        if (text.Length > 0)
        {
            DetailsText.Inlines.Add(new Run(text));
        }
        DetailsExpander.IsExpanded = false;
        Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // The same for a text in sections: each has its name in bold, one line per entry and an empty line after it
    public void Show(string header, IEnumerable<KeyValuePair<string, List<string>>> sections)
    {
        Show(header, "");
        var plain = new List<string> { header };
        bool first = true;
        foreach (var (name, entries) in sections)
        {
            if (!first)
            {
                DetailsText.Inlines.Add(new LineBreak());
                DetailsText.Inlines.Add(new LineBreak());
            }
            first = false;
            DetailsText.Inlines.Add(new Bold(new Run(name)));
            plain.Add("");
            plain.Add(name);
            plain.AddRange(entries);
            foreach (string entry in entries)
            {
                DetailsText.Inlines.Add(new LineBreak());
                DetailsText.Inlines.Add(new Run(entry));
            }
            Visibility = Visibility.Visible;
        }
        _plainText = string.Join(Environment.NewLine, plain);
    }

    // The icon turns into a check mark for a moment. It stays as it is if another program is using the clipboard
    private async void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_plainText);
        }
        catch (Exception)
        {
            return;
        }
        CopyIcon.Symbol = Wpf.Ui.Controls.SymbolRegular.Checkmark24;
        await Task.Delay(1500);
        CopyIcon.Symbol = Wpf.Ui.Controls.SymbolRegular.Copy24;
    }
}
