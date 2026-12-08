using ClassLibrary.HoursAndLeave.Models;

namespace ClassLibrary.HoursAndLeave.Data;

public interface IHoursRepository
{
    Task<HoursEmployeeBreakdown> GetForPersonAsync(long personId, HoursOverviewQuery query, CancellationToken cancellationToken = default);
    Task<HoursOverviewReport> GetOverviewAsync(HoursOverviewQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EmployeeHoursRow>> GetForEmploymentAsync(long employmentId, DateTime? fromDate = null,
        DateTime? toDate = null, int offset = 0, int pageSize = 100, CancellationToken cancellationToken = default);
}
