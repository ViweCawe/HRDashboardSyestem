namespace ClassLibrary.ImportAndStaging.Models;

public sealed record HoursImportOptions(DateTime PeriodStart, DateTime PeriodEnd, string Layout, string HoursFormat)
{
    public void Validate()
    {
        if (PeriodEnd.Date < PeriodStart.Date)
        {
            throw new InvalidDataException("The reporting period end cannot precede its start.");
        }

        if (Layout is not (HoursImportContract.Clocking or HoursImportContract.Salaried))
        {
            throw new InvalidDataException("Choose the clocking or salaried export layout.");
        }

        if (HoursFormat is not (HoursImportContract.HoursMinutes or HoursImportContract.DecimalHours))
        {
            throw new InvalidDataException("Choose H.MM (hours/minutes) or decimal hours. Formats are not guessed.");
        }
    }
}
