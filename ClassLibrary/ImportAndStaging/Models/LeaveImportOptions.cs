namespace ClassLibrary.ImportAndStaging.Models;

public sealed record LeaveImportOptions(DateTime PeriodStart, DateTime PeriodEnd, string UnitCode = "Days", string TakenBasis = "Period")
{
    public void Validate()
    {
        if (PeriodStart == default || PeriodEnd < PeriodStart)
        {
            throw new InvalidDataException("Choose the actual leave reporting period start and end.");
        }

        if (UnitCode != "Days" || TakenBasis != "Period")
        {
            throw new InvalidDataException("HR confirmed Days with Taken for the selected reporting period. Other interpretations are not supported by this import.");
        }
    }
}
