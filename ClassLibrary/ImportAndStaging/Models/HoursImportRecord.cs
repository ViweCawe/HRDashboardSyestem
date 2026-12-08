namespace ClassLibrary.ImportAndStaging.Models;

public sealed class HoursImportRecord
{
    public string? EmployeeCode { get; set; }
    public DateTime? DateEngaged { get; set; }
    public DateTime? WorkDate { get; set; }
    public List<HoursImportValue> Values { get; set; } = [];
}

public sealed record HoursImportValue(string CategoryCode, decimal SourceQuantity, decimal MinutesQuantity);
