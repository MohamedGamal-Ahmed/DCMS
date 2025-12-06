using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Helpers;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;

namespace DCMS.WPF.ViewModels;

public class MissionInboundViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly Services.NotificationService _notificationService;
    private string _subjectNumber = string.Empty;
    private string _code = string.Empty;
    private string _subject = string.Empty;
    private string _fromEntity = string.Empty;
    private string _fromEngineer = string.Empty;
    private string _responsibleEngineer = string.Empty;
    private DateTime _inboundDate = DateTime.Now;
    private string _attachmentUrl = string.Empty;
    private string _reply = string.Empty;
    private bool _isSaving;

    public MissionInboundViewModel(IDbContextFactory<DCMSDbContext> contextFactory, Services.NotificationService notificationService)
    {
        _contextFactory = contextFactory;
        _notificationService = notificationService;
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        ClearCommand = new RelayCommand(ExecuteClear);
        
        // Initialize collections
        ResponsibleEngineers = new ObservableCollection<string>(EngineerLists.ResponsibleEngineers);
        
        // Generate next subject number on load
        LoadNextSubjectNumber();
    }

    public ObservableCollection<string> ResponsibleEngineers { get; set; }

    public string SubjectNumber
    {
        get => _subjectNumber;
        set => SetProperty(ref _subjectNumber, value);
    }

    public string Code
    {
        get => _code;
        set => SetProperty(ref _code, value);
    }

    public string Subject
    {
        get => _subject;
        set => SetProperty(ref _subject, value);
    }

    public string FromEntity
    {
        get => _fromEntity;
        set => SetProperty(ref _fromEntity, value);
    }

    public string FromEngineer
    {
        get => _fromEngineer;
        set => SetProperty(ref _fromEngineer, value);
    }

    public string ResponsibleEngineer
    {
        get => _responsibleEngineer;
        set => SetProperty(ref _responsibleEngineer, value);
    }

    public DateTime InboundDate
    {
        get => _inboundDate;
        set => SetProperty(ref _inboundDate, value);
    }

    public string AttachmentUrl
    {
        get => _attachmentUrl;
        set => SetProperty(ref _attachmentUrl, value);
    }

    public string Reply
    {
        get => _reply;
        set => SetProperty(ref _reply, value);
    }

    public bool IsSaving
    {
        get => _isSaving;
        set => SetProperty(ref _isSaving, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand ClearCommand { get; }

    private async void LoadNextSubjectNumber()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            // Get all SubjectNumbers starting with "MIS-"
            var subjectNumbers = await context.Inbounds
                .Where(i => i.SubjectNumber.StartsWith("MIS-"))
                .Select(i => i.SubjectNumber)
                .ToListAsync();

            int maxNumber = 0;
            foreach (var sn in subjectNumbers)
            {
                // Parse "MIS-XXXX"
                if (sn.Length > 4 && int.TryParse(sn.Substring(4), out int num))
                {
                    if (num > maxNumber) maxNumber = num;
                }
            }

            SubjectNumber = $"MIS-{(maxNumber + 1):D4}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في تحميل الرقم التلقائي: {ex.Message}", "خطأ",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            SubjectNumber = "MIS-0001";
        }
    }

    private bool CanExecuteSave(object? parameter)
    {
        return !string.IsNullOrWhiteSpace(Subject) && 
               !string.IsNullOrWhiteSpace(SubjectNumber) && 
               !IsSaving;
    }

    private async void ExecuteSave(object? parameter)
    {
        IsSaving = true;

        try
        {
            var inbound = new Inbound
            {
                SubjectNumber = SubjectNumber,
                Code = Code,
                Subject = Subject,
                FromEntity = FromEntity,
                FromEngineer = FromEngineer,
                ResponsibleEngineer = ResponsibleEngineer,
                InboundDate = InboundDate.ToUniversalTime(),
                Category = InboundCategory.Mission,
                Status = CorrespondenceStatus.InProgress,
                AttachmentUrl = AttachmentUrl,
                Reply = Reply,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            using var context = await _contextFactory.CreateDbContextAsync();
            context.Inbounds.Add(inbound);
            await context.SaveChangesAsync();

            // Add notification
            await _notificationService.AddNotification($"تم إضافة مهمة واردة جديدة: {inbound.Subject}", inbound.Id.ToString(), Domain.Enums.NotificationType.Success);

            MessageBox.Show("تم حفظ المأمورية/العهدة بنجاح!", "نجاح", 
                MessageBoxButton.OK, MessageBoxImage.Information);

            ExecuteClear(null);
            LoadNextSubjectNumber();
        }
        catch (Exception ex)
        {
            var errorMessage = $"حدث خطأ أثناء الحفظ:\n{ex.Message}";
            if (ex.InnerException != null) errorMessage += $"\n\nتفاصيل الخطأ:\n{ex.InnerException.Message}";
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
        Subject = string.Empty;
        FromEntity = string.Empty;
        FromEngineer = string.Empty;
        ResponsibleEngineer = string.Empty;
        InboundDate = DateTime.Now;
        AttachmentUrl = string.Empty;
        Reply = string.Empty;
    }
}
