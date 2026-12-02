namespace ClassLibrary.PeoplAndEmployment.Models;

public sealed record EmployeeWorkforceQuery
{
    public DateTime AsOfDate { get; init; } = DateTime.Today;
    public DateTime CompareDate { get; init; } = DateTime.Today.AddMonths(-1);
    public string? Search { get; init; }
    public int? CompanyId { get; init; }
    public int? StatusId { get; init; }
    public int? CompanyRuleId { get; init; }
    public int? CostCentreId { get; init; }
    public int? DepartmentId { get; init; }
    public int? WorkPatternId { get; init; }
    public int? RemunerationDefinitionId { get; init; }
    public int Offset { get; init; }
    public int PageSize { get; init; } = 50;
}
