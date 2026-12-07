namespace ClassLibrary.HoursAndLeave.Models;

public sealed class LeaveRequest
{
    public long LeaveRequestId { get; set; }
    public long EmploymentId { get; set; }
    public string EmployeeCode { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string LeaveTypeCode { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public decimal Days { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedOn { get; set; }
    public byte[] Version { get; set; } = [];
}
