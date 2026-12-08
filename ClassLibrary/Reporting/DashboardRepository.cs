using System.Data;
using ClassLibrary.DataAccess;
using Dapper;

namespace ClassLibrary.Reporting;

public sealed class DashboardRepository(ISqlConnectionFactory connections) : IDashboardRepository
{
    public async Task<DashboardReport> GetAsync(DateTime from, DateTime asOf, string? leaveTypeCode = null, CancellationToken cancellationToken = default)
    {
        if (from.Date > asOf.Date || (asOf.Year - from.Year) * 12 + asOf.Month - from.Month > 23)
        {
            throw new InvalidDataException("Choose a reporting range of up to 24 calendar months.");
        }

        await using var connection = await connections.OpenAsync(cancellationToken);
        using var result = await connection.QueryMultipleAsync(new CommandDefinition("hr.spDashboard_Overview", new
        {
            FromDate = from.Date,
            AsOfDate = asOf.Date,
            LeaveTypeCode = leaveTypeCode
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return new(await result.ReadSingleAsync<DashboardSummary>(), (await result.ReadAsync<DashboardMonth>()).AsList());
    }
}
