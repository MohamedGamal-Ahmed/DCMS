using System.Windows;
using DCMS.WPF.Services;

namespace DCMS.WPF.Views.Dialogs;

public partial class UpdateDialog : Window
{
    // private readonly AutoUpdateService _updateService; - REMOVED
    private readonly UpdateInfo _updateInfo;

    public UpdateDialog(UpdateInfo updateInfo)
    {
        InitializeComponent();
        // _updateService = new AutoUpdateService(); - REMOVED
        _updateInfo = updateInfo;

        // Set version info
        // Set version info
        var currentVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        txtCurrentVersion.Text = currentVersion?.ToString() ?? "Unknown";
        txtNewVersion.Text = updateInfo.LatestVersion;
        txtReleaseNotes.Text = string.IsNullOrEmpty(updateInfo.ReleaseNotes) 
            ? "تحسينات وإصلاحات في هذا الإصدار" 
            : updateInfo.ReleaseNotes;
    }

    private void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_updateInfo.DownloadUrl))
        {
            MessageBox.Show("رابط التحميل غير متاح. يرجى التحميل يدوياً من GitHub.", 
                "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = _updateInfo.DownloadUrl,
                UseShellExecute = true
            };
            System.Diagnostics.Process.Start(psi);
            
            // Close app after opening download link? Or just let them update?
            // User request was "notify", so letting them download is fine.
            // But if it's mandatory (as implied by previous code), we might want to shut down.
            // For now, let's keep it open or close depending on original design.
            // Original code shutdown on exit commands.
            
            MessageBox.Show("سيتم إغلاق التطبيق الآن لتتمكن من تثبيت التحديث.", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Information);
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"حدث خطأ: {ex.Message}", 
                "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        // Just close the dialog if not mandatory? 
        // Original code: System.Windows.Application.Current.Shutdown();
        // New logic: Only notify. So maybe just Close() the dialog.
        // But App.xaml.cs calls Shutdown() if using UpdateDialog.
        // Let's assume UpdateDialog is for mandatory updates.
        System.Windows.Application.Current.Shutdown();
    }

    // Prevent closing without update
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Force app shutdown if trying to close
        System.Windows.Application.Current.Shutdown();
    }
}
