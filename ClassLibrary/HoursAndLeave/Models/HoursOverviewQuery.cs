using ClassLibrary.ImportAndStaging.Models;

namespace ClassLibrary.HoursAndLeave.Models;

public sealed record HoursOverviewQuery(DateTime FromDate, DateTime ToDate, string? Search = null,
    int? DepartmentId = null, int? CostCentreId = null, int? CategoryId = null,
    string? Layout = null, int Offset = 0, int PageSize = 50)
{
    public void Validate()
    {
        if (FromDate == default || FromDate.Date > ToDate.Date || DepartmentId < 0 || CostCentreId < 0
            || CategoryId <= 0 || (Layout is not null && !HoursImportContract.IsSupported(Layout)))
        {
            throw new InvalidDataException("Choose a valid hours period and report filters.");
        }
        ArgumentOutOfRangeException.ThrowIfNegative(Offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(PageSize, 100);
    }
}
