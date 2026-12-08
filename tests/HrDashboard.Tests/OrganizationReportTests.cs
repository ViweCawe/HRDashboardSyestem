using ClassLibrary.HoursAndLeave.Models;
using ClassLibrary.Reporting;
using Xunit;

namespace HrDashboard.Tests;

public sealed class OrganizationReportTests
{
    [Fact]
    public void VisualReportRejectsInvalidRangesAndAcceptsUnknownAssignments()
    {
        var query = new VisualReportQuery(new(2026, 7, 1), new(2026, 9, 30), 0);
        query.Validate();
        Assert.Throws<InvalidDataException>(() => (query with { FromDate = new(2027, 1, 1) }).Validate());
        Assert.Throws<InvalidDataException>(() => (query with { ToDate = new(2028, 7, 1) }).Validate());
        Assert.Throws<InvalidDataException>(() => (query with { DepartmentId = -1 }).Validate());
    }

    [Fact]
    public void LeaveColumnsUseOnlyTheExactImportedDefinitionCodes()
    {
        var columns = LeaveOverviewColumn.ForCodes(["STUDY", "ANN_15", "ACC_ANN_15", "SICK_30", "STUDY"]);
        Assert.Equal(new[] { "ACC_ANN_15", "ANN_15", "SICK_30", "STUDY" }, columns.Select(column => column.Code));
        Assert.All(columns, column => Assert.Equal(column.Code, column.Label));
        Assert.DoesNotContain(columns, column => column.Code == "UNPAID");
        Assert.Empty(LeaveOverviewColumn.ForCodes([]));
    }

    [Fact]
    public void ReportQueriesAcceptUnknownClassificationButRejectInvalidRangeAndPaging()
    {
        var leave = new LeaveOverviewQuery(new(2026, 7, 1), new(2026, 7, 31), DepartmentId: 0);
        leave.Validate();
        Assert.Throws<InvalidDataException>(() => (leave with { ToDate = new(2026, 6, 30) }).Validate());
        Assert.Throws<InvalidDataException>(() => (leave with { EmploymentId = 0 }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (leave with { Offset = -1 }).Validate());
        var hours = new HoursOverviewQuery(new(2026, 7, 1), new(2026, 7, 31), CostCentreId: 0);
        hours.Validate();
        Assert.Throws<InvalidDataException>(() => (hours with { Layout = "Unsupported" }).Validate());
        Assert.Throws<InvalidDataException>(() => (hours with { CategoryId = 0 }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (hours with { PageSize = 101 }).Validate());
    }

    [Fact]
    public void HoursEquivalentUsesStoredMinutesRatherThanSummingSourceHmmValues()
    {
        var row = new HoursOverviewRow { SourceQuantity = 138.02m, MinutesQuantity = 8282, HoursFormat = "HoursMinutes" };
        Assert.InRange(row.EquivalentHours, 138.033333m, 138.033334m);
        Assert.NotEqual(row.SourceQuantity, row.EquivalentHours);
    }
}
