namespace ClassLibrary.PeoplAndEmployment.Models;

public sealed class EmployeeListItem
{
    public long PersonId { get; set; }
    public long EmploymentId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public DateTime DateEngaged { get; set; }
    public DateTime? TerminationDate { get; set; }
    public DateTime? PlannedEndDate { get; set; }
    public DateTime? SnapshotDate { get; set; }
    public string? StatusName { get; set; }
    public string? DepartmentName { get; set; }
    public string? PositionName { get; set; }
    public string? GenderCode { get; set; }
    public string? RacialGroupCode { get; set; }
    public string? JobTitleName { get; set; }
    public string? CompanyRuleName { get; set; }
    public string? CostCentreName { get; set; }
    public string? RemunerationDefinitionName { get; set; }
    public string? WorkPatternName { get; set; }
    public string EmployeeTypeLabel => CompanyRuleName ?? "Not supplied";
}
