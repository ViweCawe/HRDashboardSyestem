namespace ClassLibrary.ImportAndStaging.Models;

public sealed class HoursImportBatchSummary
{
    public long ImportBatchId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public string HoursLayout { get; set; } = string.Empty;
    public string HoursFormat { get; set; } = string.Empty;
    public int RowCount { get; set; }
    public int ValidRowCount { get; set; }
    public int InvalidRowCount { get; set; }
    public int IssueCount { get; set; }
    public int PublishedEntryCount { get; set; }
    public DateTime? DeletedOn { get; set; }
    public string? DeletedBy { get; set; }
}
