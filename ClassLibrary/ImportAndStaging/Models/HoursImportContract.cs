namespace ClassLibrary.ImportAndStaging.Models;

public static class HoursImportContract
{
    public const string Clocking = "Clocking";
    public const string Salaried = "Salaried";
    public const string SalariedShift = "SalariedShift";
    public const string Contract = "Contract";
    public const string HoursMinutes = "HoursMinutes";
    public const string DecimalHours = "DecimalHours";

    public static IReadOnlyList<HoursColumn> Columns(string layout) => layout switch
    {
        Clocking => ClockingColumns,
        Salaried => SalariedColumns,
        SalariedShift => SalariedColumns,
        Contract => ContractColumns,
        _ => throw new InvalidDataException("Choose an hours export layout.")
    };

    public static bool IsSupported(string? layout) => layout is Clocking or Salaried or SalariedShift or Contract;

    public static string LayoutLabel(string? layout) => layout switch
    {
        Salaried => "Salaried (office hours)",
        SalariedShift => "Salaried 0.5 (shift)",
        Contract => "Contract",
        Clocking => "Legacy clocking",
        _ => layout ?? "Unknown"
    };

    private static readonly HoursColumn[] ClockingColumns =
    [
        new("CLOCK_NORMAL", "Normal Hours"),
        new("CLOCK_OT15", "Over Time_15"),
        new("CLOCK_SUN15", "Sunday_15"),
        new("CLOCK_SUN2", "Sunday_2")
    ];

    private static readonly HoursColumn[] SalariedColumns =
    [
        new("SAL_OT1", "OT1"),
        new("SAL_SUN15", "Sun15"),
        new("SAL_SUNOT", "SunOT"),
        new("SAL_PPH1", "PPH1"),
        new("SAL_PPH2", "PPH2")
    ];

    // Sage uses the same OT/Sunday/PPH fields across these three layouts.
    // Shared category codes also prevent duplicate hours across layout choices.
    private static readonly HoursColumn[] ContractColumns =
    [
        new("SAL_NORMAL", "Norm"),
        .. SalariedColumns
    ];
}

public sealed record HoursColumn(string Code, string Header);
