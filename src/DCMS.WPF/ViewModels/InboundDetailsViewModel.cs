using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Helpers;
using Microsoft.EntityFrameworkCore;
using DCMS.WPF.Services;

namespace DCMS.WPF.ViewModels;

public class InboundDetailsViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly IServiceProvider _serviceProvider;
    private readonly NotificationService _notificationService;
    private readonly User _currentUser;
    private Inbound _inbound;
    private ObservableCollection<TimelineItem> _timeline;
    private bool _isBusy;
    private string _responsibleEngineersDisplay = string.Empty;

    public InboundDetailsViewModel(IDbContextFactory<DCMSDbContext> contextFactory, IServiceProvider serviceProvider, NotificationService notificationService, User currentUser, Inbound inbound)
    {
        _contextFactory = contextFactory;
        _serviceProvider = serviceProvider;
        _notificationService = notificationService;
        _currentUser = currentUser;
        _inbound = inbound;
        _timeline = new ObservableCollection<TimelineItem>();

        EditCommand = new RelayCommand(ExecuteEdit);
        DeleteCommand = new RelayCommand(ExecuteDelete, _ => CanDelete);
        OpenAttachmentCommand = new RelayCommand(ExecuteOpenAttachment, _ => !string.IsNullOrEmpty(Inbound.AttachmentUrl));
        CloseCommand = new RelayCommand(ExecuteClose);

        _ = LoadDetailsAsync();
    }

    public Inbound Inbound
    {
        get => _inbound;
        set => SetProperty(ref _inbound, value);
    }

    public ObservableCollection<TimelineItem> Timeline
    {
        get => _timeline;
        set => SetProperty(ref _timeline, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public string ResponsibleEngineersDisplay
    {
        get => _responsibleEngineersDisplay;
        set => SetProperty(ref _responsibleEngineersDisplay, value);
    }

    public bool CanDelete => _currentUser.CanDeleteCorrespondence();

    public ICommand EditCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand OpenAttachmentCommand { get; }
    public ICommand CloseCommand { get; }

    public event Action? RequestClose;

    private async Task LoadDetailsAsync()
    {
        IsBusy = true;
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            
            // Load Inbound with related data
            var inboundDetails = await context.Inbounds
                .Include(i => i.Transfers)
                    .ThenInclude(t => t.Engineer)
                .Include(i => i.CreatedByUser)
                .Include(i => i.ResponsibleEngineers)
                    .ThenInclude(re => re.Engineer)
                .FirstOrDefaultAsync(i => i.Id == _inbound.Id);

            if (inboundDetails != null)
            {
                Inbound = inboundDetails;
                
                // Build responsible engineers display string
                if (inboundDetails.ResponsibleEngineers != null && inboundDetails.ResponsibleEngineers.Any())
                {
                    ResponsibleEngineersDisplay = string.Join(", ", 
                        inboundDetails.ResponsibleEngineers.Select(re => re.Engineer.FullName));
                }
                else
                {
                    ResponsibleEngineersDisplay = "غير محدد";
                }
                
                BuildTimeline();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"حدث خطأ أثناء تحميل التفاصيل: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void BuildTimeline()
    {
        var items = new List<TimelineItem>();

        // Creation Event
        items.Add(new TimelineItem
        {
            Date = Inbound.CreatedAt,
            Title = "إنشاء الموضوع",
            Description = $"تم إنشاء الموضوع بواسطة {Inbound.CreatedByUser?.Username ?? "System"}",
            Type = TimelineItemType.Creation
        });

        // Transfers
        foreach (var transfer in Inbound.Transfers)
        {
            items.Add(new TimelineItem
            {
                Date = transfer.TransferDate,
                Title = "تحويل إلى مهندس",
                Description = $"تم التحويل إلى المهندس: {transfer.Engineer.FullName}",
                Type = TimelineItemType.Transfer
            });

            if (!string.IsNullOrEmpty(transfer.Response))
            {
                items.Add(new TimelineItem
                {
                    Date = transfer.ResponseDate ?? transfer.TransferDate, // Fallback if null
                    Title = "رد المهندس",
                    Description = $"{transfer.Engineer.FullName}: {transfer.Response}",
                    Type = TimelineItemType.Response
                });
            }
        }

        // Current Reply (if exists and not covered by transfers)
        if (!string.IsNullOrEmpty(Inbound.Reply))
        {
             items.Add(new TimelineItem
            {
                Date = Inbound.UpdatedAt, // Approximate
                Title = "رد / إجراء",
                Description = Inbound.Reply,
                Type = TimelineItemType.Response
            });
        }

        // Sort by date ascending (oldest first)
        Timeline = new ObservableCollection<TimelineItem>(items.OrderBy(x => x.Date));
    }

    private void ExecuteEdit(object? parameter)
    {
        var editVm = new EditFollowUpViewModel(_contextFactory, _notificationService, Inbound);
        var editDialog = new Views.EditFollowUpDialog(editVm);
        
        editVm.RequestClose += () => 
        {
            editDialog.Close();
            _ = LoadDetailsAsync(); // Refresh details
        };

        editDialog.ShowDialog();
    }

    private async void ExecuteDelete(object? parameter)
    {
        if (MessageBox.Show("هل أنت متأكد من حذف هذا الموضوع نهائياً؟", "تأكيد الحذف", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                var inboundToDelete = await context.Inbounds.FindAsync(Inbound.Id);
                if (inboundToDelete != null)
                {
                    context.Inbounds.Remove(inboundToDelete);
                    await context.SaveChangesAsync();
                    RequestClose?.Invoke(); // Close details view
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"حدث خطأ أثناء الحذف: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ExecuteOpenAttachment(object? parameter)
    {
        if (!string.IsNullOrEmpty(Inbound.AttachmentUrl))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Inbound.AttachmentUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"لا يمكن فتح الملف: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ExecuteClose(object? parameter)
    {
        RequestClose?.Invoke();
    }
}

public class TimelineItem
{
    public DateTime Date { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public TimelineItemType Type { get; set; }
}

public enum TimelineItemType
{
    Creation,
    Transfer,
    Response,
    StatusChange
}
