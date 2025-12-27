using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DCMS.Infrastructure.Services;
using DCMS.WPF.Services;

namespace DCMS.WPF.ViewModels;

public class PostaInboundViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly NotificationService _notificationService;
    private readonly Services.CurrentUserService _currentUserService;
    private readonly NumberingService _numberingService;
    private readonly CodeLookupService _codeLookupService;
    private string _subjectNumber = string.Empty;
    private string _code = string.Empty;
    private string _fromEntity = string.Empty;
    private string _fromEngineer = string.Empty;
    private string _subject = string.Empty;
    private DateTime _inboundDate = DateTime.Now;
    private string _reply = string.Empty;
    private string _status = "جديد";
    private string _attachmentUrl = string.Empty;
    private bool _isSaving;

    private readonly IServiceProvider _serviceProvider;

    public PostaInboundViewModel(IDbContextFactory<DCMSDbContext> contextFactory, NotificationService notificationService, Services.CurrentUserService currentUserService, NumberingService numberingService, CodeLookupService codeLookupService, IServiceProvider serviceProvider)
    {
        _contextFactory = contextFactory;
        _notificationService = notificationService;
        _currentUserService = currentUserService;
        _numberingService = numberingService;
        _codeLookupService = codeLookupService;
        _serviceProvider = serviceProvider;

        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        ClearCommand = new RelayCommand(ExecuteClear);
        ManageCodesCommand = new RelayCommand(ExecuteManageCodes);
        
        ResponsibleEngineerSelector = new EngineerSelectorViewModel(_contextFactory, responsibleEngineersOnly: true);
        
        // Generate auto-number
        LoadNextSubjectNumber();
    }

    private void LoadNextSubjectNumber()
    {
        SubjectNumber = "تلقائي";
    }

    public string SubjectNumber { get => _subjectNumber; set => SetProperty(ref _subjectNumber, value); }

    public string Code { get => _code; set => SetProperty(ref _code, value?.ToUpperInvariant() ?? string.Empty); }
    public string FromEntity { get => _fromEntity; set => SetProperty(ref _fromEntity, value); }
    public string FromEngineer { get => _fromEngineer; set => SetProperty(ref _fromEngineer, value); }
    public string Subject { get => _subject; set => SetProperty(ref _subject, value); }
    public DateTime InboundDate { get => _inboundDate; set => SetProperty(ref _inboundDate, value); }
    public string Reply { get => _reply; set => SetProperty(ref _reply, value); }
    public string Status { get => _status; set => SetProperty(ref _status, value); }
    public string AttachmentUrl { get => _attachmentUrl; set => SetProperty(ref _attachmentUrl, value); }
    public bool IsSaving { get => _isSaving; set => SetProperty(ref _isSaving, value); }

    public EngineerSelectorViewModel ResponsibleEngineerSelector { get; set; }

    // Code Lookup Integration
    public ObservableCollection<CodeEntry> AvailableCodes => _codeLookupService.AvailableCodes;
    
    private CodeEntry? _selectedCodeEntry;
    public CodeEntry? SelectedCodeEntry
    {
        get => _selectedCodeEntry;
        set
        {
            if (SetProperty(ref _selectedCodeEntry, value))
            {
                if (value != null)
                {
                    // Auto-fill logic
                    Code = value.Code;
                    FromEntity = value.Entity;
                    FromEngineer = value.Engineer;
                }
            }
        }
    }

    public ICommand SaveCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand ManageCodesCommand { get; }

    public bool IsAdmin => _currentUserService.CurrentUser?.Role == UserRole.Admin;

    private void ExecuteManageCodes(object? parameter)
    {
        var viewModel = _serviceProvider.GetRequiredService<ViewModels.CodesManagerViewModel>();
        var view = new Views.CodesManagerView { DataContext = viewModel };
        view.ShowDialog();
    }

    private bool CanExecuteSave(object? parameter) => !string.IsNullOrWhiteSpace(Subject) && !IsSaving;

    private async void ExecuteSave(object? parameter)
    {
        IsSaving = true;
        try
        {
            // Generate number on save
            var generatedNumber = await _numberingService.GenerateNextInboundNumberAsync();
            SubjectNumber = generatedNumber;

            var statusEnum = CorrespondenceStatus.New;
            if (Status == "جاري العمل") statusEnum = CorrespondenceStatus.InProgress;
            if (Status == "منتهي") statusEnum = CorrespondenceStatus.Completed;

            var inbound = new Inbound
            {
                SubjectNumber = generatedNumber,
                Code = Code,
                Category = InboundCategory.Posta,
                FromEntity = FromEntity,
                FromEngineer = FromEngineer,
                Subject = Subject,
                InboundDate = InboundDate.ToUniversalTime(),
                Reply = Reply,
                Status = statusEnum,
                AttachmentUrl = AttachmentUrl,
                CreatedByUserId = _currentUserService.CurrentUser?.Id,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            using var context = await _contextFactory.CreateDbContextAsync();
            context.Inbounds.Add(inbound);
            await context.SaveChangesAsync();

            foreach (var engineer in ResponsibleEngineerSelector.SelectedEngineers)
            {
                // Re-attach engineer to current context to avoid tracking issues
                var engineerInContext = await context.Engineers.FindAsync(engineer.Id);
                if (engineerInContext != null)
                {
                    context.InboundResponsibleEngineers.Add(new InboundResponsibleEngineer
                    {
                        InboundId = inbound.Id,
                        EngineerId = engineerInContext.Id
                    });
                }
            }

            await context.SaveChangesAsync();

            // Send Notification
            // Use current user name for notification message if available
            var creatorName = _currentUserService.CurrentUser?.Username ?? "System";
            await _notificationService.AddNotification($"تم إضافة وارد جديد بواسطة {creatorName}: {inbound.Subject}", inbound.Id.ToString(), NotificationType.Success);

            MessageBox.Show($"تم حفظ المراسلة بنجاح!\nرقم الوارد: {inbound.SubjectNumber}", "نجاح", 
                MessageBoxButton.OK, MessageBoxImage.Information);
            ExecuteClear(null);
        }
        catch (Exception ex)
        {
            var errorMessage = $"حدث خطأ أثناء الحفظ:\n{ex.Message}";
            if (ex.InnerException != null)
            {
                errorMessage += $"\n\nتفاصيل الخطأ:\n{ex.InnerException.Message}";
            }
            MessageBox.Show(errorMessage, "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void ExecuteClear(object? parameter)
    {
        Code = string.Empty;
        FromEntity = string.Empty;
        FromEngineer = string.Empty;
        Subject = string.Empty;
        InboundDate = DateTime.Now;
        Reply = string.Empty;
        ResponsibleEngineerSelector.SelectedEngineers.Clear();
        Status = "جديد";
        AttachmentUrl = string.Empty;
        LoadNextSubjectNumber();
    }
}
