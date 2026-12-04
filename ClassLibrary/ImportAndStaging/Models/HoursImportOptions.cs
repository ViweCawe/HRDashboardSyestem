namespace ClassLibrary.ImportAndStaging.Models;

public sealed record HoursImportOptions(DateTime PeriodStart, DateTime PeriodEnd, string Layout, string HoursFormat)
{
    public void Validate()
    {
        if (PeriodEnd.Date < PeriodStart.Date)
        {
            throw new InvalidDataException("The reporting period end cannot precede its start.");
        }

        if (!HoursImportContract.IsSupported(Layout))
        {
            throw new InvalidDataException("Choose the salaried office, salaried shift, contract or legacy clocking export layout.");
        }

        if (HoursFormat is not (HoursImportContract.HoursMinutes or HoursImportContract.DecimalHours))
        {
            throw new InvalidDataException("Choose H.MM (hours/minutes) or decimal hours. Formats are not guessed.");
        }
    }
}
