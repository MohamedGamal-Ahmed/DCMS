using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using DCMS.WPF.Services;

namespace DCMS.WPF.ViewModels;

public class PostaInboundViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly NotificationService _notificationService;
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

    public PostaInboundViewModel(IDbContextFactory<DCMSDbContext> contextFactory, NotificationService notificationService)
    {
        _contextFactory = contextFactory;
        _notificationService = notificationService;
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        ClearCommand = new RelayCommand(ExecuteClear);
        
        ResponsibleEngineerSelector = new EngineerSelectorViewModel(_contextFactory, responsibleEngineersOnly: true);
        
        // Generate auto-number
        LoadNextSubjectNumber();
    }

    private async void LoadNextSubjectNumber()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            // Get all SubjectNumbers starting with "IN-" from ALL categories to ensure uniqueness
            var subjectNumbers = await context.Inbounds
                .Where(i => i.SubjectNumber.StartsWith("IN-"))
                .Select(i => i.SubjectNumber)
                .ToListAsync();

            int maxNumber = 0;
            foreach (var sn in subjectNumbers)
            {
                // Parse "IN-XXXX"
                if (sn.Length > 3 && int.TryParse(sn.Substring(3), out int num))
                {
                    if (num > maxNumber) maxNumber = num;
                }
            }
            
            SubjectNumber = $"IN-{(maxNumber + 1):D4}";
        }
        catch
        {
            SubjectNumber = "IN-0001";
        }
    }

    public string SubjectNumber { get => _subjectNumber; set => SetProperty(ref _subjectNumber, value); }

    public string Code { get => _code; set => SetProperty(ref _code, value); }
    public string FromEntity { get => _fromEntity; set => SetProperty(ref _fromEntity, value); }
    public string FromEngineer { get => _fromEngineer; set => SetProperty(ref _fromEngineer, value); }
    public string Subject { get => _subject; set => SetProperty(ref _subject, value); }
    public DateTime InboundDate { get => _inboundDate; set => SetProperty(ref _inboundDate, value); }
    public string Reply { get => _reply; set => SetProperty(ref _reply, value); }
    public string Status { get => _status; set => SetProperty(ref _status, value); }
    public string AttachmentUrl { get => _attachmentUrl; set => SetProperty(ref _attachmentUrl, value); }
    public bool IsSaving { get => _isSaving; set => SetProperty(ref _isSaving, value); }

    public EngineerSelectorViewModel ResponsibleEngineerSelector { get; set; }

    public ICommand SaveCommand { get; }
    public ICommand ClearCommand { get; }

    private bool CanExecuteSave(object? parameter) => !string.IsNullOrWhiteSpace(Subject) && !IsSaving;

    private async void ExecuteSave(object? parameter)
    {
        IsSaving = true;
        try
        {
            var statusEnum = CorrespondenceStatus.New;
            if (Status == "جاري العمل") statusEnum = CorrespondenceStatus.InProgress;
            if (Status == "منتهي") statusEnum = CorrespondenceStatus.Completed;

            var inbound = new Inbound
            {
                SubjectNumber = SubjectNumber,
                Code = Code,
                Category = InboundCategory.Posta,
                FromEntity = FromEntity,
                FromEngineer = FromEngineer,
                Subject = Subject,
                InboundDate = InboundDate.ToUniversalTime(),
                Reply = Reply,
                Status = statusEnum,
                AttachmentUrl = AttachmentUrl,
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
            await _notificationService.AddNotification($"تم إضافة وارد جديد: {inbound.Subject}", inbound.Id.ToString(), NotificationType.Success);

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
