using ClosedXML.Excel;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace DCMS.WPF.Services;

public class ExcelImportService
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    
    public ExcelImportService(IDbContextFactory<DCMSDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    // Helper method to truncate strings to database column limits
    private static string Truncate(string? value, int maxLength = 500)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= maxLength ? value : value.Substring(0, maxLength);
    }

    /// <summary>
    /// Import data from Excel file into database
    /// </summary>
    public async Task<ImportResult> ImportFromExcelAsync(string filePath, IProgress<string>? progress = null)
    {
        var result = new ImportResult();
        
        try
        {
            using var workbook = new XLWorkbook(filePath);
            
            // Step 1: Import Inbound records
            progress?.Report("جاري قراءة صفحة الوارد...");
            var inboundRecords = ReadInboundSheet(workbook);
            result.InboundCount = inboundRecords.Count;
            
            // Step 2: Read Follow-up data and merge with inbound
            progress?.Report("جاري قراءة صفحة المتابعة...");
            MergeFollowUpData(workbook, inboundRecords);
            
            // Step 3: Import Outbound records
            progress?.Report("جاري قراءة صفحة الصادر...");
            var outboundRecords = ReadOutboundSheet(workbook);
            result.OutboundCount = outboundRecords.Count;
            
            // Step 4: Save to database
            progress?.Report("جاري حفظ البيانات في قاعدة البيانات...");
            await SaveToDatabase(inboundRecords, outboundRecords, progress);
            
            result.Success = true;
            result.Message = $"تم استيراد {result.InboundCount} وارد و {result.OutboundCount} صادر بنجاح";
        }
        catch (Exception ex)
        {
            result.Success = false;
            var innerMessage = ex.InnerException?.Message ?? ex.Message;
            result.Message = $"خطأ: {innerMessage}";
            Debug.WriteLine($"Import error: {ex}");
        }
        
        return result;
    }

    private List<Inbound> ReadInboundSheet(XLWorkbook workbook)
    {
        var records = new List<Inbound>();
        var sheet = workbook.Worksheet("وارد");
        if (sheet == null) return records;

        var rows = sheet.RangeUsed()?.RowsUsed().Skip(1); // Skip header
        if (rows == null) return records;

        foreach (var row in rows)
        {
            try
            {
                var subjectNumRaw = row.Cell(1).GetString().Trim();
                // Skip empty rows or non-numeric subject numbers
                if (string.IsNullOrEmpty(subjectNumRaw)) continue;
                
                // Must be a valid number within reasonable range
                if (!int.TryParse(subjectNumRaw, out int subjectNum)) continue;
                if (subjectNum <= 0 || subjectNum > 5000) continue;

                // Convert to YY-XXXX format
                var subjectNumber = $"25-{subjectNumRaw}";
                
                var code = Truncate(row.Cell(2).GetString().Trim(), 50);
                var fromEntityCode = Truncate(row.Cell(3).GetString().Trim(), 100);
                var fromEntity = Truncate(row.Cell(4).GetString().Trim(), 100); // DB limit: 100
                var fromEngineer = Truncate(row.Cell(5).GetString().Trim(), 100); // DB limit: 100
                var subject = Truncate(row.Cell(6).GetString().Trim(), 2000); // Subject usually allows more, assuming text or large varchar
                var responsibleEngineer = Truncate(row.Cell(7).GetString().Trim(), 100); // DB limit: 100
                
                // Date column - try to parse
                DateTime inboundDate = DateTime.Now;
                var dateCell = row.Cell(8);
                if (dateCell.TryGetValue<DateTime>(out var parsedDate))
                {
                    inboundDate = parsedDate;
                }

                var notes = Truncate(row.Cell(9).GetString().Trim(), 500);

                var inbound = new Inbound
                {
                    SubjectNumber = subjectNumber,
                    Code = code.ToUpperInvariant(),
                    FromEntity = fromEntity,
                    FromEngineer = fromEngineer,
                    Subject = subject,
                    ResponsibleEngineer = responsibleEngineer,
                    InboundDate = inboundDate.ToUniversalTime(),
                    Category = DetermineCategory(code),
                    Status = CorrespondenceStatus.InProgress,
                    Reply = notes,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                records.Add(inbound);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error reading inbound row: {ex.Message}");
            }
        }

        return records;
    }

    private void MergeFollowUpData(XLWorkbook workbook, List<Inbound> inboundRecords)
    {
        // Try with and without trailing space
        var sheet = workbook.Worksheet("متابعة ") ?? workbook.Worksheet("متابعة");
        if (sheet == null) return;

        var rows = sheet.RangeUsed()?.RowsUsed().Skip(1); // Skip header
        if (rows == null) return;

        // Create lookup by subject number
        var lookup = inboundRecords.ToDictionary(r => r.SubjectNumber, r => r);

        foreach (var row in rows)
        {
            try
            {
                var subjectNumRaw = row.Cell(1).GetString().Trim();
                if (string.IsNullOrEmpty(subjectNumRaw)) continue;

                var subjectNumber = $"25-{subjectNumRaw}";
                
                if (!lookup.TryGetValue(subjectNumber, out var inbound)) continue;

                // Read follow-up data - F(6)=تم التحويل الى, G(7)=تاريخ التحويل, I(9)=الرد, J(10)=الحالة
                // Read follow-up data - F(6)=تم التحويل الى, G(7)=تاريخ التحويل, I(9)=الرد, J(10)=الحالة
                var transferredTo = Truncate(row.Cell(6).GetString().Trim(), 100); // Column F - تم التحويل الي (DB limit: 100)
                
                DateTime? transferDate = null;
                var transferDateCell = row.Cell(7); // Column G - تاريخ التحويل
                if (transferDateCell.TryGetValue<DateTime>(out var parsedTransferDate))
                {
                    transferDate = parsedTransferDate;
                }

                var reply = Truncate(row.Cell(9).GetString().Trim(), 500); // Column I - الرد

                // Update inbound record
                if (!string.IsNullOrEmpty(reply))
                    inbound.Reply = reply;
                
                if (!string.IsNullOrEmpty(transferredTo))
                {
                    inbound.TransferredTo = transferredTo;
                    inbound.TransferDate = transferDate?.ToUniversalTime();
                }

                // Check status - Column J (10)
                var statusText = row.Cell(10).GetString().Trim().ToLower();
                if (statusText.Contains("مغلق") || statusText.Contains("closed") || statusText.Contains("complet"))
                {
                    inbound.Status = CorrespondenceStatus.Closed;
                }
                else if (statusText.Contains("جاري") || statusText.Contains("inprogress"))
                {
                    inbound.Status = CorrespondenceStatus.InProgress;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error reading follow-up row: {ex.Message}");
            }
        }
    }

    private List<Outbound> ReadOutboundSheet(XLWorkbook workbook)
    {
        var records = new List<Outbound>();
        var sheet = workbook.Worksheet("صادر");
        if (sheet == null) return records;

        var rows = sheet.RangeUsed()?.RowsUsed().Skip(1); // Skip header
        if (rows == null) return records;

        foreach (var row in rows)
        {
            try
            {
                var subjectNumRaw = row.Cell(1).GetString().Trim();
                // Skip empty rows or non-numeric subject numbers
                if (string.IsNullOrEmpty(subjectNumRaw)) continue;
                
                // Must be a valid number within reasonable range
                if (!int.TryParse(subjectNumRaw, out int subjectNum)) continue;
                if (subjectNum <= 0 || subjectNum > 1000) continue;

                // Convert to YY-XXXX format
                var subjectNumber = $"25-{subjectNumRaw}";
                
                var code = Truncate(row.Cell(2).GetString().Trim(), 50);
                var toEntity = Truncate(row.Cell(3).GetString().Trim(), 100); // DB limit: 100
                var responsibleEngineer = Truncate(row.Cell(4).GetString().Trim(), 100); // DB limit: 100
                var subject = Truncate(row.Cell(5).GetString().Trim(), 2000);
                
                DateTime outboundDate = DateTime.Now;
                var dateCell = row.Cell(6);
                if (dateCell.TryGetValue<DateTime>(out var parsedDate))
                {
                    outboundDate = parsedDate;
                }

                var notes = Truncate(row.Cell(7).GetString().Trim(), 500);
                var relatedInbound = Truncate(row.Cell(8).GetString().Trim(), 50);

                var outbound = new Outbound
                {
                    SubjectNumber = subjectNumber,
                    Code = code.ToUpperInvariant(),
                    ToEntity = toEntity,
                    Subject = subject,
                    ResponsibleEngineer = responsibleEngineer,
                    OutboundDate = outboundDate.ToUniversalTime(),
                    RelatedInboundNo = relatedInbound,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                records.Add(outbound);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error reading outbound row: {ex.Message}");
            }
        }

        return records;
    }

    private InboundCategory DetermineCategory(string code)
    {
        if (string.IsNullOrEmpty(code)) return InboundCategory.Posta;
        
        code = code.ToUpperInvariant();
        
        if (code.StartsWith("IN-CHR") || code.Contains("CHR"))
            return InboundCategory.Posta;
        if (code.StartsWith("IN-TND") || code.Contains("TND"))
            return InboundCategory.Posta;
        if (code.StartsWith("IN-CLM") || code.Contains("CLM"))
            return InboundCategory.Posta;
        if (code.StartsWith("IN-GNL") || code.Contains("GNL"))
            return InboundCategory.Posta;
            
        return InboundCategory.Posta;
    }

    private async Task SaveToDatabase(List<Inbound> inbounds, List<Outbound> outbounds, IProgress<string>? progress)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        
        // Get existing subject numbers to avoid duplicates
        var existingInboundNumbers = (await context.Inbounds
            .Select(i => i.SubjectNumber)
            .ToListAsync()).ToHashSet();
            
        var existingOutboundNumbers = (await context.Outbounds
            .Select(o => o.SubjectNumber)
            .ToListAsync()).ToHashSet();

        // Filter out duplicates
        var newInbounds = inbounds.Where(i => !existingInboundNumbers.Contains(i.SubjectNumber)).ToList();
        var newOutbounds = outbounds.Where(o => !existingOutboundNumbers.Contains(o.SubjectNumber)).ToList();

        progress?.Report($"جاري حفظ {newInbounds.Count} وارد جديد...");
        if (newInbounds.Any())
        {
            context.Inbounds.AddRange(newInbounds);
        }

        progress?.Report($"جاري حفظ {newOutbounds.Count} صادر جديد...");
        if (newOutbounds.Any())
        {
            context.Outbounds.AddRange(newOutbounds);
        }

        await context.SaveChangesAsync();
        
        progress?.Report($"تم الحفظ: {newInbounds.Count} وارد، {newOutbounds.Count} صادر");
    }
    /// <summary>
    /// Import meetings from the Executive Calendar Excel file
    /// </summary>
    public async Task<int> ImportMeetingsCalendarAsync(string filePath, IProgress<string>? progress = null)
    {
        var count = 0;
        try
        {
            using var workbook = new XLWorkbook(filePath);
            var months = new[] { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
            
            var newMeetings = new List<Meeting>();

            foreach (var monthName in months)
            {
                var sheet = workbook.Worksheet(monthName);
                if (sheet == null) continue;

                progress?.Report($"جاري قراءة شهر {monthName}...");

                // The calendar format is a bit complex. It seems to be a visual grid.
                // We'll iterate through used cells and look for cells that contain dates or text.
                // Based on the pandas dump, dates are often in independent cells or header cells.
                // However, the text "اجتماع ..." is mainly what we want.
                // Strategy: Iterate all cells. If a cell contains text that looks like a meeting, try to associate it with the nearest Date found in the grid up/left or in the same block.
                
                // BETTER STRATEGY based on typical visual calendars:
                // Grid blocks usually represent days.
                // Let's iterate cells and find text.
                
                var range = sheet.RangeUsed();
                if (range == null) continue;

                var rows = range.Rows();
                
                // We will try to find dates. In Excel, dates are doubles.
                // We need to map which cell range corresponds to which date.
                // Given the irregularity, let's try a heuristic:
                // 1. Find all cells with Dates.
                // 2. Text found "near" a date belongs to that date.
                // OR: simply look for cells with non-empty text that is NOT a date.
                
                var dateCells = new List<(IXLCell Cell, DateTime Date)>();
                var contentCells = new List<IXLCell>();

                foreach (var row in rows)
                {
                    foreach (var cell in row.Cells())
                    {
                        if (cell.IsEmpty()) continue;

                        if (cell.DataType == XLDataType.DateTime)
                        {
                            dateCells.Add((cell, cell.GetDateTime()));
                        }
                        else if (cell.DataType == XLDataType.Text)
                        {
                            var text = cell.GetString().Trim();
                            if (string.IsNullOrWhiteSpace(text)) continue;
                            
                            // Skip headers like "Sunday", "Monday" etc
                            if (IsHeader(text)) continue;

                            contentCells.Add(cell);
                        }
                    }
                }

                foreach (var contentCell in contentCells)
                {
                    var text = contentCell.GetString();
                    
                    // Find nearest date cell (closest Time distance? No, spatial distance).
                    // In a calendar, the date is usually above or Top-Left of the content.
                    // We'll look for the closest date cell that is (Row <= ContentRow) and (Col "close" to ContentCol)
                    
                    var nearbyDate = dateCells
                        .Where(d => d.Cell.Address.RowNumber <= contentCell.Address.RowNumber && 
                                    Math.Abs(d.Cell.Address.ColumnNumber - contentCell.Address.ColumnNumber) <= 2) // Within 2 columns
                        .OrderBy(d => GetDistance(d.Cell, contentCell))
                        .FirstOrDefault();

                    if (nearbyDate.Cell != null)
                    {
                        // Parse multiline text. Unmerged cells might split content? 
                        // The pandas output showed "\n" in text, so cells handle multiline.
                        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        
                        foreach (var line in lines)
                        {
                            if (string.IsNullOrWhiteSpace(line)) continue;
                            
                            // Try to determine specific meeting from line
                            var meeting = ParseMeetingLine(line, nearbyDate.Date);
                            if (meeting != null)
                            {
                                newMeetings.Add(meeting);
                            }
                        }
                    }
                }
            }

            if (newMeetings.Any())
            {
                progress?.Report($"جاري حفظ {newMeetings.Count} نشاط...");
                using var context = await _contextFactory.CreateDbContextAsync();
                
                // We might want to clear old 2025 imports to avoid duplicates if re-running? 
                // For now, just add. 
                // Check dupes by Title + Date
                
                foreach (var m in newMeetings)
                {
                    // Basic check to avoid exact dupes
                    var exists = await context.Meetings.AnyAsync(x => x.StartDateTime == m.StartDateTime && x.Title == m.Title);
                    if (!exists)
                    {
                        context.Meetings.Add(m);
                        count++;
                    }
                }
                
                await context.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Calendar Import Error: {ex}");
            throw; // Re-throw to be caught by ViewModel
        }

        return count;
    }

    private double GetDistance(IXLCell cell1, IXLCell cell2)
    {
        var dRow = cell2.Address.RowNumber - cell1.Address.RowNumber;
        var dCol = cell2.Address.ColumnNumber - cell1.Address.ColumnNumber;
        // Weighted distance: Vertical distance is usually more significant in these calendars (date is 1-2 rows above)
        // Date is strictly ABOVE or SAME row.
        return Math.Sqrt(dRow * dRow + dCol * dCol);
    }

    private bool IsHeader(string text)
    {
        var headers = new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday",
                              "الاحد", "الأحد", "الاثنين", "الأثنين", "الثلاثاء", "الاربعاء", "الأربعاء", "الخميس", "الجمعة", "السبت",
                              "January", "February", "March", "Notes", "Unnamed" };
        return headers.Any(h => text.Contains(h, StringComparison.OrdinalIgnoreCase));
    }

    private Meeting ParseMeetingLine(string text, DateTime date)
    {
        // Example: "اجتماع مجلس ادارة(الشركه) الساعة 2 ظهرا"
        // Example: "م/ مني عثمان الساعة 9.30 صباحا"
        
        var meeting = new Meeting();
        meeting.Title = text.Trim(); // Default title is full text
        
        // Extract Time
        var timeStr = "";
        var timeSpan = new TimeSpan(9, 0, 0); // Default 9 AM

        // Common patterns: "الساعة 9 صباحا", "10.30", "2 ظهرا", "5 مساءا"
        // Simple regex or keyword search
        if (text.Contains("الساعة"))
        {
            // Try to extract time string
            // ... (Simple heuristic parsing)
            // Let's assume the user edits later if precise time fails.
            // We set the date.
        }
        
        // Set Date
        // Correct the year to 2025 (The Excel file has 1900 dates usually if only day/month is set, or 2025)
        // If the cell date is 1900, we take Month/Day and apply to 2025.
        // User said "2025.xlsx" so we assume target is 2025.
        var targetYear = 2025;
        var finalDate = new DateTime(targetYear, date.Month, date.Day, 0, 0, 0, DateTimeKind.Utc);
        
        meeting.StartDateTime = finalDate.Add(timeSpan);
        meeting.EndDateTime = meeting.StartDateTime.AddHours(1); // Default 1 hour
        
        // Infer Type
        meeting.MeetingType = InferMeetingType(text);
        
        // Infer Country/Online
        if (meeting.MeetingType == MeetingType.Online || text.Contains("اونلاين") || text.Contains("دعم فني"))
        {
            meeting.IsOnline = true;
        }

        if (text.Contains("الأردن") || text.Contains("عمان") || text.Contains("الاردن") || text.Contains("Jordan", StringComparison.OrdinalIgnoreCase)) meeting.Country = "الأردن";
        if (text.Contains("كينيا") || text.Contains("Kenya", StringComparison.OrdinalIgnoreCase)) meeting.Country = "كينيا";
        if (text.Contains("السنغال") || text.Contains("Senegal", StringComparison.OrdinalIgnoreCase)) meeting.Country = "السنغال";
        if (text.Contains("كوت ديفوار") || text.Contains("كوت ايفوار") || text.Contains("Ivory Coast", StringComparison.OrdinalIgnoreCase) || text.Contains("Cote d'Ivoire", StringComparison.OrdinalIgnoreCase)) meeting.Country = "كوت ديفوار";
        if (text.Contains("غانا") || text.Contains("Ghana", StringComparison.OrdinalIgnoreCase)) meeting.Country = "غانا";
        if (text.Contains("رواندا") || text.Contains("Rwanda", StringComparison.OrdinalIgnoreCase)) meeting.Country = "رواندا";

        return meeting;
    }

    private MeetingType InferMeetingType(string text)
    {
        if (text.Contains("لجنة") || text.Contains("لجنه")) return MeetingType.Committee;
        if (text.Contains("مقابلة") || text.Contains("مقابلة")) return MeetingType.Interview;
        if (text.Contains("دورة") || text.Contains("تدريب")) return MeetingType.Training;
        if (text.Contains("امتحان") || text.Contains("إمتحان")) return MeetingType.Exam;
        if (text.Contains("ورشة")) return MeetingType.Workshop;
        if (text.Contains("أون لاين") || text.Contains("اونلاين") || text.Contains("زوم") || text.Contains("Zoom")) return MeetingType.Online;
        
        return MeetingType.Meeting;
    }
    }

    public class ImportResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int InboundCount { get; set; }
        public int OutboundCount { get; set; }
        public int MeetingCount { get; set; }
    }

