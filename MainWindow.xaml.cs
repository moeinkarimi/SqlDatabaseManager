using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using SqlDatabaseManager.ViewModels;
namespace SqlDatabaseManager;
public partial class MainWindow : Window
{
    private readonly MainViewModel vm;
    public MainWindow()
    {
        InitializeComponent();
        vm = new MainViewModel
        {
            ReadPassword = () => SqlPassword.Password,
            ReadConnectionString = () => SqlConnectionString.Password
        };
        DataContext=vm;
        Closing+=OnClosing;
    }
    private void OpenBackupSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new BackupSettingsWindow(vm.ManualBackupOptions) { Owner = this };
        if (dialog.ShowDialog() == true)
            vm.ManualBackupOptions = dialog.Options;
    }

    private void LogChanged(object sender,TextChangedEventArgs e) { if(sender is TextBox box)box.ScrollToEnd(); }
    private void OnClosing(object? sender,CancelEventArgs e)
    {
        if(vm.Busy){e.Cancel=true;MessageBox.Show("An operation is running. Wait for it to finish, or stop after the current database.","Operation in progress");}
    }
}
