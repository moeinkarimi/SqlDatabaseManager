using System.Windows;
using System.Windows.Controls;
using SqlDatabaseManager.Models;

namespace SqlDatabaseManager;

public partial class BackupSettingsWindow : Window
{
    public BackupOptions Options { get; private set; }

    public BackupSettingsWindow(BackupOptions options)
    {
        Options = options;
        InitializeComponent();
        CompressionOption.IsChecked = options.Compression;
        ChecksumOption.IsChecked = options.Checksum;
        CopyOnlyOption.IsChecked = options.CopyOnly;
        VerifyOption.IsChecked = options.Verify;
        TypePicker.SelectedValue = options.Type;
    }

    private void BackupTypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0 || e.AddedItems[0] is not ComboBoxItem { Tag: BackupType type })
            return;

        CopyOnlyOption.Visibility = type == BackupType.Differential ? Visibility.Collapsed : Visibility.Visible;
        TypeDetails.Text = type switch
        {
            BackupType.Differential => "Requires an existing regular full backup. Copy-only is unavailable.",
            BackupType.TransactionLog => "Requires the Full or Bulk-logged recovery model and a valid backup chain.",
            _ => "Backs up the entire database."
        };
    }

    private void SaveSettings(object sender, RoutedEventArgs e)
    {
        Options = new((BackupType)TypePicker.SelectedValue, CompressionOption.IsChecked == true,
            ChecksumOption.IsChecked == true, CopyOnlyOption.IsChecked == true, VerifyOption.IsChecked == true);
        DialogResult = true;
    }
}
