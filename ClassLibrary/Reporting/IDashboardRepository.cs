namespace ClassLibrary.Reporting;

public interface IDashboardRepository
{
    Task<DashboardReport> GetAsync(DateTime from, DateTime asOf, string? leaveTypeCode = null, CancellationToken cancellationToken = default);
}
