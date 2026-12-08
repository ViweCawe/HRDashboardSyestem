namespace ClassLibrary.HoursAndLeave.Models;

public sealed class EmployeeLeaveBalance
{
    public long EmploymentId { get; set; }
    public string EmployeeCode { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string LeaveTypeCode { get; set; } = "";
    public string UnitCode { get; set; } = "";
    public DateTime PeriodEnd { get; set; }
    public decimal Entitlement { get; set; }
    public decimal BalanceBroughtForward { get; set; }
    public decimal AccruedThisPeriod { get; set; }
    public decimal Taken { get; set; }
    public decimal BalanceCarriedForward { get; set; }
    public string TakenBasis { get; set; } = "";
    public string FileName { get; set; } = "";
}
