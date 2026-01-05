using System.Collections.ObjectModel;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.EntityFrameworkCore;
using System.Windows.Media;

namespace DCMS.WPF.ViewModels;

public class ExecutiveAnalysisViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    
    // KPI Properties
    private int _totalActivities;
    private double _onlinePercentage;
    private string _busiestMonth = string.Empty;
    private int _busiestMonthCount;

    public int TotalActivities { get => _totalActivities; set => SetProperty(ref _totalActivities, value); }
    public double OnlinePercentage { get => _onlinePercentage; set => SetProperty(ref _onlinePercentage, value); }
    public string BusiestMonth { get => _busiestMonth; set => SetProperty(ref _busiestMonth, value); }
    public int BusiestMonthCount { get => _busiestMonthCount; set => SetProperty(ref _busiestMonthCount, value); }

    // Chart Series
    public SeriesCollection MonthlySeries { get; set; }
    public string[] MonthlyLabels { get; set; }
    
    public SeriesCollection PeakTimesSeries { get; set; }
    public string[] PeakTimeLabels { get; set; }

    public SeriesCollection TypeSeries { get; set; }
    
    public SeriesCollection MarketSeries { get; set; }
    public string[] MarketLabels { get; set; }
    
    public Func<double, string> NormalFormatter { get; set; }

    public ExecutiveAnalysisViewModel(IDbContextFactory<DCMSDbContext> contextFactory)
    {
        _contextFactory = contextFactory;

        MonthlySeries = new SeriesCollection();
        PeakTimesSeries = new SeriesCollection();
        TypeSeries = new SeriesCollection();
        MarketSeries = new SeriesCollection();

        NormalFormatter = value => value.ToString("N0");

        // Load data initially
        _ = LoadAnalysisData();
    }

    public async Task LoadAnalysisData()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            
            // 1. Fetch All Meetings for 2025 (or current year context, let's assume all for now or filter by year if needed)
            // For now, let's look at everything to support the imported 2025 data + future.
            var allMeetings = await context.Meetings.ToListAsync();

            if (!allMeetings.Any()) return;

            // --- KPIS ---
            TotalActivities = allMeetings.Count;
            
            var onlineCount = allMeetings.Count(m => m.IsOnline || m.MeetingType == MeetingType.Online);
            OnlinePercentage = TotalActivities > 0 ? (double)onlineCount / TotalActivities * 100 : 0;

            // --- MONTHLY ANALYSIS ---
            var meetingsByMonth = allMeetings
                .GroupBy(m => m.StartDateTime.ToString("MMM")) // Group by Month Name
                .Select(g => new { Month = g.Key, Count = g.Count(), MonthNum = g.First().StartDateTime.Month })
                .OrderBy(x => x.MonthNum)
                .ToList();

            var busiest = meetingsByMonth.OrderByDescending(x => x.Count).FirstOrDefault();
            if (busiest != null)
            {
                BusiestMonth = busiest.Month;
                BusiestMonthCount = busiest.Count;
            }

            MonthlySeries.Clear();
            MonthlySeries.Add(new ColumnSeries
            {
                Title = "الأنشطة",
                Values = new ChartValues<int>(meetingsByMonth.Select(x => x.Count)),
                Fill = Brushes.DodgerBlue
            });
            MonthlyLabels = meetingsByMonth.Select(x => x.Month).ToArray();
            OnPropertyChanged(nameof(MonthlyLabels));

            // --- DAILY PEAK TIMES ---
            // Morning (6-12), Afternoon (12-18), Evening (18-24), Early (0-6)
            var morning = allMeetings.Count(m => m.StartDateTime.Hour >= 6 && m.StartDateTime.Hour < 12);
            var afternoon = allMeetings.Count(m => m.StartDateTime.Hour >= 12 && m.StartDateTime.Hour < 18);
            var evening = allMeetings.Count(m => m.StartDateTime.Hour >= 18);
            var early = allMeetings.Count(m => m.StartDateTime.Hour < 6);

            PeakTimesSeries.Clear();
            PeakTimesSeries.Add(new ColumnSeries
            {
                Title = "الأنشطة",
                Values = new ChartValues<int> { morning, afternoon, evening, early },
                DataLabels = true
            });
            PeakTimeLabels = new[] { "صباح (6-12)", "ظهر (12-18)", "مساء (18-24)", "فجر (0-6)" };
            OnPropertyChanged(nameof(PeakTimeLabels));

            // --- TYPOLOGY (Pic Chart) ---
            var typeGroups = allMeetings
                .GroupBy(m => m.MeetingType)
                .Select(g => new { Type = g.Key, Count = g.Count() })
                .ToList();

            TypeSeries.Clear();
            foreach (var group in typeGroups)
            {
                TypeSeries.Add(new PieSeries
                {
                    Title = GetArabicMeetingType(group.Type),
                    Values = new ChartValues<int> { group.Count },
                    DataLabels = true,
                    LabelPoint = chartPoint => string.Format("{0} ({1:P})", chartPoint.SeriesView.Title, chartPoint.Participation) 
                });
            }

            // --- MARKETS / COUNTRIES ---
            // Filter only meetings that have a Country specified
            var countryGroups = allMeetings
                .Where(m => !string.IsNullOrWhiteSpace(m.Country))
                .GroupBy(m => m.Country)
                .Select(g => new { Country = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Take(10) // Top 10
                .ToList();

            MarketSeries.Clear();
            MarketSeries.Add(new RowSeries
            {
                Title = "الزيارات/الاجتماعات",
                Values = new ChartValues<int>(countryGroups.Select(x => x.Count)),
                DataLabels = true
            });
            MarketLabels = countryGroups.Select(x => x.Country!).ToArray();
            OnPropertyChanged(nameof(MarketLabels));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Exec Analysis Error: {ex.Message}");
        }
    }

    private string GetArabicMeetingType(MeetingType type)
    {
        return type switch
        {
            MeetingType.Meeting => "اجتماع",
            MeetingType.Online => "أون لاين (قديم)",
            MeetingType.Travel => "سفر",
            MeetingType.PublicHoliday => "إجازة",
            MeetingType.Committee => "لجنة",
            MeetingType.Interview => "مقابلة",
            MeetingType.Training => "دورة تدريبية",
            MeetingType.Exam => "امتحان",
            MeetingType.Workshop => "ورشة عمل",
            _ => type.ToString()
        };
    }
}
