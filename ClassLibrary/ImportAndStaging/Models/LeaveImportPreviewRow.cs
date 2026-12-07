namespace ClassLibrary.ImportAndStaging.Models;

public sealed class LeaveImportPreviewRow
{
    public int SourceRowNumber { get; set; }
    public string? EmployeeCode { get; set; }
    public string? LeaveTypeCode { get; set; }
    public decimal? Taken { get; set; }
    public decimal? BalanceCarriedForward { get; set; }
    public long? ResolvedEmploymentId { get; set; }
    public string ValidationStatus { get; set; } = "";
}
