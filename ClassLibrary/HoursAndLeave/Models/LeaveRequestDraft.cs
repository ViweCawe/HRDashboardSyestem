namespace ClassLibrary.HoursAndLeave.Models;

public sealed record LeaveRequestDraft(long EmploymentId, string LeaveTypeCode, IReadOnlyList<LeaveRequestDay> Dates, string? Notes)
{
    public Guid SubmissionId { get; init; } = Guid.NewGuid();

    public void Validate()
    {
        if (SubmissionId == Guid.Empty || EmploymentId <= 0 || string.IsNullOrWhiteSpace(LeaveTypeCode) || LeaveTypeCode.Trim().Length > 30)
        {
            throw new InvalidDataException("Choose an employee engagement and supply the Sage leave type code (up to 30 characters).");
        }

        if (Notes?.Length > 1000 || Dates.Count is < 1 or > 366)
        {
            throw new InvalidDataException("Supply 1–366 dated leave allocations and a note up to 1,000 characters.");
        }

        if (Dates.Any(day => day.LeaveDate == default || day.Days <= 0 || day.Days > 1 || ((decimal.GetBits(day.Days)[3] >> 16) & 255) > 4 || decimal.Round(day.Days, 4) != day.Days) || Dates.Select(day => day.LeaveDate.Date).Distinct().Count() != Dates.Count)
        {
            throw new InvalidDataException("Each leave date must be unique with more than 0 and at most 1 day, up to four decimal places. Enter actual leave dates; weekends and holidays are not guessed.");
        }
    }
}
