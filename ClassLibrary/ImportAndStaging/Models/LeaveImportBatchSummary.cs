namespace ClassLibrary.ImportAndStaging.Models;

public sealed class LeaveImportBatchSummary
{
    public long ImportBatchId { get; set; }
    public string FileName { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public string LeaveUnit { get; set; } = "";
    public string LeaveTakenBasis { get; set; } = "";
    public int RowCount { get; set; }
    public int ValidRowCount { get; set; }
    public int InvalidRowCount { get; set; }
    public int IssueCount { get; set; }
    public int PublishedEntryCount { get; set; }
}
