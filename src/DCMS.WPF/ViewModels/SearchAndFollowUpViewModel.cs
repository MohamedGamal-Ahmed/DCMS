using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Helpers;
using DCMS.WPF.Views;
using Microsoft.EntityFrameworkCore;
using DCMS.WPF.Services;

namespace DCMS.WPF.ViewModels;

public class SearchAndFollowUpViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly IServiceProvider _serviceProvider;
    private readonly NotificationService _notificationService;
    private readonly Services.CurrentUserService _currentUserService;
    private readonly Services.ExcelExportService _excelExportService;
    private ObservableCollection<object> _searchResults;
    private object? _selectedRecord;
    private string _searchQuery = string.Empty;
    private SearchRecordType? _selectedRecordType;
    private CorrespondenceStatus? _selectedStatus;
    private DateTime? _startDate;
    private DateTime? _endDate;
    private bool _isBusy;

    private string _searchCode = string.Empty;
    private string _searchSubject = string.Empty;
    private string _searchFrom = string.Empty;
    private string _searchTo = string.Empty;
    private System.Windows.Controls.ComboBoxItem? _selectedContractType;
    private string _searchTransferredTo = string.Empty;
    private ObservableCollection<Engineer> _availableEngineers;

    public SearchAndFollowUpViewModel(IDbContextFactory<DCMSDbContext> contextFactory, IServiceProvider serviceProvider, NotificationService notificationService, Services.CurrentUserService currentUserService, Services.ExcelExportService excelExportService)
    {
        _contextFactory = contextFactory;
        _serviceProvider = serviceProvider;
        _notificationService = notificationService;
        _currentUserService = currentUserService;
        _excelExportService = excelExportService;
        _searchResults = new ObservableCollection<object>();
        _availableEngineers = new ObservableCollection<Engineer>();
        
        SearchCommand = new RelayCommand(async (p) => await ExecuteSearch(p));
        ClearFiltersCommand = new RelayCommand(ExecuteClearFilters);
        UpdateStatusCommand = new RelayCommand(ExecuteUpdateStatus);
        SaveResponseCommand = new RelayCommand(ExecuteSaveResponse);
        EditCommand = new RelayCommand(ExecuteEdit);
        ViewDetailsCommand = new RelayCommand(ExecuteViewDetails);
        ExportCommand = new RelayCommand(_ => ExportToExcel());

        // Load initial data asynchronously
        _ = Task.Run(async () => 
        {
            try 
            {
                await LoadEngineers();
                await ExecuteSearch(null);
            }
            catch (Exception ex)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() => 
                    MessageBox.Show($"خطأ في التحميل الأولي: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error));
            }
        });
    }

    public ObservableCollection<object> SearchResults
    {
        get => _searchResults;
        set => SetProperty(ref _searchResults, value);
    }
    
    public object? SelectedRecord
    {
        get => _selectedRecord;
        set
        {
            if (SetProperty(ref _selectedRecord, value))
            {
                // Load transfers/details if needed
            }
        }
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set => SetProperty(ref _searchQuery, value);
    }

    public SearchRecordType? SelectedRecordType
    {
        get => _selectedRecordType;
        set
        {
            if (SetProperty(ref _selectedRecordType, value))
            {
                _ = ExecuteSearch(null);
            }
        }
    }

    public bool IsOutboundSelected => _selectedRecordType == SearchRecordType.Outbound;

    public CorrespondenceStatus? SelectedStatus
    {
        get => _selectedStatus;
        set => SetProperty(ref _selectedStatus, value);
    }

    public DateTime? StartDate
    {
        get => _startDate;
        set => SetProperty(ref _startDate, value);
    }

    public DateTime? EndDate
    {
        get => _endDate;
        set => SetProperty(ref _endDate, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public string SearchCode
    {
        get => _searchCode;
        set => SetProperty(ref _searchCode, value);
    }

    public string SearchSubject
    {
        get => _searchSubject;
        set => SetProperty(ref _searchSubject, value);
    }

    public string SearchFrom
    {
        get => _searchFrom;
        set => SetProperty(ref _searchFrom, value);
    }

    public string SearchTo
    {
        get => _searchTo;
        set => SetProperty(ref _searchTo, value);
    }

    public System.Windows.Controls.ComboBoxItem? SelectedContractType
    {
        get => _selectedContractType;
        set
        {
            if (SetProperty(ref _selectedContractType, value))
                _ = ExecuteSearch(null);
        }
    }

    public string SearchTransferredTo
    {
        get => _searchTransferredTo;
        set => SetProperty(ref _searchTransferredTo, value);
    }

    public ObservableCollection<Engineer> AvailableEngineers
    {
        get => _availableEngineers;
        set => SetProperty(ref _availableEngineers, value);
    }

    public ICommand SearchCommand { get; }
    public ICommand ClearFiltersCommand { get; }
    public ICommand UpdateStatusCommand { get; }
    public ICommand SaveResponseCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand ViewDetailsCommand { get; }
    public ICommand ExportCommand { get; }

    private void ExecuteEdit(object? parameter)
    {
        if (parameter is Inbound inbound)
        {
            var editVm = new EditFollowUpViewModel(_contextFactory, _notificationService, inbound);
            var editDialog = new EditFollowUpDialog(editVm);
            
            editVm.RequestClose += () => 
            {
                editDialog.Close();
                _ = ExecuteSearch(null); // Refresh results
            };

            editDialog.ShowDialog();
        }
        else if (parameter is Outbound outbound)
        {
            MessageBox.Show("تعديل المراسلات الصادرة غير مدعوم حالياً", "معلومة", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void ExecuteViewDetails(object? parameter)
    {
        if (parameter is Inbound inbound)
        {
            var detailsVm = new InboundDetailsViewModel(_contextFactory, _serviceProvider, _notificationService, _currentUserService.CurrentUser, inbound);
            var detailsView = new InboundDetailsView();
            detailsView.DataContext = detailsVm;
            
            detailsVm.RequestClose += () => detailsView.Close();

            detailsView.ShowDialog();
        }
        else if (parameter is Outbound outbound)
        {
            MessageBox.Show($"تفاصيل المراسلة الصادرة:\nرقم الموضوع: {outbound.SubjectNumber}\nالموضوع: {outbound.Subject}\nإلى: {outbound.ToEntity}", 
                "تفاصيل الصادر", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async Task LoadEngineers()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var engineers = await context.Engineers
                .Where(e => e.IsActive)
                .OrderBy(e => e.FullName)
                .ToListAsync();

            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                AvailableEngineers.Clear();
                // Add "الكل" option first
                AvailableEngineers.Add(new Engineer { Id = 0, FullName = "الكل" });
                foreach (var engineer in engineers)
                {
                    AvailableEngineers.Add(engineer);
                }
            });
        }
        catch (Exception ex)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
                MessageBox.Show($"خطأ في تحميل قائمة المهندسين: {ex.Message}", "خطأ", 
                    MessageBoxButton.OK, MessageBoxImage.Error));
        }
    }

    private async Task ExecuteSearch(object? parameter)
    {
        if (IsBusy) return;
        IsBusy = true;

        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            
            // Check if Outbound is selected
            if (_selectedRecordType == SearchRecordType.Outbound)
            {
                // Search in Outbound table
                var query = context.Outbounds.AsQueryable();

                // Apply filters
                if (!string.IsNullOrWhiteSpace(SearchCode))
                {
                    query = query.Where(o => (o.Code ?? "").Contains(SearchCode));
                }

                if (!string.IsNullOrWhiteSpace(SearchSubject))
                {
                    query = query.Where(o => o.Subject.Contains(SearchSubject));
                }

                if (!string.IsNullOrWhiteSpace(SearchFrom))
                {
                    query = query.Where(o => (o.ResponsibleEngineer ?? "").Contains(SearchFrom));
                }

                if (!string.IsNullOrWhiteSpace(SearchTo))
                {
                    query = query.Where(o => (o.ToEntity ?? "").Contains(SearchTo) || (o.ToEngineer ?? "").Contains(SearchTo));
                }

                if (StartDate.HasValue)
                {
                    var start = DateTime.SpecifyKind(StartDate.Value.Date, DateTimeKind.Utc);
                    query = query.Where(o => o.OutboundDate >= start);
                }

                if (EndDate.HasValue)
                {
                    var end = DateTime.SpecifyKind(EndDate.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
                    query = query.Where(o => o.OutboundDate <= end);
                }

                // General Search
                if (!string.IsNullOrWhiteSpace(SearchQuery))
                {
                    query = query.Where(o => 
                        o.Subject.Contains(SearchQuery) || 
                        (o.Code ?? "").Contains(SearchQuery) ||
                        (o.ToEntity ?? "").Contains(SearchQuery) ||
                        (o.ResponsibleEngineer ?? "").Contains(SearchQuery));
                }

                var results = await query.OrderByDescending(o => o.OutboundDate).ToListAsync();
                
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    SearchResults = new ObservableCollection<object>(results);
                });
            }
            else if (_selectedRecordType.HasValue)
            {
                // Search in Inbound table
                var inboundCategory = ConvertToInboundCategory(_selectedRecordType.Value);
                
                var query = context.Inbounds
                    .Include(i => i.Transfers)
                    .ThenInclude(t => t.Engineer)
                    .Include(i => i.ResponsibleEngineers)
                    .ThenInclude(r => r.Engineer)
                    .AsQueryable();

                // Filter by Category
                query = query.Where(i => i.Category == inboundCategory);

                // Dynamic Filters based on Category
                if (!string.IsNullOrWhiteSpace(SearchCode))
                {
                    query = query.Where(i => (i.Code ?? "").Contains(SearchCode));
                }

                if (!string.IsNullOrWhiteSpace(SearchSubject))
                {
                    query = query.Where(i => i.Subject.Contains(SearchSubject));
                }

                if (!string.IsNullOrWhiteSpace(SearchFrom))
                {
                    query = query.Where(i => (i.FromEntity ?? "").Contains(SearchFrom) || (i.FromEngineer ?? "").Contains(SearchFrom));
                }

                if (StartDate.HasValue)
                {
                    var start = DateTime.SpecifyKind(StartDate.Value.Date, DateTimeKind.Utc);
                    query = query.Where(i => i.InboundDate >= start);
                }

                if (EndDate.HasValue)
                {
                    var end = DateTime.SpecifyKind(EndDate.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
                    query = query.Where(i => i.InboundDate <= end);
                }

                // Apply SearchTransferredTo filter
                if (!string.IsNullOrWhiteSpace(SearchTransferredTo) && SearchTransferredTo != "الكل")
                {
                    query = query.Where(i => 
                        i.Status != CorrespondenceStatus.Closed && 
                        (
                            (i.TransferredTo != null && i.TransferredTo.Contains(SearchTransferredTo)) ||
                            i.Transfers.Any(t => t.Engineer.FullName.Contains(SearchTransferredTo))
                        ));
                }

                // General Search
                if (!string.IsNullOrWhiteSpace(SearchQuery))
                {
                    query = query.Where(i => 
                        i.Subject.Contains(SearchQuery) || 
                        (i.Code ?? "").Contains(SearchQuery) ||
                        (i.FromEntity ?? "").Contains(SearchQuery));
                }

                var results = await query.OrderBy(i => i.InboundDate).ToListAsync();

                // Populate display fields from collections
                foreach (var item in results)
                {
                    // Populate TransferredTo if empty
                    if (string.IsNullOrEmpty(item.TransferredTo) && item.Transfers.Any())
                    {
                        var lastTransfer = item.Transfers.OrderByDescending(t => t.TransferDate).FirstOrDefault();
                        if (lastTransfer?.Engineer != null)
                        {
                            item.TransferredTo = lastTransfer.Engineer.FullName;
                            item.TransferDate = lastTransfer.TransferDate;
                        }
                    }
                    
                    // Populate ResponsibleEngineer if empty
                    if (string.IsNullOrEmpty(item.ResponsibleEngineer) && item.ResponsibleEngineers.Any())
                    {
                        var firstResponsible = item.ResponsibleEngineers.FirstOrDefault();
                        if (firstResponsible?.Engineer != null)
                        {
                            item.ResponsibleEngineer = firstResponsible.Engineer.FullName;
                        }
                    }
                }
                
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    SearchResults = new ObservableCollection<object>(results);
                });
            }
            else
            {
                // No filter selected, show all Inbound
                var query = context.Inbounds
                    .Include(i => i.Transfers)
                    .ThenInclude(t => t.Engineer)
                    .Include(i => i.ResponsibleEngineers)
                    .ThenInclude(r => r.Engineer)
                    .AsQueryable();

                // Apply SearchTransferredTo filter even when no specific type is selected
                if (!string.IsNullOrWhiteSpace(SearchTransferredTo) && SearchTransferredTo != "الكل")
                {
                    query = query.Where(i => 
                        i.Status != CorrespondenceStatus.Closed && 
                        (
                            (i.TransferredTo != null && i.TransferredTo.Contains(SearchTransferredTo)) ||
                            i.Transfers.Any(t => t.Engineer.FullName.Contains(SearchTransferredTo))
                        ));
                }
                else
                {
                    // Only show first 100 if no filter applied
                    query = query.Take(100);
                }

                var results = await query.OrderBy(i => i.InboundDate).ToListAsync();

                // Populate display fields from collections
                foreach (var item in results)
                {
                    // Populate TransferredTo if empty
                    if (string.IsNullOrEmpty(item.TransferredTo) && item.Transfers.Any())
                    {
                        var lastTransfer = item.Transfers.OrderByDescending(t => t.TransferDate).FirstOrDefault();
                        if (lastTransfer?.Engineer != null)
                        {
                            item.TransferredTo = lastTransfer.Engineer.FullName;
                            item.TransferDate = lastTransfer.TransferDate;
                        }
                    }
                    
                    // Populate ResponsibleEngineer if empty
                    if (string.IsNullOrEmpty(item.ResponsibleEngineer) && item.ResponsibleEngineers.Any())
                    {
                        var firstResponsible = item.ResponsibleEngineers.FirstOrDefault();
                        if (firstResponsible?.Engineer != null)
                        {
                            item.ResponsibleEngineer = firstResponsible.Engineer.FullName;
                        }
                    }
                }
                
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    SearchResults = new ObservableCollection<object>(results);
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في البحث: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private InboundCategory ConvertToInboundCategory(SearchRecordType recordType)
    {
        return recordType switch
        {
            SearchRecordType.Posta => InboundCategory.Posta,
            SearchRecordType.Email => InboundCategory.Email,
            SearchRecordType.Contract => InboundCategory.Contract,
            SearchRecordType.Delegation => InboundCategory.Delegation,
            SearchRecordType.Custody => InboundCategory.Custody,
            SearchRecordType.Mission => InboundCategory.Mission,
            SearchRecordType.Request => InboundCategory.Request,
            SearchRecordType.Complaint => InboundCategory.Complaint,
            _ => InboundCategory.Posta
        };
    }

    private void ExecuteClearFilters(object? parameter)
    {
        SearchQuery = string.Empty;
        SelectedRecordType = null;
        SelectedStatus = null;
        StartDate = null;
        EndDate = null;
        SearchCode = string.Empty;
        SearchSubject = string.Empty;
        SearchFrom = string.Empty;
        SearchTo = string.Empty;
        SearchTransferredTo = string.Empty;
        _ = ExecuteSearch(null);
    }

    private async void ExecuteUpdateStatus(object? parameter)
    {
        if (SelectedRecord is not Inbound selectedInbound || parameter is not CorrespondenceStatus newStatus) return;

        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var inbound = await context.Inbounds.FindAsync(selectedInbound.Id);
            if (inbound != null)
            {
                inbound.Status = newStatus;
                await context.SaveChangesAsync();
                selectedInbound.Status = newStatus;
                MessageBox.Show("تم تحديث الحالة بنجاح", "نجح", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في تحديث الحالة: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ExecuteSaveResponse(object? parameter)
    {
        // This command expects the InboundTransfer object as parameter
        if (parameter is not InboundTransfer transfer) return;

        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var trackedTransfer = await context.InboundTransfers.FindAsync(transfer.InboundId, transfer.EngineerId);
            if (trackedTransfer != null)
            {
                trackedTransfer.Response = transfer.Response;
                trackedTransfer.ResponseDate = DateTime.UtcNow;
                await context.SaveChangesAsync();
                transfer.ResponseDate = DateTime.UtcNow;
                MessageBox.Show("تم حفظ الرد بنجاح", "نجح", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في حفظ الرد: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportToExcel()
    {
        try
        {
            if (SearchResults == null || SearchResults.Count == 0)
            {
                MessageBox.Show("لا توجد نتائج للتصدير", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"SearchResults_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
                DefaultExt = ".xlsx"
            };

            if (dialog.ShowDialog() == true)
            {
                var firstItem = SearchResults.FirstOrDefault();
                if (firstItem == null) return;

                if (firstItem is Inbound)
                {
                    var inbounds = SearchResults.OfType<Inbound>().ToList();
                    _excelExportService.ExportInbounds(inbounds, dialog.FileName);
                }
                else if (firstItem is Outbound)
                {
                    var outbounds = SearchResults.OfType<Outbound>().ToList();
                    _excelExportService.ExportOutbounds(outbounds, dialog.FileName);
                }
                else if (firstItem is Meeting)
                {
                    var meetings = SearchResults.OfType<Meeting>().ToList();
                    _excelExportService.ExportMeetings(meetings, dialog.FileName);
                }
                else
                {
                    MessageBox.Show("نوع البيانات غير مدعوم للتصدير", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                MessageBox.Show("تم تصدير البيانات بنجاح!", "نجاح", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"حدث خطأ أثناء التصدير:\n{ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
