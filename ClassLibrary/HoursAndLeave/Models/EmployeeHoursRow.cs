namespace ClassLibrary.HoursAndLeave.Models;

public sealed class EmployeeHoursRow
{
    public long HoursEntryId { get; set; }
    public long EmploymentId { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public DateTime? WorkDate { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string HoursLayout { get; set; } = string.Empty;
    public string HoursFormat { get; set; } = string.Empty;
    public decimal? SourceQuantity { get; set; }
    public decimal MinutesQuantity { get; set; }
    public long SourceBatchId { get; set; }
    public string FileName { get; set; } = string.Empty;
}
