using ClassLibrary.HoursAndLeave.Models;

namespace ClassLibrary.HoursAndLeave.Data;

public interface ILeaveRepository
{
    Task<IReadOnlyList<LeaveRequest>> GetRequestsAsync(DateTime from, DateTime to, long? employmentId = null, string? status = null, string? search = null, int offset = 0, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EmployeeLeaveBalance>> GetBalancesAsync(DateTime asOf, long? employmentId = null, bool history = false, string? search = null, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LeaveType>> GetTypesAsync(CancellationToken cancellationToken = default);
    Task<long> CreateAsync(LeaveRequestDraft draft, string actor, CancellationToken cancellationToken = default);
    Task SetStatusAsync(long requestId, byte[] version, string status, string actor, string? note = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LeaveRequestDay>> GetDaysAsync(long requestId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LeaveRequestEvent>> GetEventsAsync(long requestId, CancellationToken cancellationToken = default);
}
