using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QuestPDF.Previewer;
using DCMS.Domain.Entities;

namespace DCMS.WPF.Services;

public class AiRoiReportService
{
    static AiRoiReportService()
    {
        // Set QuestPDF license to Community
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public void GenerateReport(string filePath, RoiReportData data)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(12).FontFamily(Fonts.Verdana)); // Verdana handles Basic Arabic better in some ENV, but QuestPDF usually needs a specific font for Arabic

                page.Header().Row(row =>
                {
                    row.RelativeItem().Column(col =>
                    {
                        col.Item().Text("نظام إدارة المراسلات والوثائق (DCMS)").FontSize(18).SemiBold().FontColor(Colors.Blue.Medium);
                        col.Item().Text("تقرير كفاءة وعائد الاستثمار (ROI) - المساعد الذكي").FontSize(14).SemiBold();
                    });

                    row.ConstantItem(60).Height(60).Placeholder(); // Logo Placeholder
                });

                page.Content().PaddingVertical(1, Unit.Centimetre).Column(x =>
                {
                    x.Spacing(20);

                    // 1. Executive Summary Cards
                    x.Item().Row(row =>
                    {
                        row.Spacing(10);
                        
                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(col =>
                        {
                            col.Item().Text("الساعات الموفّرة").FontSize(10).FontColor(Colors.Grey.Medium);
                            col.Item().Text($"{data.TotalHoursSaved:F1} ساعة").FontSize(16).SemiBold().FontColor(Colors.Green.Medium);
                        });

                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(col =>
                        {
                            col.Item().Text("ما يعادل جهد بشري (FTE)").FontSize(10).FontColor(Colors.Grey.Medium);
                            col.Item().Text($"{data.FteImpact:F2} موظف").FontSize(16).SemiBold().FontColor(Colors.Blue.Medium);
                        });

                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(col =>
                        {
                            col.Item().Text("دقة وأداء المساعد").FontSize(10).FontColor(Colors.Grey.Medium);
                            col.Item().Text($"{data.SuccessRate:F0}%").FontSize(16).SemiBold().FontColor(Colors.Orange.Medium);
                        });
                    });

                    // 2. Narrative Section
                    x.Item().Background(Colors.Grey.Lighten4).Padding(15).Column(col =>
                    {
                        col.Item().Text("ملخص الأداء الشهري").FontSize(14).SemiBold();
                        col.Item().PaddingTop(5).Text(data.Narrative).FontSize(11).LineHeight(1.5f);
                    });

                    // 3. Detailed Usage Table
                    x.Item().Column(col =>
                    {
                        col.Item().Text("تفاصيل استخدام الأدوات").FontSize(14).SemiBold();
                        col.Item().PaddingTop(10).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(40); // #
                                columns.RelativeColumn();  // Tool
                                columns.ConstantColumn(80); // Count
                                columns.ConstantColumn(100); // Saved Time
                            });

                            table.Header(header =>
                            {
                                header.Cell().Element(CellStyle).Text("#");
                                header.Cell().Element(CellStyle).Text("الأداة الذكية");
                                header.Cell().Element(CellStyle).Text("مرات الاستخدام");
                                header.Cell().Element(CellStyle).Text("الوقت الموفّر");

                                static IContainer CellStyle(IContainer container) => container.DefaultTextStyle(x => x.SemiBold()).PaddingVertical(5).BorderBottom(1).BorderColor(Colors.Black);
                            });

                            int i = 1;
                            foreach (var item in data.ToolUsage)
                            {
                                table.Cell().Element(CellStyle).Text(i++.ToString());
                                table.Cell().Element(CellStyle).Text(item.ToolNameAR);
                                table.Cell().Element(CellStyle).Text(item.Count.ToString());
                                table.Cell().Element(CellStyle).Text($"{item.HoursSaved:F1} ساعة");

                                static IContainer CellStyle(IContainer container) => container.PaddingVertical(5).BorderBottom(1).BorderColor(Colors.Grey.Lighten3);
                            }
                        });
                    });
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("تم إصدار هذا التقرير تلقائياً بواسطة نظام DCMS بتاريخ ");
                    x.Span(DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                });
            });
        }).GeneratePdf(filePath);
    }
}

public class RoiReportData
{
    public double TotalHoursSaved { get; set; }
    public double FteImpact { get; set; }
    public double SuccessRate { get; set; }
    public string Narrative { get; set; } = string.Empty;
    public List<ToolUsageStats> ToolUsage { get; set; } = new();
}

public class ToolUsageStats
{
    public string ToolNameAR { get; set; } = string.Empty;
    public int Count { get; set; }
    public double HoursSaved { get; set; }
}
