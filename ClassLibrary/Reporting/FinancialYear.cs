namespace ClassLibrary.Reporting;

public static class FinancialYear
{
    public static DateTime Start(DateTime date) => date.Year == 1 && date.Month < 7
        ? DateTime.MinValue
        : new(date.Month >= 7 ? date.Year : date.Year - 1, 7, 1);
    public static DateTime PreviousComparison(DateTime date)
    {
        var month = new DateTime(date.Year, date.Month, 1);
        var previous = month == DateTime.MinValue ? month : month.AddDays(-1);
        return previous >= Start(date) ? previous : Start(date);
    }

    public static string Label(DateTime date)
    {
        var start = Start(date);
        return $"{start.Year}/{(start.Year + 1) % 100:00}";
    }
}
