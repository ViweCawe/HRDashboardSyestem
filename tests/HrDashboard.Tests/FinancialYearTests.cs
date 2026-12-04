using ClassLibrary.Reporting;
using Xunit;
namespace HrDashboard.Tests;

public sealed class FinancialYearTests
{
    [Theory]
    [InlineData(2026, 6, 30, 2025)]
    [InlineData(2026, 7, 1, 2026)]
    [InlineData(2026, 12, 3, 2026)]
    [InlineData(2027, 1, 1, 2026)]
    public void JulyDefinesTheFinancialYear(int year, int month, int day, int expectedYear)
        => Assert.Equal(new DateTime(expectedYear, 7, 1), FinancialYear.Start(new DateTime(year, month, day)));
    [Fact]
    public void MinimumDateDoesNotUnderflow()
    {
        Assert.Equal(DateTime.MinValue, FinancialYear.Start(DateTime.MinValue));
        Assert.Equal(DateTime.MinValue, FinancialYear.PreviousComparison(DateTime.MinValue));
    }
    [Fact]
    public void DefaultComparisonDoesNotLeaveTheNewFinancialYear()
            => Assert.Equal(new DateTime(2026, 7, 1), FinancialYear.PreviousComparison(new DateTime(2026, 7, 15)));
}
