using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Helpers;
using Microsoft.EntityFrameworkCore;
using DCMS.WPF.Services;
using DCMS.Domain.Enums;

namespace DCMS.WPF.ViewModels;

public class PostaOutboundViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly NotificationService _notificationService;
    private string _subjectNumber = string.Empty;
    private string _code = string.Empty;
    private string _toEntity = string.Empty;
    private string _toEngineer = string.Empty;
    private string _subject = string.Empty;
    private string _relatedInboundNo = string.Empty;
    private DateTime _outboundDate = DateTime.Now;
    private string _attachmentUrl = string.Empty;
    private bool _isSaving;

    public PostaOutboundViewModel(IDbContextFactory<DCMSDbContext> contextFactory, NotificationService notificationService)
    {
        _contextFactory = contextFactory;
        _notificationService = notificationService;
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        ClearCommand = new RelayCommand(ExecuteClear);

        // Initialize Engineer Selectors
        ResponsibleEngineerSelector = new EngineerSelectorViewModel(_contextFactory, responsibleEngineersOnly: true);
        TransferredToSelector = new EngineerSelectorViewModel(_contextFactory, responsibleEngineersOnly: false);

        LoadNextSubjectNumber();
    }

    public EngineerSelectorViewModel ResponsibleEngineerSelector { get; }
    public EngineerSelectorViewModel TransferredToSelector { get; }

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

    public string ToEntity { get => _toEntity; set => SetProperty(ref _toEntity, value); }
    public string ToEngineer { get => _toEngineer; set => SetProperty(ref _toEngineer, value); }
    public string Subject { get => _subject; set => SetProperty(ref _subject, value); }
    public string RelatedInboundNo { get => _relatedInboundNo; set => SetProperty(ref _relatedInboundNo, value); }
    public DateTime OutboundDate { get => _outboundDate; set => SetProperty(ref _outboundDate, value); }
    public string AttachmentUrl { get => _attachmentUrl; set => SetProperty(ref _attachmentUrl, value); }
    public bool IsSaving { get => _isSaving; set => SetProperty(ref _isSaving, value); }

    public ICommand SaveCommand { get; }
    public ICommand ClearCommand { get; }

    private async void LoadNextSubjectNumber()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            // Get all SubjectNumbers starting with "OUT-"
            var subjectNumbers = await context.Outbounds
                .Where(i => i.SubjectNumber.StartsWith("OUT-"))
                .Select(i => i.SubjectNumber)
                .ToListAsync();

            int maxNumber = 0;
            foreach (var sn in subjectNumbers)
            {
                // Parse "OUT-XXXX"
                if (sn.Length > 4 && int.TryParse(sn.Substring(4), out int num))
                {
                    if (num > maxNumber) maxNumber = num;
                }
            }
            
            SubjectNumber = $"OUT-{(maxNumber + 1):D4}";
        }
        catch
        {
            SubjectNumber = "OUT-0001";
        }
    }

    private bool CanExecuteSave(object? parameter) => !string.IsNullOrWhiteSpace(Subject) && !IsSaving;

    private async void ExecuteSave(object? parameter)
    {
        IsSaving = true;
        try
        {
            var outbound = new Outbound
            {
                SubjectNumber = SubjectNumber,
                Code = Code,
                ToEntity = ToEntity,
                ToEngineer = ToEngineer,
                Subject = Subject,
                RelatedInboundNo = RelatedInboundNo,
                OutboundDate = OutboundDate.ToUniversalTime(),
                AttachmentUrls = !string.IsNullOrEmpty(AttachmentUrl) ? new List<string> { AttachmentUrl } : new List<string>(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            using var context = await _contextFactory.CreateDbContextAsync();
            context.Outbounds.Add(outbound);
            await context.SaveChangesAsync();

            // Send Notification
            await _notificationService.AddNotification($"تم إضافة صادر جديد: {outbound.Subject}", outbound.Id.ToString(), NotificationType.Success);

            MessageBox.Show($"تم حفظ الصادر بنجاح!\nرقم الصادر: {outbound.SubjectNumber}", "نجاح", 
                MessageBoxButton.OK, MessageBoxImage.Information);
            ExecuteClear(null);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"حدث خطأ أثناء الحفظ: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void ExecuteClear(object? parameter)
    {
        Code = string.Empty;
        ToEntity = string.Empty;
        ToEngineer = string.Empty;
        Subject = string.Empty;
        RelatedInboundNo = string.Empty;
        OutboundDate = DateTime.Now;
        AttachmentUrl = string.Empty;
        ResponsibleEngineerSelector.SelectedEngineers.Clear();
        TransferredToSelector.SelectedEngineers.Clear();
        LoadNextSubjectNumber();
    }
}
