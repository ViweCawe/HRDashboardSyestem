using System.Data;
using ClassLibrary.DataAccess;
using ClassLibrary.HoursAndLeave.Models;
using ClassLibrary.PeoplAndEmployment.Models;
using Dapper;

namespace ClassLibrary.HoursAndLeave.Data;

public sealed class HoursRepository(ISqlConnectionFactory connections) : IHoursRepository
{
    public async Task<HoursOverviewReport> GetOverviewAsync(HoursOverviewQuery query, CancellationToken cancellationToken = default)
    {
        query.Validate();
        await using var connection = await connections.OpenAsync(cancellationToken);
        using var result = await connection.QueryMultipleAsync(new CommandDefinition("hr.spHours_Overview", new
        {
            FromDate = query.FromDate.Date,
            ToDate = query.ToDate.Date,
            Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            query.DepartmentId,
            query.CostCentreId,
            query.CategoryId,
            query.Layout,
            query.Offset,
            query.PageSize
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return new(await result.ReadSingleAsync<HoursOverviewSummary>(),
            (await result.ReadAsync<HoursEmployeeSummary>()).AsList(),
            (await result.ReadAsync<EmployeeFilterOption>()).AsList());
    }

    public async Task<HoursEmployeeBreakdown> GetForPersonAsync(long personId, HoursOverviewQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        query.Validate();
        await using var connection = await connections.OpenAsync(cancellationToken);
        using var result = await connection.QueryMultipleAsync(new CommandDefinition("hr.spHours_ForPerson", new
        {
            PersonId = personId,
            FromDate = query.FromDate.Date,
            ToDate = query.ToDate.Date,
            Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            query.DepartmentId,
            query.CostCentreId,
            query.CategoryId,
            query.Layout,
            query.Offset,
            query.PageSize
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return new(await result.ReadSingleAsync<int>(), (await result.ReadAsync<HoursOverviewRow>()).AsList());
    }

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
