using System.IO;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DCMS.WPF.Services;

public class ReportingService
{
    public ReportingService()
    {
        // Set License to Community (Free)
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public void GenerateEngineerPerformanceReport(string filePath, string title, IEnumerable<EngineerPerformanceItem> items, DateTime from, DateTime to)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.5f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(11).FontFamily("Arial"));
                page.ContentFromRightToLeft();

                page.Header().Element(header => ComposeHeader(header, title, from, to));
                page.Content().Element(content => ComposeEngineerPerformanceContent(content, items));      
                page.Footer().Element(ComposeFooter);
            });
        })
        .GeneratePdf(filePath);
    }

    public void GenerateSlaReport(string filePath, string title, IEnumerable<SlaItem> items, DateTime from, DateTime to)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(1.5f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily("Arial"));
                page.ContentFromRightToLeft();

                page.Header().Element(header => ComposeHeader(header, title, from, to));
                page.Content().Element(content => ComposeSlaContent(content, items));
                page.Footer().Element(ComposeFooter);
            });
        })
        .GeneratePdf(filePath);
    }

    public void GenerateTransmittalReport(string filePath, string title, IEnumerable<TransmittalItem> items, string recipientName)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(11).FontFamily("Arial")); // Using Arial for Arabic support
                page.ContentFromRightToLeft(); // Enable RTL for Arabic

                page.Header().Element(header => ComposeHeader(header, title));
                page.Content().Element(content => ComposeTransmittalContent(content, items, recipientName));
                page.Footer().Element(ComposeFooter);
            });
        })
        .GeneratePdf(filePath);
    }

    public void GenerateInventoryReport(string filePath, string title, IEnumerable<InventoryItem> items, DateTime from, DateTime to)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape()); // Landscape for wide tables
                page.Margin(1.5f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily("Arial"));
                page.ContentFromRightToLeft();

                page.Header().Element(header => ComposeHeader(header, title, from, to));
                page.Content().Element(content => ComposeInventoryContent(content, items));
                page.Footer().Element(ComposeFooter);
            });
        })
        .GeneratePdf(filePath);
    }

    private void ComposeHeader(IContainer container, string title, DateTime? from = null, DateTime? to = null)
    {
        var logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "report_logo.png");
        // Fallback to absolute path if not found in bin (during dev)
        if (!File.Exists(logoPath))
        {
             logoPath = @"d:\DCMS\src\DCMS.WPF\Assets\report_logo.png";
        }

        container.Row(row =>
        {
            // Right Side: Text Information
            row.RelativeItem().Column(column =>
            {
                column.Item().Text("نظام إدارة المراسلات - DCMS").FontSize(18).SemiBold().FontColor(Colors.Blue.Medium);
                column.Item().Text(title).FontSize(14).SemiBold();
                if (from.HasValue && to.HasValue)
                {
                    column.Item().Text($"الفترة من: {from:yyyy/MM/dd}  إلى: {to:yyyy/MM/dd}").FontSize(10).FontColor(Colors.Grey.Darken1);
                }
                column.Item().Text($"تاريخ الطباعة: {DateTime.Now:yyyy/MM/dd HH:mm}").FontSize(9).FontColor(Colors.Grey.Medium);
                column.Item().DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Grey.Darken2)).Text(text => 
                {
                    text.Span("Developed by: ");
                    text.Span("Mohamed Gamal").SemiBold();
                });
            });

            // Left Side: Logo (if exists)
            if (File.Exists(logoPath))
            {
                 row.ConstantItem(100).AlignLeft().Image(logoPath);
            }
        });
    }

    private void ComposeInventoryContent(IContainer container, IEnumerable<InventoryItem> items)
    {
        container.PaddingVertical(15).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(30);   // Sequence
                columns.ConstantColumn(70);   // Inbound Date
                columns.ConstantColumn(70);   // Subject Number (New)
                columns.RelativeColumn(2);    // Subject
                columns.RelativeColumn(1);    // From Entity
                columns.RelativeColumn(1);    // Responsible Engineer (New)
                columns.ConstantColumn(60);   // Status
            });

            table.Header(header =>
            {
                header.Cell().Element(CellStyle).Text("م");
                header.Cell().Element(CellStyle).Text("التاريخ");
                header.Cell().Element(CellStyle).Text("رقم الوارد");
                header.Cell().Element(CellStyle).Text("الموضوع");
                header.Cell().Element(CellStyle).Text("الجهة");
                header.Cell().Element(CellStyle).Text("المسئول");
                header.Cell().Element(CellStyle).Text("الحالة");

                static IContainer CellStyle(IContainer container) => container.DefaultTextStyle(x => x.SemiBold().FontSize(10)).BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).Background(Colors.Grey.Lighten4).AlignCenter();
            });

            int index = 1;
            foreach (var item in items)
            {
                table.Cell().Element(CellStyle).Text(index++.ToString());
                table.Cell().Element(CellStyle).Text(item.Date.ToString("yyyy/MM/dd"));
                table.Cell().Element(CellStyle).Text(item.SubjectNumber ?? "-");
                table.Cell().Element(CellStyle).Text(item.Subject);
                table.Cell().Element(CellStyle).Text(item.FromEntity);
                table.Cell().Element(CellStyle).Text(item.ResponsibleEngineer ?? "-");
                table.Cell().Element(CellStyle).Text(item.Status);

                static IContainer CellStyle(IContainer container) => container.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).PaddingVertical(4).PaddingHorizontal(2);
            }
        });
    }

    private void ComposeTransmittalContent(IContainer container, IEnumerable<TransmittalItem> items, string recipientName)
    {
        container.PaddingVertical(20).Column(column =>
        {
            column.Item().Text($"السيد المهندس/ {recipientName}").FontSize(14).SemiBold().Underline();
            column.Item().PaddingBottom(10).Text("تحية طيبة وبعد،،، نرسل لسيادتكم المراسلات التالية للاستلام والعمل بموجبها:");

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(30);  // Sequence
                    columns.RelativeColumn(3);   // Subject
                    columns.RelativeColumn(1);   // Date
                    columns.RelativeColumn(2);   // Sender
                });

                table.Header(header =>
                {
                    header.Cell().Element(CellStyle).Text("م");
                    header.Cell().Element(CellStyle).Text("الموضوع");
                    header.Cell().Element(CellStyle).Text("التاريخ");
                    header.Cell().Element(CellStyle).Text("الجهة الواردة من");

                    static IContainer CellStyle(IContainer container) => container.DefaultTextStyle(x => x.SemiBold()).BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5);
                });

                int index = 1;
                foreach (var item in items)
                {
                    table.Cell().Element(CellStyle).Text(index++.ToString());
                    table.Cell().Element(CellStyle).Text(item.Subject);
                    table.Cell().Element(CellStyle).Text(item.Date.ToString("yyyy/MM/dd"));
                    table.Cell().Element(CellStyle).Text(item.Sender);

                    static IContainer CellStyle(IContainer container) => container.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).PaddingVertical(5);
                }
            });

            column.Item().PaddingTop(30).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("توقيع المستلم:");
                    c.Item().PaddingTop(30).Text(".........................");
                });

                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("يعتمد مدير النظام:");
                    c.Item().PaddingTop(30).Text(".........................");
                });
            });
        });
    }

    private void ComposeEngineerPerformanceContent(IContainer container, IEnumerable<EngineerPerformanceItem> items)
    {
        container.PaddingVertical(20).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(30);   // Sequence
                columns.RelativeColumn();     // Engineer Name
                columns.ConstantColumn(80);   // Open
                columns.ConstantColumn(80);   // Delayed
                columns.ConstantColumn(80);   // Completion %
            });

            table.Header(header =>
            {
                header.Cell().Element(CellStyle).Text("م");
                header.Cell().Element(CellStyle).Text("اسم المهندس");
                header.Cell().Element(CellStyle).Text("جاري (مفتوح)");
                header.Cell().Element(CellStyle).Text("متأخر");
                header.Cell().Element(CellStyle).Text("نسبة الإنجاز");

                static IContainer CellStyle(IContainer container) => container.DefaultTextStyle(x => x.SemiBold().FontSize(10)).BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).Background(Colors.Grey.Lighten4).AlignCenter();
            });

            int index = 1;
            foreach (var item in items)
            {
                table.Cell().Element(CellStyle).Text(index++.ToString());
                table.Cell().Element(CellStyle).Text(item.EngineerName);
                table.Cell().Element(CellStyle).Text(item.OpenCount.ToString());
                table.Cell().Element(CellStyle).Text(item.DelayedCount.ToString()).FontColor(item.DelayedCount > 0 ? Colors.Red.Medium : Colors.Black);
                table.Cell().Element(CellStyle).Text($"{item.CompletionRate:P0}");

                static IContainer CellStyle(IContainer container) => container.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).PaddingVertical(4).AlignCenter();
            }
        });
    }

    public void GenerateSearchReport(string filePath, string title, IEnumerable<SearchItem> items, string engineerName)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(1.5f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily("Arial"));
                page.ContentFromRightToLeft();

                page.Header().Element(header => ComposeHeader(header, title));
                page.Content().Element(content => ComposeSearchContent(content, items));
                page.Footer().Element(ComposeFooter);
            });
        })
        .GeneratePdf(filePath);
    }

    private void ComposeSearchContent(IContainer container, IEnumerable<SearchItem> items)
    {
        container.PaddingVertical(15).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(30);   // Sequence
                columns.ConstantColumn(65);   // Date
                columns.ConstantColumn(70);   // Subject Number
                columns.RelativeColumn(2);    // Subject
                columns.RelativeColumn(1);    // From Entity
                columns.RelativeColumn(1);    // Responsible Engineer
                columns.RelativeColumn(1);    // Transferred To
                columns.RelativeColumn(1.5f); // Reply
                columns.ConstantColumn(60);   // Status
            });

            table.Header(header =>
            {
                header.Cell().Element(CellStyle).Text("م");
                header.Cell().Element(CellStyle).Text("التاريخ");
                header.Cell().Element(CellStyle).Text("رقم الوارد");
                header.Cell().Element(CellStyle).Text("الموضوع");
                header.Cell().Element(CellStyle).Text("الجهة");
                header.Cell().Element(CellStyle).Text("المسئول");
                header.Cell().Element(CellStyle).Text("محول إلى");
                header.Cell().Element(CellStyle).Text("الرد");
                header.Cell().Element(CellStyle).Text("الحالة");

                static IContainer CellStyle(IContainer container) => container.DefaultTextStyle(x => x.SemiBold().FontSize(9)).BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).Background(Colors.Grey.Lighten4).AlignCenter();
            });

            int index = 1;
            foreach (var item in items)
            {
                table.Cell().Element(CellStyle).Text(index++.ToString());
                table.Cell().Element(CellStyle).Text(item.Date.ToString("yyyy/MM/dd"));
                table.Cell().Element(CellStyle).Text(item.SubjectNumber ?? "-");
                table.Cell().Element(CellStyle).Text(item.Subject);
                table.Cell().Element(CellStyle).Text(item.FromEntity);
                table.Cell().Element(CellStyle).Text(item.ResponsibleEngineer ?? "-");
                table.Cell().Element(CellStyle).Text(item.TransferredTo);
                table.Cell().Element(CellStyle).Text(item.Reply ?? "-");
                table.Cell().Element(CellStyle).Text(item.Status);

                static IContainer CellStyle(IContainer container) => container.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).PaddingVertical(4).PaddingHorizontal(2);
            }
        });
    }

    private void ComposeSlaContent(IContainer container, IEnumerable<SlaItem> items)
    {
        container.PaddingVertical(15).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(30);   // Sequence
                columns.ConstantColumn(70);   // Subject Number
                columns.RelativeColumn(2);    // Subject
                columns.ConstantColumn(80);   // Created At
                columns.ConstantColumn(80);   // First Action
                columns.ConstantColumn(80);   // Completion
                columns.RelativeColumn(1);    // Response Time (Lead)
                columns.RelativeColumn(1);    // Cycle Time
                columns.ConstantColumn(60);   // SLA Status
            });

            table.Header(header =>
            {
                header.Cell().Element(CellStyle).Text("م");
                header.Cell().Element(CellStyle).Text("رقم الوارد");
                header.Cell().Element(CellStyle).Text("الموضوع");
                header.Cell().Element(CellStyle).Text("تاريخ التسجيل");
                header.Cell().Element(CellStyle).Text("أول إجراء");
                header.Cell().Element(CellStyle).Text("تاريخ الإنجاز");
                header.Cell().Element(CellStyle).Text("زمن الاستجابة");
                header.Cell().Element(CellStyle).Text("زمن الإنجاز");
                header.Cell().Element(CellStyle).Text("SLA");

                static IContainer CellStyle(IContainer container) => container.DefaultTextStyle(x => x.SemiBold().FontSize(9)).BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).Background(Colors.Grey.Lighten4).AlignCenter();
            });

            int index = 1;
            foreach (var item in items)
            {
                table.Cell().Element(CellStyle).Text(index++.ToString());
                table.Cell().Element(CellStyle).Text(item.SubjectNumber);
                table.Cell().Element(CellStyle).Text(item.Subject);
                table.Cell().Element(CellStyle).Text(item.RegistrationDate.ToString("yyyy/MM/dd HH:mm"));
                table.Cell().Element(CellStyle).Text(item.FirstActionDate?.ToString("yyyy/MM/dd HH:mm") ?? "-");
                table.Cell().Element(CellStyle).Text(item.CompletionDate?.ToString("yyyy/MM/dd HH:mm") ?? "-");
                table.Cell().Element(CellStyle).Text(item.ResponseTimeDisplay);
                table.Cell().Element(CellStyle).Text(item.CycleTimeDisplay);
                
                var statusColor = item.IsDelayed ? Colors.Red.Medium : Colors.Green.Medium;
                table.Cell().Element(CellStyle).Text(item.SlaStatus).FontColor(statusColor).Bold();

                static IContainer CellStyle(IContainer container) => container.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).PaddingVertical(4).AlignCenter();
            }
        });
    }

    private void ComposeFooter(IContainer container)
    {
        container.AlignCenter().Text(x =>
        {
            x.Span("صفحة ");
            x.CurrentPageNumber();
            x.Span(" من ");
            x.TotalPages();
        });
    }
}

