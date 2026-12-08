namespace ClassLibrary.ImportAndStaging.Models;

public sealed class LeaveImportRecord
{
    public string? EmployeeCode { get; set; }
    public DateTime? DateEngaged { get; set; }
    public string? LeaveTypeCode { get; set; }
    public decimal? Entitlement { get; set; }
    public decimal? BalanceBroughtForward { get; set; }
    public decimal? AccruedThisPeriod { get; set; }
    public decimal? Taken { get; set; }
    public decimal? BalanceCarriedForward { get; set; }
}
