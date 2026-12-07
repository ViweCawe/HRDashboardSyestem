using ClassLibrary.PeoplAndEmployment.Models;

namespace ClassLibrary.PeoplAndEmployment.Data;

public interface IEmployeeRepository
{
    Task<IReadOnlyList<EmployeeWorkforceTrendPoint>> GetWorkforceTrendAsync(EmployeeWorkforceQuery query, DateTime fromDate, CancellationToken cancellationToken = default);
    Task<EmployeeWorkforceReport> GetWorkforceAsync(EmployeeWorkforceQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EmployeeListItem>> GetAsync(DateTime asOfDate, string? search = null, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<EmployeeOverview?> GetOverviewAsync(long employmentId, DateTime? historyFromDate = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EmployeeMonthlyCount>> GetMonthlyCountsAsync(DateTime month, DateTime? historyFromDate = null, CancellationToken cancellationToken = default);
}
