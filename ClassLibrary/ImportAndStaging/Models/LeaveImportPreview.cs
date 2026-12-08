namespace ClassLibrary.ImportAndStaging.Models;

public sealed record PreparedLeaveRow(int SourceRowNumber, string RawDataJson, string NormalizedDataJson, string ValidationStatus);
public sealed record LeaveImportPreview(IReadOnlyList<PreparedLeaveRow> Rows, IReadOnlyList<ImportIssue> Issues);
