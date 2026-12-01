namespace ClassLibrary.PeoplAndEmployment.Models;

public sealed class EmployeeMonthlyCount
{
    public DateTime MonthStart { get; set; }
    public DateTime? SnapshotDate { get; set; }
    public int? ActivePeople { get; set; }
    public int? SnapshotRecords { get; set; }
}
