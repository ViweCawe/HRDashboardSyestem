using System.Data;
using ClassLibrary.DataAccess;
using ClassLibrary.PeoplAndEmployment.Models;
using Dapper;

namespace ClassLibrary.PeoplAndEmployment.Data;

public sealed class EmployeeRepository(ISqlConnectionFactory connections) : IEmployeeRepository
{
    public async Task<IReadOnlyList<EmployeeWorkforceTrendPoint>> GetWorkforceTrendAsync(EmployeeWorkforceQuery query,
        DateTime fromDate, CancellationToken cancellationToken = default)
    {
        if (fromDate.Date > query.AsOfDate.Date || (query.AsOfDate.Year - fromDate.Year) * 12 + query.AsOfDate.Month - fromDate.Month > 23)
        {
            throw new InvalidDataException("Choose a workforce trend period of up to 24 calendar months.");
        }
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<EmployeeWorkforceTrendPoint>(new CommandDefinition("hr.spEmployee_WorkforceTrend", new
        {
            FromDate = fromDate.Date,
            AsOfDate = query.AsOfDate.Date,
            Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            query.StatusId,
            query.CompanyRuleId,
            query.CostCentreId,
            query.DepartmentId,
            query.RemunerationDefinitionId,
            query.WorkPatternId
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }

    public async Task<EmployeeWorkforceReport> GetWorkforceAsync(EmployeeWorkforceQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(query.Offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.PageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.PageSize, 100);
        await using var connection = await connections.OpenAsync(cancellationToken);
        using var result = await connection.QueryMultipleAsync(new CommandDefinition("hr.spEmployee_Workforce", new
        {
            AsOfDate = query.AsOfDate.Date,
            CompareDate = query.CompareDate.Date,
            Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            query.StatusId,
            query.CompanyRuleId,
            query.CostCentreId,
            query.DepartmentId,
            query.RemunerationDefinitionId,
            query.WorkPatternId,
            query.Offset,
            query.PageSize
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return new((await result.ReadAsync<EmployeeListItem>()).AsList(),
            (await result.ReadAsync<EmployeeWorkforcePeriod>()).AsList(),
            (await result.ReadAsync<EmployeeWorkforceBreakdown>()).AsList(),
            (await result.ReadAsync<EmployeeFilterOption>()).AsList());
    }

    public async Task<IReadOnlyList<EmployeeMonthlyCount>> GetMonthlyCountsAsync(DateTime month, DateTime? historyFromDate = null, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<EmployeeMonthlyCount>(new CommandDefinition(
            "hr.spEmployee_MonthlyCounts", new
            {
                Month = new DateTime(month.Year, month.Month, 1),
                HistoryFromDate = historyFromDate?.Date
            },
            commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }

    public async Task<IReadOnlyList<EmployeeListItem>> GetAsync(DateTime asOfDate, string? search = null, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<EmployeeListItem>(new CommandDefinition(
            "hr.spEmployee_List", new
            {
                AsOfDate = asOfDate.Date,
                Search = search,
                Offset = offset,
                PageSize = pageSize
            },
            commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return rows.AsList();
    }

    public async Task<EmployeeOverview?> GetOverviewAsync(long employmentId, DateTime? historyFromDate = null, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        using var result = await connection.QueryMultipleAsync(new CommandDefinition(
            "hr.spEmployee_Overview", new
            {
                EmploymentId = employmentId,
                HistoryFromDate = historyFromDate?.Date
            },
            commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        var employee = await result.ReadSingleOrDefaultAsync<EmployeeListItem>();
        var engagements = (await result.ReadAsync<EmployeeListItem>()).AsList();
        var history = (await result.ReadAsync<EmployeeHistoryItem>()).AsList();
        var changes = (await result.ReadAsync<EmployeeChangeItem>()).AsList();
        return employee is null ? null : new(employee, engagements, history, changes);
    }
}
