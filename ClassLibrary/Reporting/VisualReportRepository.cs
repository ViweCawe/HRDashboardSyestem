using System.Data;
using ClassLibrary.DataAccess;
using ClassLibrary.PeoplAndEmployment.Models;
using Dapper;

namespace ClassLibrary.Reporting;

public sealed class VisualReportRepository(ISqlConnectionFactory connections) : IVisualReportRepository
{
    public async Task<VisualReport> GetAsync(VisualReportQuery query, CancellationToken cancellationToken = default)
    {
        query.Validate();
        await using var connection = await connections.OpenAsync(cancellationToken);
        using var result = await connection.QueryMultipleAsync(new CommandDefinition("hr.spVisualReporting_Overview", new
        {
            FromDate = query.FromDate.Date,
            ToDate = query.ToDate.Date,
            query.DepartmentId,
            query.CostCentreId,
            LeaveTypeCode = string.IsNullOrWhiteSpace(query.LeaveTypeCode) ? null : query.LeaveTypeCode.Trim()
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return new(await result.ReadSingleAsync<VisualReportSummary>(),
            (await result.ReadAsync<DepartmentReportValue>()).AsList(),
            (await result.ReadAsync<DepartmentReportMonth>()).AsList(),
            (await result.ReadAsync<EmployeeFilterOption>()).AsList(),
            (await result.ReadAsync<string>()).AsList());
    }
}
