using ClassLibrary.HoursAndLeave.Models;
using Xunit;

namespace HrDashboard.Tests;

public sealed class OrganizationReportTests
{
    [Fact]
    public void LeaveColumnsFollowTheScopeAndRetainAdditionalSourceCodes()
    {
        var columns = LeaveOverviewColumn.ForCodes(["STUDY", "ANN_15", "ACC_ANN_15", "SICK_30", "study"]);
        Assert.Equal(new[] { "UNPAID", "IOD_LVE", "MAT_LVE", "PATERN", "UNION", "STUDY", "FAM_LVE" }, columns.Take(7).Select(column => column.Code));
        Assert.Equal("Union Leave", columns.Single(column => column.Code == "UNION").Label);
        Assert.Equal(1, columns.Count(column => column.Code == "STUDY"));
        Assert.Contains(columns, column => column.Code == "ANN_15");
        Assert.Contains(columns, column => column.Code == "ACC_ANN_15");
        Assert.Contains(columns, column => column.Code == "SICK_30");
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
