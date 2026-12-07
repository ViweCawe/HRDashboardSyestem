namespace HrDashboard.Components.Shared;

public sealed record MonthlyChartPoint(DateTime Month, decimal? Value);
public sealed record MonthlyChartSeries(string Label, IReadOnlyList<MonthlyChartPoint> Points);
