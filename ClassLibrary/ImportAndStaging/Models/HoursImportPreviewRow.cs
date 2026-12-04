namespace ClassLibrary.ImportAndStaging.Models;

public sealed class HoursImportPreviewRow
{
    public int SourceRowNumber { get; set; }
    public string? EmployeeCode { get; set; }
    public DateTime? WorkDate { get; set; }
    public string ValidationStatus { get; set; } = string.Empty;
    public long? ResolvedEmploymentId { get; set; }
    public string? DisplayName { get; set; }
    public int QuantityCount { get; set; }
    public string? QuantitiesJson { get; set; }
}
