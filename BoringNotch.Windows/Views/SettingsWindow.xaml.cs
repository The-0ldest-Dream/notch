using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace BoringNotch;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly ShelfService _shelf;
    private readonly FrameworkElement[] _panels;

    internal SettingsWindow(AppSettings settings, ShelfService shelf)
    {
        InitializeComponent();
        _settings = settings;
        _shelf = shelf;
        DataContext = settings;

        _panels = new FrameworkElement[]
        {
            PanelGeneral, PanelAppearance, PanelMedia, PanelBattery, PanelShelf, PanelCalendar, PanelAbout
        };

        foreach (ComboBoxItem item in HideCombo.Items)
            if ((string)item.Tag == settings.HideInFullscreen.ToString())
                HideCombo.SelectedItem = item;

        FolderText.Text = Logger.Folder;
    }

    private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_panels == null) return;
        for (int i = 0; i < _panels.Length; i++)
            _panels[i].Visibility = i == Nav.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HideCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_settings == null) return;
        if (HideCombo.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<HideNotchOption>((string)item.Tag, out var option))
        {
            _settings.HideInFullscreen = option;
        }
    }

    private void ClearShelf_Click(object sender, RoutedEventArgs e) => _shelf.Clear();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Logger.Folder) { UseShellExecute = true }); }
        catch (Exception ex) { Logger.Log(ex, "Open folder"); }
    }

    // closing the window just hides it, so it can be re-opened instantly
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!App.Current.IsExiting)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }
}
