namespace ClassLibrary.ImportAndStaging.Models;

public sealed record PreparedHoursRow(int SourceRowNumber, string RawDataJson, string NormalizedDataJson, string ValidationStatus);

public sealed record HoursImportPreview(IReadOnlyList<PreparedHoursRow> Rows, IReadOnlyList<ImportIssue> Issues);
