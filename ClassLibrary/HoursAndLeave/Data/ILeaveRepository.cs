using ClassLibrary.HoursAndLeave.Models;

namespace ClassLibrary.HoursAndLeave.Data;

public interface ILeaveRepository
{
    Task<LeaveOverviewReport> GetOverviewAsync(LeaveOverviewQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EmployeeLeaveBalance>> GetBalancesAsync(DateTime asOf, long? employmentId = null, bool history = false, string? search = null, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LeaveType>> GetTypesAsync(CancellationToken cancellationToken = default);
}
