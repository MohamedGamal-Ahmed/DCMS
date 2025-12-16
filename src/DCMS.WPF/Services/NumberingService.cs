using Microsoft.EntityFrameworkCore;
using DCMS.Infrastructure.Data;
using Npgsql; // For NpgsqlException

namespace DCMS.WPF.Services;

public class NumberingService
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;

    public NumberingService(IDbContextFactory<DCMSDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    /// <summary>
    /// Generates the next subject number in YY-XXX format using Database Sequences.
    /// Handles concurrency and automatic yearly reset.
    /// </summary>
    public async Task<string> GenerateNextInboundNumberAsync()
    {
        return await GetNextSequenceNumberAsync("inbound", "inbound", "subject_number");
    }

    /// <summary>
    /// Generates the next subject number for Outbound correspondence using Database Sequences.
    /// </summary>
    public async Task<string> GenerateNextOutboundNumberAsync()
    {
        return await GetNextSequenceNumberAsync("outbound", "outbound", "subject_number");
    }

    private async Task<string> GetNextSequenceNumberAsync(string entityName, string tableName, string columnName)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        
        var currentYear = DateTime.Now.Year;
        var yearSuffix = (currentYear % 100).ToString("00"); // e.g., "25"
        
        // Sequence name pattern: seq_inbound_25
        var sequenceName = $"seq_{entityName}_{yearSuffix}";
        
        long nextVal;

        try
        {
            // optimized: fast path - try to get next value
            // We use raw SQL because EF Core doesn't have a direct 'NextValue' API for dynamic sequence names
            var result = await context.Database.SqlQueryRaw<long>($"SELECT nextval('dcms.{sequenceName}')").ToListAsync();
            nextVal = result.FirstOrDefault();
        }
        catch (Exception ex) when (IsSequenceMissingError(ex))
        {
            // Slow path: Sequence doesn't exist (First run of the year or fresh DB)
            // 1. Find the current MAX number for this year to initialize sequence correctly
            
            var yearPrefix = $"{yearSuffix}-";
            
            // We need to fetch all numbers to parse max safely (like the previous fix) 
            // OR use a regex query if DB supports it. To be safe/database agnostic-ish, we stick to the validated logic
            // providing we do this ONLY ONCE per year.
            
            // Actually, for initialization we can be smarter:
            // Extract the numeric part of the max string
            // Postgres specific query to simplify:
            // SELECT CAST(SPLIT_PART(subject_number, '-', 2) AS INTEGER) as seq ...
            
            var maxSeq = 0;
            
            string sqlQuery = $"SELECT {columnName} FROM dcms.{tableName} WHERE {columnName} LIKE '{yearPrefix}%'";
            
            // Using logic similar to previous fix for safety
            var existingNumbers = await context.Database.SqlQueryRaw<string>(sqlQuery).ToListAsync();
            
            foreach (var num in existingNumbers)
            {
                if (string.IsNullOrEmpty(num)) continue;
                var parts = num.Split('-');
                if (parts.Length == 2 && int.TryParse(parts[1], out int seq))
                {
                    if (seq > maxSeq) maxSeq = seq;
                }
            }
            
            var startValue = maxSeq + 1;

            // 2. Create the sequence
            // Schema 'dcms' is assumed based on DbContext configuration
            await context.Database.ExecuteSqlRawAsync($"CREATE SEQUENCE IF NOT EXISTS dcms.{sequenceName} START WITH {startValue}");
            
            // 3. Retry getting value
            var result = await context.Database.SqlQueryRaw<long>($"SELECT nextval('dcms.{sequenceName}')").ToListAsync();
            nextVal = result.FirstOrDefault();
        }

        return $"{yearSuffix}-{nextVal:000}";
    }

    private static bool IsSequenceMissingError(Exception ex)
    {
        // Check for Postgres error code 42P01 (undefined_table) which also applies to sequences
        if (ex is PostgresException pgEx && pgEx.SqlState == "42P01") return true;
        
        // Check inner exception
        if (ex.InnerException is PostgresException innerPgEx && innerPgEx.SqlState == "42P01") return true;

        // Fallback checks for message text if SqlState isn't available
        var msg = ex.ToString().ToLower();
        return msg.Contains("does not exist") || msg.Contains("undefined relation");
    }

    /// <summary>
    /// Gets available years from the database for filtering
    /// </summary>
    public async Task<List<int>> GetAvailableYearsAsync()
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        
        var inboundYears = await context.Inbounds
            .Select(i => i.InboundDate.Year)
            .Distinct()
            .ToListAsync();

        var outboundYears = await context.Outbounds
            .Select(o => o.OutboundDate.Year)
            .Distinct()
            .ToListAsync();

        return inboundYears
            .Union(outboundYears)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();
    }
}
