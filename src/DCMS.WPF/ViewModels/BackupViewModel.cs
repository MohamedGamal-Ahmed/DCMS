using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using DCMS.WPF.Services;
using Microsoft.Win32;

namespace DCMS.WPF.ViewModels;

public class BackupViewModel : ViewModelBase
{
    private readonly BackupService _backupService;
    private ObservableCollection<BackupInfo> _backups;
    private bool _isLoading;

    public BackupViewModel(BackupService backupService)
    {
        _backupService = backupService;
        _backups = new ObservableCollection<BackupInfo>();
        
        CreateBackupCommand = new RelayCommand(async _ => await CreateBackup());
        RestoreBackupCommand = new RelayCommand(async p => await RestoreBackup(p));
        DeleteBackupCommand = new RelayCommand(async p => await DeleteBackup(p));
        RefreshCommand = new RelayCommand(_ => LoadBackups());

        LoadBackups();
    }

    public ObservableCollection<BackupInfo> Backups
    {
        get => _backups;
        set => SetProperty(ref _backups, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public ICommand CreateBackupCommand { get; }
    public ICommand RestoreBackupCommand { get; }
    public ICommand DeleteBackupCommand { get; }
    public ICommand RefreshCommand { get; }

    private void LoadBackups()
    {
        try
        {
            IsLoading = true;
            var backups = _backupService.ListBackups();
            Backups = new ObservableCollection<BackupInfo>(backups);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في تحميل النسخ الاحتياطية: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task CreateBackup()
    {
        try
        {
            IsLoading = true;
            await _backupService.CreateBackupAsync();
            MessageBox.Show("تم إنشاء النسخة الاحتياطية بنجاح", "نجاح", MessageBoxButton.OK, MessageBoxImage.Information);
            LoadBackups();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"فشل إنشاء النسخة الاحتياطية: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RestoreBackup(object? parameter)
    {
        if (parameter is not string filePath) return;

        var result = MessageBox.Show(
            "تحذير: استعادة النسخة الاحتياطية ستقوم بحذف جميع البيانات الحالية واستبدالها بالنسخة المختارة.\nهل أنت متأكد من المتابعة؟",
            "تأكيد الاستعادة",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        try
        {
            IsLoading = true;
            await _backupService.RestoreBackupAsync(filePath);
            MessageBox.Show("تم استعادة النسخة الاحتياطية بنجاح. سيتم إعادة تشغيل التطبيق.", "نجاح", MessageBoxButton.OK, MessageBoxImage.Information);
            
            // Restart application
            System.Diagnostics.Process.Start(System.Windows.Application.ResourceAssembly.Location);
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"فشل استعادة النسخة الاحتياطية: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task DeleteBackup(object? parameter)
    {
        if (parameter is not string filePath) return;

        var result = MessageBox.Show(
            "هل أنت متأكد من حذف هذه النسخة الاحتياطية؟",
            "تأكيد الحذف",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        try
        {
            _backupService.DeleteBackup(filePath);
            LoadBackups();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"فشل حذف النسخة الاحتياطية: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
