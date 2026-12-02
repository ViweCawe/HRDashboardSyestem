namespace ClassLibrary.PeoplAndEmployment.Models;

public sealed class EmployeeHistoryItem
{
    public string? CompanyRuleName { get; set; }
    public string? RemunerationDefinitionName { get; set; }
    public DateTime SnapshotDate { get; set; }
    public DateTime? PlannedEndDate { get; set; }
    public DateTime? TerminationDate { get; set; }
    public string? StatusName { get; set; }
    public string? DepartmentName { get; set; }
    public string? CostCentreName { get; set; }
    public string? JobTitleName { get; set; }
    public string? EmploymentTypeName { get; set; }
}
