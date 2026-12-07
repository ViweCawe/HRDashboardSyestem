using System.Data;
using ClassLibrary.DataAccess;
using ClassLibrary.HoursAndLeave.Models;
using ClassLibrary.PeoplAndEmployment.Models;
using Dapper;

namespace ClassLibrary.HoursAndLeave.Data;

public sealed class LeaveRepository(ISqlConnectionFactory connections) : ILeaveRepository
{
    public async Task<LeaveOverviewReport> GetOverviewAsync(LeaveOverviewQuery query, CancellationToken cancellationToken = default)
    {
        query.Validate();
        await using var connection = await connections.OpenAsync(cancellationToken);
        using var result = await connection.QueryMultipleAsync(new CommandDefinition("hr.spLeave_Overview", new
        {
            FromDate = query.FromDate.Date,
            ToDate = query.ToDate.Date,
            Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            query.DepartmentId,
            query.CostCentreId,
            query.EmploymentId,
            query.Offset,
            query.PageSize
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return new(await result.ReadSingleAsync<LeaveOverviewSummary>(),
            (await result.ReadAsync<LeaveOverviewEmployee>()).AsList(),
            (await result.ReadAsync<LeaveOverviewCell>()).AsList(),
            (await result.ReadAsync<LeaveOverviewTotal>()).AsList(),
            (await result.ReadAsync<EmployeeFilterOption>()).AsList());
    }

    public async Task<IReadOnlyList<EmployeeLeaveBalance>> GetBalancesAsync(DateTime asOf, long? employmentId = null, bool history = false, string? search = null, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<EmployeeLeaveBalance>(new CommandDefinition("hr.spLeave_Balances", new
        {
            AsOfDate = asOf.Date,
            EmploymentId = employmentId,
            History = history,
            Search = search,
            Offset = offset,
            PageSize = pageSize
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }

    public async Task<IReadOnlyList<LeaveType>> GetTypesAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<LeaveType>(new CommandDefinition("hr.spLeave_Types", commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }
}
