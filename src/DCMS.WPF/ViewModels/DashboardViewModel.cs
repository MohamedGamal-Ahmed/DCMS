using System.Collections.ObjectModel;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.EntityFrameworkCore;

namespace DCMS.WPF.ViewModels;

public class DashboardViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;

    private int _totalInboundToday;
    private int _totalInboundMonth;
    private int _totalOutboundToday;
    private int _totalOutboundMonth;
    private int _ongoingTasks;
    private int _closedTasks;
    private int _overdueTasks;
    private int _upcomingMeetings;
    private double _responseRate;

    public DashboardViewModel(IDbContextFactory<DCMSDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
        
        InboundOutboundSeries = new SeriesCollection();
        StatusSeries = new SeriesCollection();
        WorkloadSeries = new SeriesCollection();
        
        YFormatter = value => value.ToString("N0");

        // Load data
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

    public SeriesCollection InboundOutboundSeries { get; set; }
    public string[] InboundOutboundLabels { get; set; }
    public Func<double, string> YFormatter { get; set; }

    public SeriesCollection StatusSeries { get; set; }

    public SeriesCollection WorkloadSeries { get; set; }
    public string[] EngineerLabels { get; set; }

    private async Task LoadDashboardData()
    {
        try 
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var now = DateTime.UtcNow;
            var today = now.Date;
            var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            // KPIs
            TotalInboundToday = await context.Inbounds.CountAsync(i => i.InboundDate >= today);
            TotalInboundMonth = await context.Inbounds.CountAsync(i => i.InboundDate >= startOfMonth);
            TotalOutboundToday = await context.Outbounds.CountAsync(o => o.OutboundDate >= today);
            TotalOutboundMonth = await context.Outbounds.CountAsync(o => o.OutboundDate >= startOfMonth);
            
            OngoingTasks = await context.Inbounds.CountAsync(i => i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress);
            ClosedTasks = await context.Inbounds.CountAsync(i => i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed);
            
            // Overdue tasks (older than 7 days and still open)
            var sevenDaysAgo = now.AddDays(-7);
            OverdueTasks = await context.Inbounds.CountAsync(i => 
                i.InboundDate < sevenDaysAgo && 
                (i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress));
            
            // Upcoming meetings (next 7 days)
            var sevenDaysLater = now.AddDays(7);
            UpcomingMeetings = await context.Meetings.CountAsync(m => 
                m.StartDateTime >= now && m.StartDateTime <= sevenDaysLater);
            
            // Response rate (closed tasks / total tasks)
            var totalTasks = await context.Inbounds.CountAsync();
            ResponseRate = totalTasks > 0 ? (double)ClosedTasks / totalTasks * 100 : 0;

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

            // Workload: Engineers - Only show the 5 main responsible engineers
            // Engineer names mapping (English and Arabic variants)
            var engineerMapping = new Dictionary<string, List<string>>
            {
                { "Eng. Nada", new List<string> { "Eng. Nada", "ندي", "نادي" } },
                { "Eng. Azza", new List<string> { "Eng. Azza", "عزة" } },
                { "Eng. Karam", new List<string> { "Eng. Karam", "احمد كرم", "كرم" } },
                { "Eng. Hadeer", new List<string> { "Eng. Hadeer", "هدير" } },
                { "Eng. Engy", new List<string> { "Eng. Engy", "انجي", "إنجي" } }
            };

            var engineers = await context.Engineers
                .Where(e => engineerMapping.Keys.Contains(e.FullName))
                .OrderBy(e => e.FullName)
                .ToListAsync();
            
            System.Diagnostics.Debug.WriteLine($"Found {engineers.Count} main engineers");

            var openValues = new ChartValues<int>();
            var closedValues = new ChartValues<int>();
            var engLabels = new List<string>();

            foreach (var engineer in engineers)
            {
                // Get all name variants for this engineer
                var nameVariants = engineerMapping[engineer.FullName];
                
                // Count Open tasks (New + InProgress) - by junction table
                var openTasksByJunction = await context.InboundResponsibleEngineers
                    .Include(ire => ire.Inbound)
                    .CountAsync(ire => ire.EngineerId == engineer.Id && 
                        (ire.Inbound.Status == CorrespondenceStatus.New || ire.Inbound.Status == CorrespondenceStatus.InProgress));
                
                // Count Open tasks (New + InProgress) - by ResponsibleEngineer field
                var openTasksByField = await context.Inbounds
                    .CountAsync(i => i.ResponsibleEngineer != null && nameVariants.Contains(i.ResponsibleEngineer) && 
                        (i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress));
                
                var openTasks = openTasksByJunction + openTasksByField;
                
                // Count Closed tasks (Completed + Closed) - by junction table
                var closedTasksByJunction = await context.InboundResponsibleEngineers
                    .Include(ire => ire.Inbound)
                    .CountAsync(ire => ire.EngineerId == engineer.Id && 
                        (ire.Inbound.Status == CorrespondenceStatus.Completed || ire.Inbound.Status == CorrespondenceStatus.Closed));
                
                // Count Closed tasks (Completed + Closed) - by ResponsibleEngineer field
                var closedTasksByField = await context.Inbounds
                    .CountAsync(i => i.ResponsibleEngineer != null && nameVariants.Contains(i.ResponsibleEngineer) && 
                        (i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed));
                
                var closedTasks = closedTasksByJunction + closedTasksByField;
                
                System.Diagnostics.Debug.WriteLine($"Engineer: {engineer.FullName}, Open: {openTasks} (Junction: {openTasksByJunction}, Field: {openTasksByField}), Closed: {closedTasks} (Junction: {closedTasksByJunction}, Field: {closedTasksByField})");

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
        }
        catch (Exception ex)
        {
            // Handle error
            System.Diagnostics.Debug.WriteLine($"Dashboard Load Error: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
        }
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
}
