using System.Data;
using ClassLibrary.DataAccess;
using ClassLibrary.HoursAndLeave.Models;
using Dapper;

namespace ClassLibrary.HoursAndLeave.Data;

public sealed class HoursRepository(ISqlConnectionFactory connections) : IHoursRepository
{
    public async Task<IReadOnlyList<EmployeeHoursRow>> GetForEmploymentAsync(long employmentId,
        DateTime? fromDate = null, DateTime? toDate = null, int offset = 0, int pageSize = 100,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 500);
        if (fromDate > toDate)
        {
            throw new ArgumentException("The range end cannot precede its start.");
        }

        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<EmployeeHoursRow>(new CommandDefinition("hr.spHours_ForEmployment", new
        {
            EmploymentId = employmentId,
            FromDate = fromDate?.Date,
            ToDate = toDate?.Date,
            Offset = offset,
            PageSize = pageSize
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }
}
