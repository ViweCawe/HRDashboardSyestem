using System.Data;
using System.Text.Json;
using ClassLibrary.DataAccess;
using ClassLibrary.HoursAndLeave.Models;
using Dapper;

namespace ClassLibrary.HoursAndLeave.Data;

public sealed class LeaveRepository(ISqlConnectionFactory connections) : ILeaveRepository
{
    public async Task<IReadOnlyList<LeaveRequest>> GetRequestsAsync(DateTime from, DateTime to, long? employmentId = null, string? status = null, string? search = null, int offset = 0, CancellationToken cancellationToken = default)
    {
        if (to < from || offset < 0)
        {
            throw new ArgumentException("Choose a valid date range and page.");
        }

        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<LeaveRequest>(new CommandDefinition("hr.spLeave_Requests", new
        {
            FromDate = from.Date,
            ToDate = to.Date,
            EmploymentId = employmentId,
            Status = status,
            Search = search,
            Offset = offset
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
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

    public async Task<long> CreateAsync(LeaveRequestDraft draft, string actor, CancellationToken cancellationToken = default)
    {
        draft.Validate();
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await connection.QuerySingleAsync<long>(new CommandDefinition("hr.spLeaveRequest_Create", new
        {
            draft.EmploymentId,
            draft.SubmissionId,
            LeaveTypeCode = draft.LeaveTypeCode.Trim(),
            DaysJson = JsonSerializer.Serialize(draft.Dates),
            draft.Notes,
            Actor = actor
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }

    public async Task SetStatusAsync(long requestId, byte[] version, string status, string actor, string? note = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        if (status is not ("Approved" or "Rejected" or "Cancelled") || version.Length != 8 || note?.Length > 1000)
        {
            throw new InvalidDataException("Choose a valid leave decision, current record and note up to 1,000 characters.");
        }

        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("hr.spLeaveRequest_SetStatus", new
        {
            LeaveRequestId = requestId,
            ExpectedVersion = version,
            Status = status,
            Actor = actor,
            Note = note
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<LeaveRequestDay>> GetDaysAsync(long requestId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<LeaveRequestDay>(new CommandDefinition("hr.spLeaveRequest_Days", new
        {
            LeaveRequestId = requestId
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }

    public async Task<IReadOnlyList<LeaveRequestEvent>> GetEventsAsync(long requestId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<LeaveRequestEvent>(new CommandDefinition("hr.spLeaveRequest_Events", new
        {
            LeaveRequestId = requestId
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }
}
