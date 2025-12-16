using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Helpers;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using DCMS.WPF.Services;

namespace DCMS.WPF.ViewModels;

public class EditFollowUpViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly NotificationService _notificationService;
    private readonly Services.CurrentUserService _currentUserService;
    private Inbound _inbound;
    private Engineer? _selectedEngineer;
    private DateTime _transferDate = DateTime.Today;
    private string _reply = string.Empty;
    private CorrespondenceStatus _status;
    private ObservableCollection<Engineer> _engineers;
    private ObservableCollection<Engineer> _selectedEngineers = new();
    private bool _isBusy;

    public EditFollowUpViewModel(IDbContextFactory<DCMSDbContext> contextFactory, NotificationService notificationService, Services.CurrentUserService currentUserService, Inbound inbound)
    {
        _contextFactory = contextFactory;
        _notificationService = notificationService;
        _currentUserService = currentUserService;
        _inbound = inbound;
        _status = inbound.Status;
        _reply = inbound.Reply ?? string.Empty;
        
        Engineers = new ObservableCollection<Engineer>();
        SelectedEngineers = new ObservableCollection<Engineer>();
        
        SaveCommand = new RelayCommand(ExecuteSave);
        CancelCommand = new RelayCommand(ExecuteCancel);
        AddEngineerCommand = new RelayCommand(ExecuteAddEngineer); // Always enabled to support new engineer names
        RemoveEngineerCommand = new RelayCommand(ExecuteRemoveEngineer);
        DeleteCommand = new RelayCommand(ExecuteDelete);

        _ = LoadEngineersAsync();
    }

    public ObservableCollection<Engineer> Engineers
    {
        get => _engineers;
        set => SetProperty(ref _engineers, value);
    }

    public ObservableCollection<Engineer> SelectedEngineers
    {
        get => _selectedEngineers;
        set => SetProperty(ref _selectedEngineers, value);
    }

    public Engineer? SelectedEngineer
    {
        get => _selectedEngineer;
        set
        {
            if (SetProperty(ref _selectedEngineer, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public DateTime TransferDate
    {
        get => _transferDate;
        set => SetProperty(ref _transferDate, value);
    }

    public string Reply
    {
        get => _reply;
        set => SetProperty(ref _reply, value);
    }

    public CorrespondenceStatus Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand AddEngineerCommand { get; }
    public ICommand RemoveEngineerCommand { get; }
    public ICommand DeleteCommand { get; }

    public event Action? RequestClose;

    private async void ExecuteAddEngineer(object? parameter)
    {
        // If a known engineer is selected, add them
        if (SelectedEngineer != null)
        {
            if (!SelectedEngineers.Contains(SelectedEngineer))
            {
                SelectedEngineers.Add(SelectedEngineer);
            }
            return;
        }

        // If no engineer is selected but text is entered (New Engineer)
        if (parameter is string newEngineerName && !string.IsNullOrWhiteSpace(newEngineerName))
        {
            // Check if already in SelectedEngineers
            if (SelectedEngineers.Any(e => e.FullName.Equals(newEngineerName, StringComparison.OrdinalIgnoreCase)))
                return;

            // Check if exists in DB but not selected in ComboBox
            var existingEngineer = Engineers.FirstOrDefault(e => e.FullName.Equals(newEngineerName, StringComparison.OrdinalIgnoreCase));
            if (existingEngineer != null)
            {
                if (!SelectedEngineers.Contains(existingEngineer))
                    SelectedEngineers.Add(existingEngineer);
                return;
            }

            // Create new engineer
            var newEngineer = new Engineer { FullName = newEngineerName, IsActive = true };
            
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                context.Engineers.Add(newEngineer);
                await context.SaveChangesAsync();

                // Add to main list and selected list
                Engineers.Add(newEngineer);
                SelectedEngineers.Add(newEngineer);
                SelectedEngineer = newEngineer; // Select it
            }
            catch (Exception ex)
            {
                MessageBox.Show($"حدث خطأ أثناء إضافة المهندس الجديد: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ExecuteRemoveEngineer(object? parameter)
    {
        if (parameter is Engineer engineer)
        {
            SelectedEngineers.Remove(engineer);
        }
    }

    private async void ExecuteDelete(object? parameter)
    {
        if (MessageBox.Show("هل أنت متأكد من حذف هذا الموضوع نهائياً؟ لا يمكن التراجع عن هذا الإجراء.", "تأكيد الحذف", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                var inboundToDelete = await context.Inbounds.FindAsync(_inbound.Id);
                if (inboundToDelete != null)
                {
                    context.Inbounds.Remove(inboundToDelete);
                    await context.SaveChangesAsync();
                    RequestClose?.Invoke();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"حدث خطأ أثناء الحذف: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async Task LoadEngineersAsync()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var engineers = await context.Engineers.Where(e => e.IsActive).ToListAsync();
            
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                Engineers = new ObservableCollection<Engineer>(engineers);
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في تحميل المهندسين: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ExecuteSave(object? parameter)
    {
        if (IsBusy) return;
        IsBusy = true;

        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var inbound = await context.Inbounds.FindAsync(_inbound.Id);
            
            if (inbound != null)
            {
                // Update Status
                inbound.Status = Status;
                
                // Update Reply
                inbound.Reply = Reply;

                // Update Last Modified By
                inbound.UpdatedByUserId = _currentUserService.CurrentUser?.Id;

                // Handle Transfers (Multiple Delegation)
                if (SelectedEngineers.Any())
                {
                    foreach (var engineer in SelectedEngineers)
                    {
                        // Check if already transferred to this engineer
                        var exists = await context.InboundTransfers
                            .AnyAsync(t => t.InboundId == inbound.Id && t.EngineerId == engineer.Id);
                            
                        if (!exists)
                        {
                            var transfer = new InboundTransfer
                            {
                                InboundId = inbound.Id,
                                EngineerId = engineer.Id,
                                TransferDate = DateTime.SpecifyKind(TransferDate, DateTimeKind.Utc),
                                CreatedByUserId = _currentUserService.CurrentUser?.Id
                            };
                            context.InboundTransfers.Add(transfer);
                        }
                    }
                }

                inbound.UpdatedAt = DateTime.UtcNow;
                await context.SaveChangesAsync();

                // Send Notification
                await _notificationService.AddNotification($"تم تحديث متابعة الوارد: {inbound.Subject}", inbound.Id.ToString(), NotificationType.Info);
                
                MessageBox.Show("تم حفظ التعديلات بنجاح", "نجح", MessageBoxButton.OK, MessageBoxImage.Information);
                RequestClose?.Invoke();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في الحفظ: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ExecuteCancel(object? parameter)
    {
        RequestClose?.Invoke();
    }
}
