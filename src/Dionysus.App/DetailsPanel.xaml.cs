// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Controls;

namespace Dionysus.App;

// A long text (everything a build did) behind a header. Only the header shows until it is clicked.
public partial class DetailsPanel : UserControl
{
    public DetailsPanel()
    {
        InitializeComponent();
    }

    // Puts in a new text, closed again
    public void Show(string header, string text)
    {
        DetailsExpander.Header = header;
        DetailsText.Text = text;
        DetailsExpander.IsExpanded = false;
        Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
