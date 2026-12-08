namespace ClassLibrary.Reporting;

public interface IVisualReportRepository
{
    Task<VisualReport> GetAsync(VisualReportQuery query, CancellationToken cancellationToken = default);
}
