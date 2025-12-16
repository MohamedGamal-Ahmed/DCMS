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
}

public class ImportResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int InboundCount { get; set; }
    public int OutboundCount { get; set; }
}