public class InventoryItem
{
    public string SubjectNumber { get; set; } = "";
    public string Subject { get; set; } = "";
    public DateTime Date { get; set; }
    public string FromEntity { get; set; } = "";
    public string ResponsibleEngineer { get; set; } = "";
    public string Status { get; set; } = "";
}

public class TransmittalItem
{
    public string Subject { get; set; } = "";
    public DateTime Date { get; set; }
    public string Sender { get; set; } = "";
}

public class EngineerPerformanceItem
{
    public string EngineerName { get; set; } = "";
    public int OpenCount { get; set; }
    public int DelayedCount { get; set; }
    public double CompletionRate { get; set; }
}

public class SearchItem
{
    public string SubjectNumber { get; set; } = "";
    public string Subject { get; set; } = "";
    public DateTime Date { get; set; }
    public string FromEntity { get; set; } = "";
    public string ResponsibleEngineer { get; set; } = "";
    public string TransferredTo { get; set; } = "";
    public string Reply { get; set; } = "";
    public string Status { get; set; } = "";
}

public class SlaItem
{
    public string SubjectNumber { get; set; } = "";
    public string Subject { get; set; } = "";
    public DateTime RegistrationDate { get; set; }
    public DateTime? FirstActionDate { get; set; }
    public DateTime? CompletionDate { get; set; }
    
    public TimeSpan? ResponseTime => FirstActionDate - RegistrationDate;
    public TimeSpan? CycleTime => CompletionDate - RegistrationDate;

    public string ResponseTimeDisplay => ResponseTime.HasValue ? FormatTimeSpan(ResponseTime.Value) : "-";
    public string CycleTimeDisplay => CycleTime.HasValue ? FormatTimeSpan(CycleTime.Value) : "-";

    public string SlaStatus => IsDelayed ? "متأخر" : "منضبط";
    public bool IsDelayed => (ResponseTime.HasValue && ResponseTime.Value.TotalHours > 48) || 
                             (CycleTime.HasValue && CycleTime.Value.TotalDays > 7);

    private string FormatTimeSpan(TimeSpan ts)
    {
        if (ts.TotalDays >= 1) return $"{(int)ts.TotalDays} يوم و {ts.Hours} ساعة";
        return $"{ts.Hours} ساعة و {ts.Minutes} دقيقة";
    }
}
