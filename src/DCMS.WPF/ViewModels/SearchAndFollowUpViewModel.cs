using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Helpers;
using Microsoft.Extensions.DependencyInjection;
using DCMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using DCMS.WPF.Services;
using DCMS.WPF.Views;

namespace DCMS.WPF.ViewModels;

public class SearchAndFollowUpViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly IServiceProvider _serviceProvider;
    private readonly NotificationService _notificationService;
    private readonly CurrentUserService _currentUserService;
    private readonly ExcelExportService _excelExportService;
    private readonly NumberingService _numberingService;

    private readonly ReportingService _reportingService;
    private readonly RecentItemsService _recentItemsService;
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
    private ObservableCollection<int> _availableYears;
    private int _selectedYear;
    private string _searchSubjectNumber = string.Empty;

    // Pagination fields
    private int _currentPage = 1;
    private int _pageSize = 50;
    private int _totalPages = 1;
    private int _totalRecords = 0;
    private string _errorMessage = string.Empty;

    public SearchAndFollowUpViewModel(IDbContextFactory<DCMSDbContext> contextFactory, IServiceProvider serviceProvider, NotificationService notificationService, CurrentUserService currentUserService, ExcelExportService excelExportService, NumberingService numberingService, RecentItemsService recentItemsService)
    {
        _contextFactory = contextFactory;
        _serviceProvider = serviceProvider;
        _notificationService = notificationService;
        _currentUserService = currentUserService;
        _excelExportService = excelExportService;
        _numberingService = numberingService;
        _recentItemsService = recentItemsService;
        _reportingService = serviceProvider.GetService(typeof(ReportingService)) as ReportingService ?? new ReportingService();
        _searchResults = new ObservableCollection<object>();
        _availableEngineers = new ObservableCollection<Engineer>();
        _availableYears = new ObservableCollection<int>();
        _selectedYear = DateTime.Now.Year; // Default to current year
        
        SearchCommand = new RelayCommand(async (p) => await ExecuteSearch(p));
        ClearFiltersCommand = new RelayCommand(ExecuteClearFilters);
        UpdateStatusCommand = new RelayCommand(ExecuteUpdateStatus);
        SaveResponseCommand = new RelayCommand(ExecuteSaveResponse);
        EditCommand = new RelayCommand(ExecuteEdit);
        ViewDetailsCommand = new RelayCommand(ExecuteViewDetails);
        ExportCommand = new RelayCommand(_ => ExportToPdf());

        // Pagination commands
        NextPageCommand = new RelayCommand(_ => GoToNextPage(), _ => CurrentPage < TotalPages);
        PreviousPageCommand = new RelayCommand(_ => GoToPreviousPage(), _ => CurrentPage > 1);
        FirstPageCommand = new RelayCommand(_ => GoToFirstPage(), _ => CurrentPage > 1);
        LastPageCommand = new RelayCommand(_ => GoToLastPage(), _ => CurrentPage < TotalPages);

        // Load initial data asynchronously
        _ = Task.Run(async () => 
        {
            try 
            {
                await LoadEngineers();
                await LoadYears();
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

    public string SearchSubjectNumber
    {
        get => _searchSubjectNumber;
        set => SetProperty(ref _searchSubjectNumber, value);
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

    public ObservableCollection<int> AvailableYears
    {
        get => _availableYears;
        set => SetProperty(ref _availableYears, value);
    }

    public int SelectedYear
    {
        get => _selectedYear;
        set
        {
            if (SetProperty(ref _selectedYear, value))
                _ = ExecuteSearch(null); // Auto-search when year changes
        }
    }

    public ICommand SearchCommand { get; }
    public ICommand ClearFiltersCommand { get; }
    public ICommand UpdateStatusCommand { get; }
    public ICommand SaveResponseCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand ViewDetailsCommand { get; }
    public ICommand ExportCommand { get; }

    // Pagination Commands
    public ICommand NextPageCommand { get; }
    public ICommand PreviousPageCommand { get; }
    public ICommand FirstPageCommand { get; }
    public ICommand LastPageCommand { get; }

    // Pagination Properties
    public int CurrentPage
    {
        get => _currentPage;
        set => SetProperty(ref _currentPage, value);
    }

    public int PageSize
    {
        get => _pageSize;
        set
        {
            if (SetProperty(ref _pageSize, value))
            {
                CurrentPage = 1;
                _ = ExecuteSearch(null);
            }
        }
    }

    public int TotalPages
    {
        get => _totalPages;
        set => SetProperty(ref _totalPages, value);
    }

    public int TotalRecords
    {
        get => _totalRecords;
        set => SetProperty(ref _totalRecords, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public string PaginationInfo => $"صفحة {CurrentPage} من {TotalPages} (إجمالي: {TotalRecords} سجل)";

    private void GoToNextPage()
    {
        if (CurrentPage < TotalPages)
        {
            CurrentPage++;
            _ = ExecuteSearch(null);
        }
    }

    private void GoToPreviousPage()
    {
        if (CurrentPage > 1)
        {
            CurrentPage--;
            _ = ExecuteSearch(null);
        }
    }

    private void GoToFirstPage()
    {
        if (CurrentPage != 1)
        {
            CurrentPage = 1;
            _ = ExecuteSearch(null);
        }
    }

    private void GoToLastPage()
    {
        if (CurrentPage != TotalPages)
        {
            CurrentPage = TotalPages;
            _ = ExecuteSearch(null);
        }
    }

    private void ExecuteEdit(object? parameter)
    {
        if (parameter is Inbound inbound)
        {
            var editVm = new EditFollowUpViewModel(_contextFactory, _notificationService, _currentUserService, inbound);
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
            var detailsVm = new InboundDetailsViewModel(_contextFactory, _serviceProvider, _notificationService, _currentUserService, _currentUserService.CurrentUser, inbound);
            var detailsView = new InboundDetailsView();
            detailsView.DataContext = detailsVm;
            
            detailsVm.RequestClose += () => detailsView.Close();

            detailsView.ShowDialog();
            
            // Add to Recent Items
            _recentItemsService.AddToRecent(inbound.Id.ToString(), inbound.Subject, RecentItemType.Inbound);
        }
        else if (parameter is Outbound outbound)
        {
            MessageBox.Show($"تفاصيل المراسلة الصادرة:\nرقم الموضوع: {outbound.SubjectNumber}\nالموضوع: {outbound.Subject}\nإلى: {outbound.ToEntity}", 
                "تفاصيل الصادر", MessageBoxButton.OK, MessageBoxImage.Information);
                
            // Add to Recent Items
            _recentItemsService.AddToRecent(outbound.Id.ToString(), outbound.Subject, RecentItemType.Outbound);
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

    private async Task LoadYears()
    {
        try
        {
            var years = await _numberingService.GetAvailableYearsAsync();

            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                AvailableYears.Clear();
                // Add "جميع السنوات" option as 0
                AvailableYears.Add(0);
                foreach (var year in years)
                {
                    AvailableYears.Add(year);
                }
            });
        }
        catch (Exception ex)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
                MessageBox.Show($"خطأ في تحميل السنوات: {ex.Message}", "خطأ", 
                    MessageBoxButton.OK, MessageBoxImage.Error));
        }
    }

    private async Task ExecuteSearch(object? parameter)
    {
        if (IsBusy) return;
        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            
            // Check if Outbound is selected
            if (_selectedRecordType == SearchRecordType.Outbound)
            {
                // Search in Outbound table with AsNoTracking for performance
                var query = context.Outbounds.AsNoTracking().AsQueryable();

                // Apply filters
                if (!string.IsNullOrWhiteSpace(SearchCode))
                {
                    query = query.Where(o => (o.Code ?? "").Contains(SearchCode));
                }

                if (!string.IsNullOrWhiteSpace(SearchSubjectNumber))
                {
                    query = query.Where(o => (o.SubjectNumber ?? "").Contains(SearchSubjectNumber));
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

                // Year Filter (0 = All years, otherwise filter by selected year)
                if (SelectedYear > 0)
                {
                    query = query.Where(o => o.OutboundDate.Year == SelectedYear);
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

                // Get total count for pagination
                var totalCount = await query.CountAsync();
                var results = await query
                    .OrderByDescending(o => o.OutboundDate)
                    .Skip((CurrentPage - 1) * PageSize)
                    .Take(PageSize)
                    .ToListAsync();
                
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    TotalRecords = totalCount;
                    TotalPages = (int)Math.Ceiling((double)totalCount / PageSize);
                    if (TotalPages == 0) TotalPages = 1;
                    OnPropertyChanged(nameof(PaginationInfo));
                    SearchResults = new ObservableCollection<object>(results);
                });
            }
            else
            {
                // Inbound Search (Both Specific Type and All Types)
                // Use AsNoTracking for performance
                var query = context.Inbounds
                    .AsNoTracking()
                    .Include(i => i.Transfers)
                    .ThenInclude(t => t.Engineer)
                    .Include(i => i.ResponsibleEngineers)
                    .ThenInclude(r => r.Engineer)
                    .AsQueryable();

                // 1. Apply Category Filter if selected
                if (_selectedRecordType.HasValue)
                {
                    var inboundCategory = ConvertToInboundCategory(_selectedRecordType.Value);
                    query = query.Where(i => i.Category == inboundCategory);
                }

                // 2. Apply Dynamic Filters (Common for all Inbounds)
                if (!string.IsNullOrWhiteSpace(SearchCode))
                {
                    query = query.Where(i => (i.Code ?? "").Contains(SearchCode));
                }

                if (!string.IsNullOrWhiteSpace(SearchSubjectNumber))
                {
                    query = query.Where(i => (i.SubjectNumber ?? "").Contains(SearchSubjectNumber));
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

                // Status Filter
                if (SelectedStatus.HasValue)
                {
                    query = query.Where(i => i.Status == SelectedStatus.Value);
                }

                // Year Filter (0 = All years, otherwise filter by selected year)
                if (SelectedYear > 0)
                {
                    query = query.Where(i => i.InboundDate.Year == SelectedYear);
                }

                // General Search
                if (!string.IsNullOrWhiteSpace(SearchQuery))
                {
                    query = query.Where(i => 
                        i.Subject.Contains(SearchQuery) || 
                        (i.Code ?? "").Contains(SearchQuery) ||
                        (i.FromEntity ?? "").Contains(SearchQuery) ||
                        i.SubjectNumber.Contains(SearchQuery));
                }

                // Get total count for pagination
                var totalCount = await query.CountAsync();
                
                // Fetch Results
                var results = await query
                    .OrderByDescending(i => i.InboundDate) // Default sort by newest
                    .Skip((CurrentPage - 1) * PageSize)
                    .Take(PageSize)
                    .ToListAsync();

                // Populate display fields from collections (Helper logic)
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
                    TotalRecords = totalCount;
                    TotalPages = (int)Math.Ceiling((double)totalCount / PageSize);
                    if (TotalPages == 0) TotalPages = 1;
                    OnPropertyChanged(nameof(PaginationInfo));
                    SearchResults = new ObservableCollection<object>(results);
                });
            }
        }
        catch (Exception ex)
        {
            var errorDetails = ex.InnerException?.Message ?? ex.Message;
            ErrorMessage = $"حدث خطأ: {errorDetails}";
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
                MessageBox.Show($"خطأ في البحث:\n{ex.Message}\n\nالتفاصيل:\n{ex.InnerException?.Message ?? "لا توجد تفاصيل إضافية"}", 
                    "خطأ في البحث", MessageBoxButton.OK, MessageBoxImage.Error));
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
        SearchTo = string.Empty;
        SearchTransferredTo = string.Empty;
        SearchSubjectNumber = string.Empty;
        _ = ExecuteSearch(null);
    }

    public void ApplyDashboardFilters(CorrespondenceStatus? status, string? engineer, bool onlyOverdue)
    {
        // Reset Logic
        ExecuteClearFilters(null);

        if (status.HasValue)
        {
            SelectedStatus = status.Value;
        }

        if (!string.IsNullOrEmpty(engineer))
        {
            SearchTransferredTo = engineer;
        }

        if (onlyOverdue)
        {
            // Set date range to find items older than 7 days
            // EndDate = Today - 7 days
            EndDate = DateTime.Now.AddDays(-7);
        }

        // Trigger search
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

    private void ExportToPdf()
    {
        try
        {
            if (SearchResults == null || SearchResults.Count == 0)
            {
                MessageBox.Show("لا توجد نتائج للتصدير", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Validate Transferred To selection
            if (string.IsNullOrWhiteSpace(SearchTransferredTo))
            {
                MessageBox.Show("يجب اختيار اسم المهندس 'محول إلى' أولاً لاستخراج تقرير المراسلات المحولة إليه.", 
                    "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Sanitize filename (replace invalid chars like /, \, :, *, ?, ", <, >, | with -)
            var safeName = string.Join("-", SearchTransferredTo.Split(Path.GetInvalidFileNameChars()));
            
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PDF Files (*.pdf)|*.pdf",
                FileName = $"TransferredReport_{safeName}_{DateTime.Now:yyyyMMdd}.pdf",
                DefaultExt = ".pdf"
            };

            if (dialog.ShowDialog() == true)
            {
                var searchItems = SearchResults.OfType<Inbound>().Select(i => new SearchItem
                {
                    SubjectNumber = i.SubjectNumber,
                    Subject = i.Subject,
                    Date = i.InboundDate,
                    FromEntity = i.FromEntity ?? "",
                    ResponsibleEngineer = i.ResponsibleEngineer ?? "",
                    TransferredTo = i.TransferredTo ?? "",
                    Reply = i.Reply ?? "",
                    Status = i.Status.ToString()
                }).ToList();

                // Generate Title
                string title = $"تقرير المراسلات المحولة للمهندس/ {SearchTransferredTo}";

                _reportingService.GenerateSearchReport(dialog.FileName, title, searchItems, SearchTransferredTo);

                MessageBox.Show("تم تصدير التقرير PDF بنجاح!", "نجاح", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"حدث خطأ أثناء التصدير:\n{ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
