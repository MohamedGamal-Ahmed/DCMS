using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Helpers;
using Microsoft.EntityFrameworkCore;

namespace DCMS.WPF.ViewModels;

public class ContractInboundViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly Services.NotificationService _notificationService;
    private string _projectName = string.Empty;
    private DateTime _signingDate = DateTime.Now;
    private string _party1Name = string.Empty;
    private string _party1Role = string.Empty;
    private string _party2Name = string.Empty;
    private string _party2Role = string.Empty;
    public EngineerSelectorViewModel ResponsibleEngineerSelector { get; }
    public EngineerSelectorViewModel TransferredToSelector { get; }
    private string _status = "ساري"; // Default status
    private string _notes = string.Empty;
    private string _attachmentUrl = string.Empty;
    private System.Windows.Controls.ComboBoxItem? _selectedContractType;
    private bool _isSaving;

    public ContractInboundViewModel(IDbContextFactory<DCMSDbContext> contextFactory, Services.NotificationService notificationService)
    {
        _contextFactory = contextFactory;
        _notificationService = notificationService;
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
        ClearCommand = new RelayCommand(ExecuteClear);
        
        ResponsibleEngineerSelector = new EngineerSelectorViewModel(_contextFactory, responsibleEngineersOnly: true);
        TransferredToSelector = new EngineerSelectorViewModel(_contextFactory, responsibleEngineersOnly: false);
    }

    public string ProjectName
    {
        get => _projectName;
        set => SetProperty(ref _projectName, value);
    }

    public DateTime SigningDate
    {
        get => _signingDate;
        set => SetProperty(ref _signingDate, value);
    }

    public string Party1Name { get => _party1Name; set => SetProperty(ref _party1Name, value); }
    public string Party1Role { get => _party1Role; set => SetProperty(ref _party1Role, value); }
    public string Party2Name { get => _party2Name; set => SetProperty(ref _party2Name, value); }
    public string Party2Role { get => _party2Role; set => SetProperty(ref _party2Role, value); }
    public string Status { get => _status; set => SetProperty(ref _status, value); }
    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }
    public string AttachmentUrl { get => _attachmentUrl; set => SetProperty(ref _attachmentUrl, value); }
    public System.Windows.Controls.ComboBoxItem? SelectedContractType 
    { 
        get => _selectedContractType; 
        set => SetProperty(ref _selectedContractType, value); 
    }
    public bool IsSaving { get => _isSaving; set => SetProperty(ref _isSaving, value); }

    public ICommand SaveCommand { get; }
    public ICommand ClearCommand { get; }

    private bool CanExecuteSave(object? parameter) => !string.IsNullOrWhiteSpace(ProjectName) && !IsSaving;

    private async void ExecuteSave(object? parameter)
    {
        IsSaving = true;
        try
        {
            var statusEnum = CorrespondenceStatus.New; // Map string status to enum if needed

            // Parse contract type
            ContractType? contractType = null;
            if (SelectedContractType?.Tag is string tagValue)
            {
                Enum.TryParse<ContractType>(tagValue, out var parsedType);
                contractType = parsedType;
            }

            var inbound = new Inbound
            {
                SubjectNumber = $"CN-{DateTime.Now:yyyyMMddHHmmss}", // Temporary auto-gen
                Category = InboundCategory.Contract,
                Subject = ProjectName, // Using ProjectName as Subject
                InboundDate = SigningDate.ToUniversalTime(),
                Status = statusEnum,
                ContractType = contractType,
                AttachmentUrl = AttachmentUrl,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                Reply = $"Party 1: {Party1Name} ({Party1Role})\nParty 2: {Party2Name} ({Party2Role})\nNotes: {Notes}"
            };

            using var context = await _contextFactory.CreateDbContextAsync();
            context.Inbounds.Add(inbound);
            await context.SaveChangesAsync();

            // Save Responsible Engineers
            foreach (var engineer in ResponsibleEngineerSelector.SelectedEngineers)
            {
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

            // Save Transferred To Engineers
            foreach (var engineer in TransferredToSelector.SelectedEngineers)
            {
                var engineerInContext = await context.Engineers.FindAsync(engineer.Id);
                if (engineerInContext != null)
                {
                    context.InboundTransfers.Add(new InboundTransfer
                    {
                        InboundId = inbound.Id,
                        EngineerId = engineerInContext.Id,
                        TransferDate = DateTime.UtcNow
                    });
                }
            }

            await context.SaveChangesAsync();
            
            // Add notification
            await _notificationService.AddNotification($"تم إضافة عقد جديد: {inbound.Subject}", inbound.Id.ToString(), Domain.Enums.NotificationType.Success);
            
            MessageBox.Show("تم حفظ العقد بنجاح!", "نجاح", MessageBoxButton.OK, MessageBoxImage.Information);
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
        ProjectName = string.Empty;
        SigningDate = DateTime.Now;
        Party1Name = string.Empty;
        Party1Role = string.Empty;
        Party2Name = string.Empty;
        Party2Role = string.Empty;
        ResponsibleEngineerSelector.SelectedEngineers.Clear();
        TransferredToSelector.SelectedEngineers.Clear();
        Status = "ساري";
        Notes = string.Empty;
        AttachmentUrl = string.Empty;
        SelectedContractType = null;
    }
}
