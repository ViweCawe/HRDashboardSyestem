using ClassLibrary.HoursAndLeave.Models;
using Xunit;

namespace HrDashboard.Tests;

public sealed class LeaveRequestDraftTests
{
    [Fact]
    public void ActualDatedAllocationsPreservePartialDaysAcrossMonths()
    {
        var draft = new LeaveRequestDraft(101, "EX_ANNUAL", [new() { LeaveDate = new(2026, 7, 31), Days = 0.5m }, new() { LeaveDate = new(2026, 8, 3), Days = 1 }], null);
        draft.Validate();
        Assert.Equal(1.5m, draft.Dates.Sum(day => day.Days));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("0.00001")]
    [InlineData("1.00000")]
    public void InvalidDayAmountsAreRejected(string value)
    {
        var draft = new LeaveRequestDraft(101, "EX_ANNUAL", [new() { LeaveDate = new(2026, 7, 31), Days = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture) }], null);
        Assert.Throws<InvalidDataException>(draft.Validate);
    }

    [Fact]
    public void MissingEngagementMissingTypeAndDuplicateDatesCannotBeCaptured()
    {
        var dates = new LeaveRequestDay[]
        {
            new()
            {
                LeaveDate = new(2026, 7, 31),
                Days = 1
            }
        };
        Assert.Throws<InvalidDataException>(() => new LeaveRequestDraft(0, "EX_ANNUAL", dates, null).Validate());
        Assert.Throws<InvalidDataException>(() => new LeaveRequestDraft(101, "", dates, null).Validate());
        Assert.Throws<InvalidDataException>(() => new LeaveRequestDraft(101, "EX_ANNUAL", [dates[0], dates[0]], null).Validate());
    }
}
