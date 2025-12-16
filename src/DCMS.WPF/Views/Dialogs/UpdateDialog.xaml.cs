using System.Windows;
using DCMS.WPF.Services;

namespace DCMS.WPF.Views.Dialogs;

public partial class UpdateDialog : Window
{
    private readonly AutoUpdateService _updateService;
    private readonly UpdateInfo _updateInfo;

    public UpdateDialog(UpdateInfo updateInfo)
    {
        InitializeComponent();
        _updateService = new AutoUpdateService();
        _updateInfo = updateInfo;

        // Set version info
        txtCurrentVersion.Text = updateInfo.CurrentVersion.ToString();
        txtNewVersion.Text = updateInfo.LatestVersion.ToString();
        txtReleaseNotes.Text = string.IsNullOrEmpty(updateInfo.ReleaseNotes) 
            ? "تحسينات وإصلاحات في هذا الإصدار" 
            : updateInfo.ReleaseNotes;
    }

    private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_updateInfo.DownloadUrl))
        {
            MessageBox.Show("رابط التحميل غير متاح. يرجى التحميل يدوياً من GitHub.", 
                "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        try
        {
            // Disable buttons
            btnUpdate.IsEnabled = false;
            btnExit.IsEnabled = false;
            
            // Show progress
            pnlProgress.Visibility = Visibility.Visible;

            var progress = new Progress<int>(percent =>
            {
                progressBar.Value = percent;
                txtProgress.Text = $"جاري التحميل... {percent}%";
            });

            // Download update
            var downloadPath = await _updateService.DownloadUpdateAsync(_updateInfo.DownloadUrl, progress);

            if (string.IsNullOrEmpty(downloadPath))
            {
                MessageBox.Show("فشل في تحميل التحديث. يرجى المحاولة مرة أخرى.", 
                    "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
                btnUpdate.IsEnabled = true;
                btnExit.IsEnabled = true;
                pnlProgress.Visibility = Visibility.Collapsed;
                return;
            }

            txtProgress.Text = "جاري تثبيت التحديث...";

            // Install update (this will close the app)
            _updateService.InstallUpdate(downloadPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"حدث خطأ: {ex.Message}", 
                "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            btnUpdate.IsEnabled = true;
            btnExit.IsEnabled = true;
            pnlProgress.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        // Mandatory update - just close the app
        System.Windows.Application.Current.Shutdown();
    }

    // Prevent closing without update
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Force app shutdown if trying to close
        System.Windows.Application.Current.Shutdown();
    }
}
