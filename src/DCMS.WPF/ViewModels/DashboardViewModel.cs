using System.Collections.ObjectModel;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.EntityFrameworkCore;
using System.Windows.Input;
using DCMS.WPF.Services;
using DCMS.Domain.Entities;
using Microsoft.Win32;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using DCMS.Application.Interfaces;
using CommunityToolkit.Mvvm.Messaging;
using DCMS.WPF.Messages;

namespace DCMS.WPF.ViewModels;

public class DashboardViewModel : ViewModelBase, IRecipient<DashboardRefreshMessage>
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly Services.ReportingService _reportingService;
    private readonly Services.AiRoiReportService _aiRoiReportService;
    private readonly IServiceProvider _serviceProvider;

    private int _totalInboundToday;
    private int _totalInboundMonth;
    private int _totalOutboundToday;
    private int _totalOutboundMonth;
    private int _ongoingTasks;
    private int _closedTasks;
    private int _overdueTasks;
    private int _upcomingMeetings;
    private double _responseRate;
    private double _averageResponseTime;
    private ObservableCollection<UserPerformanceItem> _userPerformance = new();
    private SlaSummary _slaSummary = new();
    private bool _isBusy;
    private double _aiHoursSaved;
    private int _aiTotalTokens;
    private double _aiSuccessRate;
    private string _aiInsights = string.Empty;
    private SeriesCollection _externalDistributionSeries = new();
    private string[] _externalDistributionLabels = Array.Empty<string>();

    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public SeriesCollection ExternalDistributionSeries { get => _externalDistributionSeries; set => SetProperty(ref _externalDistributionSeries, value); }
    public string[] ExternalDistributionLabels { get => _externalDistributionLabels; set => SetProperty(ref _externalDistributionLabels, value); }

    public event EventHandler<SearchNavigationArgs>? RequestNavigation;

    public class SearchNavigationArgs : EventArgs
    {
        public CorrespondenceStatus? Status { get; set; }
        public string? Engineer { get; set; }
        public bool OnlyOverdue { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? Entity { get; set; }
        public bool OnlyOutbound { get; set; }
    }

    public ExecutiveAnalysisViewModel ExecutiveAnalysisViewModel { get; }

    public DashboardViewModel(
        IDbContextFactory<DCMSDbContext> contextFactory,
        Services.ReportingService reportingService,
        ExecutiveAnalysisViewModel executiveAnalysisViewModel,
        Services.AiRoiReportService aiRoiReportService,
        IServiceProvider serviceProvider) // Inject
    {
        _contextFactory = contextFactory;
        _reportingService = reportingService;
        _aiRoiReportService = aiRoiReportService;
        _serviceProvider = serviceProvider;
        ExecutiveAnalysisViewModel = executiveAnalysisViewModel;
        
        InboundOutboundSeries = new SeriesCollection();
        InboundOutboundLabels = Array.Empty<string>();
        StatusSeries = new SeriesCollection();
        WorkloadSeries = new SeriesCollection();
        EngineerLabels = Array.Empty<string>();
        TaskAgingSeries = new SeriesCollection();
        AgingLabels = Array.Empty<string>();
        
        // AI Analytics
        AiTaskBreakdownSeries = new SeriesCollection();
        AiUsageTrendSeries = new SeriesCollection();
        AiUsageTrendLabels = Array.Empty<string>();
        AiPerformanceComparisonSeries = new SeriesCollection();
        AiPerformanceLabels = Array.Empty<string>();
        
        ExternalDistributionSeries = new SeriesCollection();
        ExternalDistributionLabels = Array.Empty<string>();

        YFormatter = value => value.ToString("N0");

        DataClickCommand = new RelayCommand<object>(OnChartPointClick);
        ExportRoiReportCommand = new RelayCommand(async _ => await ExecuteExportRoiReport());
        ExportComprehensiveReportCommand = new RelayCommand(async _ => await ExecuteExportComprehensiveReport());
        GenerateExecutiveSummaryCommand = new RelayCommand(async _ => await ExecuteGenerateExecutiveSummary());
        RefreshCommand = new RelayCommand(async _ => await ExecuteRefresh());
        NavigateToSearchCommand = new RelayCommand<object>(ExecuteNavigateToSearch);
        
        // Initial load
        _ = LoadDashboardData();
        
        // Register for Messenger updates (real-time refresh when items change)
        WeakReferenceMessenger.Default.Register<DashboardRefreshMessage>(this);
    }

    /// <summary>
    /// Called when an inbound item is saved or status changes. Refreshes dashboard data.
    /// </summary>
    public void Receive(DashboardRefreshMessage message)
    {
        System.Diagnostics.Debug.WriteLine($"[Dashboard] Received refresh message for Inbound ID: {message.Value}");
        _ = LoadDashboardData();
    }

    public int TotalInboundToday { get => _totalInboundToday; set => SetProperty(ref _totalInboundToday, value); }
    public int TotalInboundMonth { get => _totalInboundMonth; set => SetProperty(ref _totalInboundMonth, value); }
    public int TotalOutboundToday { get => _totalOutboundToday; set => SetProperty(ref _totalOutboundToday, value); }
    public int TotalOutboundMonth { get => _totalOutboundMonth; set => SetProperty(ref _totalOutboundMonth, value); }
    public int OngoingTasks { get => _ongoingTasks; set => SetProperty(ref _ongoingTasks, value); }
    public int ClosedTasks { get => _closedTasks; set => SetProperty(ref _closedTasks, value); }
    public int OverdueTasks { get => _overdueTasks; set => SetProperty(ref _overdueTasks, value); }
    public int UpcomingMeetings { get => _upcomingMeetings; set => SetProperty(ref _upcomingMeetings, value); }
    public double ResponseRate { get => _responseRate; set => SetProperty(ref _responseRate, value); }
    public double AverageResponseTime { get => _averageResponseTime; set => SetProperty(ref _averageResponseTime, value); }
    public ObservableCollection<UserPerformanceItem> UserPerformance { get => _userPerformance; set => SetProperty(ref _userPerformance, value); }
    public SlaSummary SlaSummary { get => _slaSummary; set => SetProperty(ref _slaSummary, value); }

    public SeriesCollection InboundOutboundSeries { get; set; }
    public string[] InboundOutboundLabels { get; set; }
    public Func<double, string> YFormatter { get; set; }

    public SeriesCollection StatusSeries { get; set; }

    public SeriesCollection WorkloadSeries { get; set; }
    public string[] EngineerLabels { get; set; }

    public SeriesCollection TaskAgingSeries { get; set; }
    public string[] AgingLabels { get; set; }

    // AI Analytics
    public double AiHoursSaved { get => _aiHoursSaved; set { if (SetProperty(ref _aiHoursSaved, value)) OnPropertyChanged(nameof(FteImpact)); } }
    public int AiTotalTokens { get => _aiTotalTokens; set => SetProperty(ref _aiTotalTokens, value); }
    public double AiSuccessRate { get => _aiSuccessRate; set => SetProperty(ref _aiSuccessRate, value); }
    public string AiInsights { get => _aiInsights; set => SetProperty(ref _aiInsights, value); }
    public double FteImpact => AiHoursSaved / 176.0; // Monthly baseline

    public SeriesCollection AiTaskBreakdownSeries { get; set; }
    public SeriesCollection AiUsageTrendSeries { get; set; }
    public string[] AiUsageTrendLabels { get; set; }
    public SeriesCollection AiPerformanceComparisonSeries { get; set; }
    public string[] AiPerformanceLabels { get; set; }
    
    public ICommand ExportComprehensiveReportCommand { get; }
    
    public ICommand DataClickCommand { get; }
    public ICommand ExportRoiReportCommand { get; }
    public ICommand GenerateExecutiveSummaryCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand NavigateToSearchCommand { get; }

    private async Task ExecuteRefresh()
    {
        await LoadDashboardData();
    }

    private void ExecuteNavigateToSearch(object? parameter)
    {
        if (parameter is not string key) return;
        
        var args = new SearchNavigationArgs();
        var now = DateTime.UtcNow;
        var today = now.Date;
        var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        switch (key)
        {
            case "InboundToday":
                args.FromDate = today;
                break;
            case "InboundMonth":
                args.FromDate = startOfMonth;
                break;
            case "Ongoing":
                args.Status = CorrespondenceStatus.InProgress;
                break;
            case "Closed":
                args.Status = CorrespondenceStatus.Closed;
                break;
            case "Overdue":
                args.OnlyOverdue = true;
                break;
            case "OutboundToday":
                args.OnlyOutbound = true;
                args.FromDate = today;
                break;
            case "UpcomingMeetings":
                // This would navigate to a calendar view or specialized search
                // For now, let's keep it placeholder or navigate to today's search
                args.FromDate = today;
                break;
        }

        RequestNavigation?.Invoke(this, args);
    }

    private void OnChartPointClick(object? p)
    {
        if (p is ChartPoint point)
        {
            // Handle Pie Charts (Status and External Distribution)
            if (point.SeriesView is PieSeries pieSeries)
            {
                var title = pieSeries.Title;
                
                // If it's a status, navigate by status
                var status = GetStatusFromArabicName(title);
                if (status.HasValue)
                {
                    RequestNavigation?.Invoke(this, new SearchNavigationArgs { Status = status });
                }
                else
                {
                    // Otherwise assume it's an external entity from the distribution chart
                    RequestNavigation?.Invoke(this, new SearchNavigationArgs { Entity = title });
                }
            }
            else if (point.SeriesView is ColumnSeries colSeries && WorkloadSeries.Contains(colSeries))
            {
                // This is trickier because X-Axis is labels, not series title.
                // For ColumnSeries in Cartesian, the point.X is the index in Labels array.
                // But here we have 2 series (Open, Closed) sharing X-axis labels.
                
                int engineerIndex = (int)point.X;
                if (engineerIndex >= 0 && engineerIndex < EngineerLabels.Length)
                {
                    var engineerName = EngineerLabels[engineerIndex];
                    RequestNavigation?.Invoke(this, new SearchNavigationArgs { Engineer = engineerName });
                }
            }
        }
    }

    private CorrespondenceStatus? GetStatusFromArabicName(string arabicName)
    {
        return arabicName switch
        {
            "جديد" => CorrespondenceStatus.New,
            "جاري" => CorrespondenceStatus.InProgress,
            "مكتمل" => CorrespondenceStatus.Completed,
            "مغلق" => CorrespondenceStatus.Closed,
            _ => null
        };
    }

    private async Task LoadDashboardData()
    {
        try 
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var now = DateTime.UtcNow;
            var today = now.Date;
            var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            var currentUserService = _serviceProvider.GetRequiredService<Services.CurrentUserService>();
            var currentUser = currentUserService.CurrentUser;
            
            // Try to find if the current user is an Engineer
            Engineer? currentEngineer = null;
            if (currentUser != null)
            {
                currentEngineer = await context.Engineers
                    .FirstOrDefaultAsync(e => e.FullName == currentUser.FullName);
            }

            // Isolate AI Analytics loading to ensure it works even if regular KPIs have issues
            try 
            {
                await LoadAiAnalyticsData(context, now);
            }
            catch (Exception aiEx)
            {
                System.Diagnostics.Debug.WriteLine($"AI Analytics Load Error: {aiEx.Message}");
            }

            // KPIs - Personalized if current user is an Engineer
            IQueryable<Inbound> inboundQuery = context.Inbounds;
            if (currentEngineer != null && currentUser?.Role != UserRole.Admin && currentUser?.Role != UserRole.OfficeManager && currentUser?.Role != UserRole.TechnicalManager)
            {
                // Engineers/Staff see only their items in KPI cards
                inboundQuery = context.Inbounds.Where(i => 
                    context.InboundResponsibleEngineers.Any(ire => ire.InboundId == i.Id && ire.EngineerId == currentEngineer.Id) ||
                    i.ResponsibleEngineer == currentEngineer.FullName);
            }

            TotalInboundToday = await inboundQuery.CountAsync(i => i.InboundDate >= today);
            TotalInboundMonth = await inboundQuery.CountAsync(i => i.InboundDate >= startOfMonth);
            TotalOutboundToday = await context.Outbounds.CountAsync(o => o.OutboundDate >= today && (currentEngineer == null || o.CreatedByUserId == currentUser.Id));
            TotalOutboundMonth = await context.Outbounds.CountAsync(o => o.OutboundDate >= startOfMonth && (currentEngineer == null || o.CreatedByUserId == currentUser.Id));
            
            OngoingTasks = await inboundQuery.CountAsync(i => i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress);
            ClosedTasks = await inboundQuery.CountAsync(i => i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed);
            
            // Overdue tasks (older than 7 days and still open)
            var sevenDaysAgo = now.AddDays(-7);
            OverdueTasks = await inboundQuery.CountAsync(i => 
                i.InboundDate < sevenDaysAgo && 
                (i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress));
            
            // Upcoming meetings (next 7 days)
            var sevenDaysLater = now.AddDays(7);
            UpcomingMeetings = await context.Meetings.CountAsync(m => 
                m.StartDateTime >= now && m.StartDateTime <= sevenDaysLater);
            
            // Response rate (closed tasks / total tasks)
            var totalTasksPerUser = await inboundQuery.CountAsync();
            ResponseRate = totalTasksPerUser > 0 ? (double)ClosedTasks / totalTasksPerUser * 100 : 0;

            // Average Response Time (Days) - for completed/closed items
            var completedItems = await inboundQuery
                .Where(i => i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed)
                .Select(i => new { i.InboundDate, i.UpdatedAt })
                .ToListAsync();

            if (completedItems.Any())
            {
                var totalDays = completedItems.Sum(i => (i.UpdatedAt - i.InboundDate).TotalDays);
                AverageResponseTime = totalDays / completedItems.Count;
            }
            else
            {
                AverageResponseTime = 0;
            }

            // Advanced KPI & User Performance
        try 
        {
            await LoadAdvancedMetrics(context, now);
        }
        catch (Exception advEx)
        {
            System.Diagnostics.Debug.WriteLine($"Advanced Metrics Load Error: {advEx.Message}");
        }

        // Charts: Inbound vs Outbound (Last 6 Months)
            var last6Months = Enumerable.Range(0, 6).Select(i => now.AddMonths(-i)).OrderBy(d => d).ToList();
            var inboundValues = new ChartValues<int>();
            var outboundValues = new ChartValues<int>();
            var labels = new List<string>();

            foreach (var date in last6Months)
            {
                var start = new DateTime(date.Year, date.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                var end = start.AddMonths(1).AddTicks(-1);
                
                inboundValues.Add(await context.Inbounds.CountAsync(i => i.InboundDate >= start && i.InboundDate <= end));
                outboundValues.Add(await context.Outbounds.CountAsync(o => o.OutboundDate >= start && o.OutboundDate <= end));
                labels.Add(date.ToString("MMM"));
            }

            InboundOutboundSeries.Clear();
            InboundOutboundSeries.Add(new ColumnSeries { Title = "وارد", Values = inboundValues });
            InboundOutboundSeries.Add(new ColumnSeries { Title = "صادر", Values = outboundValues });
            InboundOutboundLabels = labels.ToArray();
            OnPropertyChanged(nameof(InboundOutboundLabels));

            // Pie Chart: Status Distribution
            var statusGroups = await context.Inbounds
                .GroupBy(i => i.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();

            StatusSeries.Clear();
            foreach (var item in statusGroups)
            {
                StatusSeries.Add(new PieSeries
                {
                    Title = GetStatusArabicName(item.Status),
                    Values = new ChartValues<int> { item.Count },
                    DataLabels = true
                });
            }

            // Workload: Engineers - Only show the main responsible engineers
            var engineers = await context.Engineers
                .Where(e => e.IsResponsibleEngineer)
                .OrderBy(e => e.FullName)
                .ToListAsync();
            
            System.Diagnostics.Debug.WriteLine($"Found {engineers.Count} main engineers");

            var openValues = new ChartValues<int>();
            var closedValues = new ChartValues<int>();
            var engLabels = new List<string>();

            foreach (var engineer in engineers)
            {
                // Count Open tasks (New + InProgress) - using junction table
                var openTasks = await context.InboundResponsibleEngineers
                    .Include(ire => ire.Inbound)
                    .CountAsync(ire => ire.EngineerId == engineer.Id && 
                        (ire.Inbound.Status == CorrespondenceStatus.New || ire.Inbound.Status == CorrespondenceStatus.InProgress));
                
                // Count Closed tasks (Completed + Closed) - using junction table
                var closedTasks = await context.InboundResponsibleEngineers
                    .Include(ire => ire.Inbound)
                    .CountAsync(ire => ire.EngineerId == engineer.Id && 
                        (ire.Inbound.Status == CorrespondenceStatus.Completed || ire.Inbound.Status == CorrespondenceStatus.Closed));
                
                System.Diagnostics.Debug.WriteLine($"Engineer: {engineer.FullName}, Open: {openTasks}, Closed: {closedTasks}");

                engLabels.Add(engineer.FullName);
                openValues.Add(openTasks);
                closedValues.Add(closedTasks);
            }

            System.Diagnostics.Debug.WriteLine($"Total labels: {engLabels.Count}");
            
            WorkloadSeries.Clear();
            WorkloadSeries.Add(new ColumnSeries { Title = "مفتوحة", Values = openValues });
            WorkloadSeries.Add(new ColumnSeries { Title = "مغلقة", Values = closedValues });
            EngineerLabels = engLabels.ToArray();
            OnPropertyChanged(nameof(EngineerLabels));
            OnPropertyChanged(nameof(WorkloadSeries));
            
            System.Diagnostics.Debug.WriteLine($"Workload chart updated with {WorkloadSeries.Count} series");

            // Task Aging Chart (0-3, 4-7, >7 days)
            var openTasksList = await context.Inbounds
                .Where(i => i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress)
                .Select(i => i.InboundDate)
                .ToListAsync();

            var normalCount = 0; // 0-3 days
            var warningCount = 0; // 4-7 days
            var criticalCount = 0; // > 7 days

            foreach (var date in openTasksList)
            {
                var age = (now - date).TotalDays;
                if (age <= 3) normalCount++;
                else if (age <= 7) warningCount++;
                else criticalCount++;
            }

            TaskAgingSeries.Clear();
            TaskAgingSeries.Add(new ColumnSeries 
            { 
                Title = "طبيعي (0-3 أيام)", 
                Values = new ChartValues<int> { normalCount },
                Fill = System.Windows.Media.Brushes.Green
            });
            TaskAgingSeries.Add(new ColumnSeries 
            { 
                Title = "متوسط (4-7 أيام)", 
                Values = new ChartValues<int> { warningCount },
                Fill = System.Windows.Media.Brushes.Orange
            });
            TaskAgingSeries.Add(new ColumnSeries 
            { 
                Title = "متأخر (> 7 أيام)", 
                Values = new ChartValues<int> { criticalCount },
                Fill = System.Windows.Media.Brushes.Red
            });
            
            AgingLabels = new[] { "توزيع الأعمار" }; // Just one X-axis group
            OnPropertyChanged(nameof(AgingLabels));
            OnPropertyChanged(nameof(TaskAgingSeries));

            // elite AI analytics - Already called above for isolation
            // await LoadAiAnalyticsData(context, now);

            // Dynamic External Distribution Chart (Top 10 + Others)
            var externalTransfers = await context.InboundTransfers
                .Include(t => t.Engineer)
                .Where(t => t.Engineer.IsResponsibleEngineer == false) // Not the main 5
                .GroupBy(t => t.Engineer.FullName)
                .Select(g => new { Name = g.Key, Count = g.Count() })
                .OrderByDescending(g => g.Count)
                .ToListAsync();

            var top10 = externalTransfers.Take(10).ToList();
            var others = externalTransfers.Skip(10).Sum(e => e.Count);

            ExternalDistributionSeries.Clear();
            var extLabels = new List<string>();
            var extValues = new ChartValues<int>();

            foreach (var item in top10)
            {
                extLabels.Add(item.Name);
                extValues.Add(item.Count);
                ExternalDistributionSeries.Add(new PieSeries { Title = item.Name, Values = new ChartValues<int> { item.Count }, DataLabels = true });
            }

            if (others > 0)
            {
                extLabels.Add("أخرى");
                extValues.Add(others);
                ExternalDistributionSeries.Add(new PieSeries { Title = "أخرى", Values = new ChartValues<int> { others }, DataLabels = true });
            }
            ExternalDistributionLabels = extLabels.ToArray();
            OnPropertyChanged(nameof(ExternalDistributionLabels));
            OnPropertyChanged(nameof(ExternalDistributionSeries));
        }
        catch (Exception ex)
        {
            // Handle error
            System.Diagnostics.Debug.WriteLine($"Dashboard Load Error: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
        }
    }

    private async Task LoadAdvancedMetrics(DCMSDbContext context, DateTime now)
    {
        // 1. SLA Summary (focus on last 30 days)
        var last30Days = now.AddDays(-30);
        var recentInbounds = await context.Inbounds
            .Include(i => i.Transfers)
            .Where(i => i.InboundDate >= last30Days)
            .AsNoTracking()
            .ToListAsync();

        var sla = new SlaSummary { TotalInbounds = recentInbounds.Count };
        
        int closedWithinSla = 0;
        double totalLeadTimeDays = 0;
        int leadTimeCount = 0;

        foreach (var i in recentInbounds)
        {
            var firstAction = i.Transfers.OrderBy(t => t.TransferDate).FirstOrDefault()?.TransferDate;
            if (firstAction.HasValue)
            {
                totalLeadTimeDays += (firstAction.Value - i.InboundDate).TotalDays;
                leadTimeCount++;
            }

            bool isCompleted = i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed;
            if (isCompleted)
            {
                // Action SLA: 48 hours (2 days)
                // Cycle SLA: 7 days
                var leadTimeHours = firstAction.HasValue ? (firstAction.Value - i.InboundDate).TotalHours : (i.UpdatedAt - i.InboundDate).TotalHours;
                var cycleTimeDays = (i.UpdatedAt - i.InboundDate).TotalDays;

                if (leadTimeHours <= 48 && cycleTimeDays <= 7)
                {
                    closedWithinSla++;
                }
            }
        }

        sla.ClosedWithinSla = closedWithinSla;
        sla.AverageLeadTimeDays = leadTimeCount > 0 ? totalLeadTimeDays / leadTimeCount : 0;
        SlaSummary = sla;

        // 2. User Performance (FollowUpStaff only, as requested)
        var relevantUsers = await context.Users
            .Where(u => u.Role == UserRole.FollowUpStaff)
            .ToListAsync();
            
        var performanceList = new List<UserPerformanceItem>();

        foreach (var user in relevantUsers)
        {
            var registered = await context.Inbounds.CountAsync(i => i.CreatedByUserId == user.Id && i.CreatedAt >= last30Days);
            var actions = await context.InboundTransfers.CountAsync(t => t.CreatedByUserId == user.Id && t.TransferDate >= last30Days);
            var closures = await context.Inbounds.CountAsync(i => i.UpdatedByUserId == user.Id && 
                                                               i.UpdatedAt >= last30Days && 
                                                               (i.Status == CorrespondenceStatus.Closed || i.Status == CorrespondenceStatus.Completed));

            int activityCount = registered + actions + closures;

            performanceList.Add(new UserPerformanceItem
            {
                UserName = user.FullName ?? user.Username,
                Registrations = registered,
                Actions = actions,
                Closures = closures,
                TotalActivity = activityCount
            });
        }

        UserPerformance = new ObservableCollection<UserPerformanceItem>(performanceList.OrderByDescending(p => p.TotalActivity));
    }

    private async Task<string> GetDashboardContextForAi(DCMSDbContext context)
    {
        var sb = new System.Text.StringBuilder();
        var now = DateTime.UtcNow;
        var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        sb.AppendLine("# إحصائيات النظام الحالية");
        sb.AppendLine($"التاريخ: {now:yyyy-MM-dd HH:mm}");
        sb.AppendLine();

        sb.AppendLine("## مؤشرات الأداء العامة (KPIs)");
        sb.AppendLine($"- إجمالي الوارد هذا الشهر: {await context.Inbounds.CountAsync(i => i.InboundDate >= startOfMonth)}");
        sb.AppendLine($"- الموضوعات الجارية حالياً: {await context.Inbounds.CountAsync(i => i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress)}");
        sb.AppendLine($"- الموضوعات المغلقة: {await context.Inbounds.CountAsync(i => i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed)}");
        var sevenDaysAgo = now.AddDays(-7);
        sb.AppendLine($"- المتأخرات (+7 أيام): {await context.Inbounds.CountAsync(i => i.InboundDate < sevenDaysAgo && (i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress))}");
        sb.AppendLine();

        sb.AppendLine("## أداء المهندسين المسئولين (Workload)");
        var engineers = await context.Engineers.Where(e => e.IsResponsibleEngineer).ToListAsync();
        foreach (var eng in engineers)
        {
            var open = await context.InboundResponsibleEngineers.CountAsync(ire => ire.EngineerId == eng.Id && (ire.Inbound.Status == CorrespondenceStatus.New || ire.Inbound.Status == CorrespondenceStatus.InProgress));
            var closed = await context.InboundResponsibleEngineers.CountAsync(ire => ire.EngineerId == eng.Id && (ire.Inbound.Status == CorrespondenceStatus.Completed || ire.Inbound.Status == CorrespondenceStatus.Closed));
            sb.AppendLine($"- {eng.FullName}: جاري ({open})، منجز ({closed})");
        }
        sb.AppendLine();

        sb.AppendLine("## أداء موظفي المتابعة (Staff Performance)");
        var staffUsers = await context.Users.Where(u => u.Role == UserRole.FollowUpStaff).ToListAsync();
        foreach (var user in staffUsers)
        {
            var regs = await context.Inbounds.CountAsync(i => i.CreatedByUserId == user.Id && i.CreatedAt >= startOfMonth);
            var actions = await context.InboundTransfers.CountAsync(t => t.CreatedByUserId == user.Id && t.TransferDate >= startOfMonth);
            var closures = await context.Inbounds.CountAsync(i => i.UpdatedByUserId == user.Id && (i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed) && i.UpdatedAt >= startOfMonth);
            sb.AppendLine($"- {user.FullName ?? user.Username}: تسجيل ({regs})، تحويلات ({actions})، إغلاق ({closures})");
        }
        sb.AppendLine();

        sb.AppendLine("## التوزيع الخارجي (External Distribution)");
        var external = await context.InboundTransfers
            .Include(t => t.Engineer)
            .Where(t => t.Engineer.IsResponsibleEngineer == false && t.TransferDate >= startOfMonth)
            .GroupBy(t => t.Engineer.FullName)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count)
            .Take(10)
            .ToListAsync();
        foreach (var ext in external)
        {
            sb.AppendLine($"- {ext.Name}: {ext.Count} موضوع");
        }

        return sb.ToString();
    }

    private async Task ExecuteGenerateExecutiveSummary()
    {
        if (IsBusy) return;
        IsBusy = true;
        AiInsights = "⏳ جاري تجميع البيانات وتحليلها...";

        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var dashboardContext = await GetDashboardContextForAi(context);
            
            var aiService = _serviceProvider.GetRequiredService<IAiService>();
            var prompt = $@"أنت محلل إداري ذكي لنظام إدارة المراسلات (DCMS).
حلل البيانات التالية بدقة وقدم تقريراً إدارياً شاملاً باللغة العربية.

{dashboardContext}

المطلوب في التقرير:
1. تحليل ضغط العمل (Bottlenecks) لكل مهندس واقتراح إعادة توزيع للمهام إذا لزم الأمر لتحقيق العدالة.
2. تقييم إنتاجية موظفي المتابعة وتسليط الضوء على المتميزين.
3. رصد حالة المتأخرات وتقديم توصيات فورية للتعامل معها.
4. رصد حجم الموضوعات المحولة للجهات الخارجية.
5. تقديم مقترحات عملية لتحسين كفاءة العمل بناءً على الأرقام فقط.

ملاحظات هامة:
- لا تعلق على جودة النظام التقنية، ركز فقط على العمليات والبيانات.
- استخدم تنسيق Markdown (عناوين، نقاط، جداول).
- كن صريحاً ومباشراً في التوصيات (مثلاً: 'نقترح تحويل 30% من معاملات كرم إلى هدير لتقليل التكدس').";

            var response = await aiService.GetResponseAsync(prompt, new List<ChatMessage>());
            AiInsights = response.Content;
        }
        catch (Exception ex)
        {
            AiInsights = $"❌ فشل توليد الملخص: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }


    private async Task LoadAiAnalyticsData(DCMSDbContext context, DateTime now)
    {
        var logs = await context.AiRequestLogs.ToListAsync();
        if (!logs.Any()) return;

        // KPI Calculations
        AiHoursSaved = logs.Sum(l => l.SecondsSaved) / 3600.0;
        AiTotalTokens = logs.Sum(l => l.PromptTokens + l.CompletionTokens);
        AiSuccessRate = (double)logs.Count(l => l.IsSuccess) / logs.Count * 100;

        // 1. Task Breakdown (Pie Chart)
        AiTaskBreakdownSeries.Clear();
        var toolGroups = logs
            .Where(l => l.ActionExecuted != "None" && l.ActionExecuted != null)
            .SelectMany(l => l.ActionExecuted!.Split(", "))
            .GroupBy(a => a)
            .OrderByDescending(g => g.Count());

        foreach (var group in toolGroups)
        {
            AiTaskBreakdownSeries.Add(new PieSeries
            {
                Title = GetToolArabicName(group.Key),
                Values = new ChartValues<int> { group.Count() },
                DataLabels = true
            });
        }

        // 2. Usage Trend (Last 30 Days)
        AiUsageTrendSeries.Clear();
        var usageValues = new ChartValues<int>();
        var trendLabels = new List<string>();
        for (int i = 29; i >= 0; i--)
        {
            var date = now.AddDays(-i).Date;
            var startOfDate = new DateTime(date.Year, date.Month, date.Day, 0, 0, 0, DateTimeKind.Utc);
            var endOfDate = startOfDate.AddDays(1).AddTicks(-1);
            
            usageValues.Add(logs.Count(l => l.CreatedAt >= startOfDate && l.CreatedAt <= endOfDate));
            if (i % 5 == 0) trendLabels.Add(date.ToString("MM/dd"));
            else trendLabels.Add("");
        }
        AiUsageTrendSeries.Add(new LineSeries { Title = "عدد التفاعلات", Values = usageValues });
        AiUsageTrendLabels = trendLabels.ToArray();
        OnPropertyChanged(nameof(AiUsageTrendLabels));

        // 3. Performance Comparison (Before vs After)
        // Average manual time (baseline) vs AI response time
        // We'll show a comparison of "Time to Outcome"
        AiPerformanceComparisonSeries.Clear();
        AiPerformanceLabels = new[] { "متوسط وقت الوصول للمعلومة (ثواني)" };
        
        AiPerformanceComparisonSeries.Add(new RowSeries 
        { 
            Title = "البحث اليدوي (تقديري)", 
            Values = new ChartValues<double> { 300 }, // 5 minutes
            Fill = System.Windows.Media.Brushes.Gray
        });
        AiPerformanceComparisonSeries.Add(new RowSeries 
        { 
            Title = "البحث بالذكاء الاصطناعي", 
            Values = new ChartValues<double> { 5 }, // 5 seconds average
            Fill = System.Windows.Media.Brushes.Teal
        });
        OnPropertyChanged(nameof(AiPerformanceLabels));

        // Insights Narrative
        AiInsights = $"لقد وفر النظام ذكاءً اصطناعياً قام بتوفير {AiHoursSaved:F1} ساعة عمل. محرك البحث الذكي عالج {logs.Count} طلب بنسبة نجاح {AiSuccessRate:F0}%.";
    }

    private string GetToolArabicName(string toolName)
    {
        return toolName switch
        {
            "SearchCorrespondences" => "بحث مراسلات",
            "SearchMeetings" => "بحث اجتماعات",
            "GetCorrespondenceDetails" => "تلخيص مراسلة",
            "GetMeetingDetails" => "تلخيص اجتماع",
            "CategorizeCorrespondence" => "تصنيف آلي",
            _ => toolName
        };
    }

    private string GetStatusArabicName(CorrespondenceStatus status)
    {
        return status switch
        {
            CorrespondenceStatus.New => "جديد",
            CorrespondenceStatus.InProgress => "جاري",
            CorrespondenceStatus.Completed => "مكتمل",
            CorrespondenceStatus.Closed => "مغلق",
            _ => status.ToString()
        };
    }

    private async Task ExecuteExportRoiReport()
    {
        try
        {
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "PDF Files (*.pdf)|*.pdf",
                FileName = $"DCMS_AI_ROI_Report_{DateTime.Now:yyyyMMdd}.pdf",
                Title = "تصدير تقرير الإنجاز"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                var now = DateTime.UtcNow;
                var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                
                var logs = await context.AiRequestLogs
                    .Where(l => l.CreatedAt >= monthStart)
                    .ToListAsync();

                var toolUsage = logs
                    .Where(l => l.ActionExecuted != "None" && l.ActionExecuted != null)
                    .SelectMany(l => l.ActionExecuted!.Split(", "))
                    .GroupBy(a => a)
                    .Select(g => new ToolUsageStats
                    {
                        ToolNameAR = GetToolArabicName(g.Key),
                        Count = g.Count(),
                        HoursSaved = blogs_saved_time(logs, g.Key) / 3600.0
                    })
                    .ToList();

                var reportData = new RoiReportData
                {
                    TotalHoursSaved = AiHoursSaved,
                    FteImpact = FteImpact,
                    SuccessRate = AiSuccessRate,
                    Narrative = AiInsights,
                    ToolUsage = toolUsage
                };

                _aiRoiReportService.GenerateReport(saveFileDialog.FileName, reportData);
                
                System.Windows.MessageBox.Show("تم تصدير التقرير بنجاح!", "نجاح", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                
                // Open the file
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(saveFileDialog.FileName) { UseShellExecute = true });
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"خطأ أثناء تصدير التقرير: {ex.Message}", "خطأ", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    private async Task ExecuteExportComprehensiveReport()
    {
        try
        {
            var saveFileDialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PDF Files (*.pdf)|*.pdf",
                FileName = $"DCMS_System_Executive_Report_{DateTime.Now:yyyyMMdd}.pdf",
                Title = "تصدير تقرير النظام الشامل"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                IsBusy = true;
                AiInsights = "⏳ جاري توليد التقرير الشامل...";

                using var context = await _contextFactory.CreateDbContextAsync();
                
                // 1. Get AI Insights if empty
                if (string.IsNullOrWhiteSpace(AiInsights) || AiInsights.Contains("⏳"))
                {
                    await ExecuteGenerateExecutiveSummary();
                }

                // 2. Prepare Report Data
                var now = DateTime.UtcNow;
                var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                
                var reportData = new RoiReportData
                {
                    TotalHoursSaved = AiHoursSaved,
                    FteImpact = FteImpact,
                    SuccessRate = AiSuccessRate,
                    Narrative = AiInsights,
                    ToolUsage = new List<ToolUsageStats>() // Populate if needed
                };

                // 3. Generate using AI Report Service (as it supports Narrative Markdown-like text)
                _aiRoiReportService.GenerateReport(saveFileDialog.FileName, reportData);
                
                System.Windows.MessageBox.Show("تم تصدير التقرير الشامل بنجاح!", "نجاح", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(saveFileDialog.FileName) { UseShellExecute = true });
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"خطأ أثناء تصدير التقرير الشامل: {ex.Message}", "خطأ", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private double blogs_saved_time(List<DCMS.Domain.Entities.AiRequestLog> logs, string toolKey)
    {
        return logs.Where(l => l.ActionExecuted != null && l.ActionExecuted.Contains(toolKey))
                   .Sum(l => l.SecondsSaved);
    }
}

public class UserPerformanceItem
{
    public string UserName { get; set; } = string.Empty;
    public int Registrations { get; set; }
    public int Actions { get; set; }
    public int Closures { get; set; }
    public int TotalActivity { get; set; }
}

public class SlaSummary
{
    public int TotalInbounds { get; set; }
    public int ClosedWithinSla { get; set; }
    public double SlaComplianceRate => TotalInbounds == 0 ? 1 : (double)ClosedWithinSla / TotalInbounds;
    public double AverageLeadTimeDays { get; set; }
}
