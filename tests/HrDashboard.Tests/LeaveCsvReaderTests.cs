using System.Text;
using System.Text.Json;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.ImportAndStaging.Services;
using Xunit;

namespace HrDashboard.Tests;

public sealed class LeaveCsvReaderTests
{
    internal const string Header = "EmployeeCode,Display Name,Leave Definition Code,Entitlement,Balance Brought Forward,Accrued This Period,Taken,Balance Carried Forward";
    internal const string Csv = Header + "\nPeriod End Date,31/07/2026,,,,,,\nEX002,Alex Example,EX_ANNUAL,15,10,1.25,2,9.25";
    private static readonly LeaveImportOptions Options = new(new(2026, 7, 1), new(2026, 7, 31));
    private readonly LeaveCsvReader reader = new();
    [Theory]
    [InlineData(",")]
    [InlineData(";")]
    public void SageMetadataAndQuantitiesRetainTheirSourceRowsAndPrecision(string delimiter)
    {
        var preview = reader.Read(Csv.Replace(",", delimiter), Options, delimiter);
        Assert.Empty(preview.Issues);
        Assert.Equal(3, Assert.Single(preview.Rows).SourceRowNumber);
        var record = JsonSerializer.Deserialize<LeaveImportRecord>(preview.Rows[0].NormalizedDataJson)!;
        Assert.Equal("EX002", record.EmployeeCode);
        Assert.Equal(1.25m, record.AccruedThisPeriod);
        Assert.Equal(2m, record.Taken);
        Assert.Contains("Alex Example", preview.Rows[0].RawDataJson);
    }

    [Fact]
    public void MetadataCanPrecedeTheHeaderAndMustMatchTheSelectedPeriod()
    {
        var csv = "Period End Date,31/07/2026\n" + Header + "\nEX002,Alex,EX_ANNUAL,15,10,0,0,10";
        Assert.Empty(reader.Read(csv, Options).Issues);
        Assert.Throws<InvalidDataException>(() => reader.Read(csv, Options with { PeriodEnd = new(2026, 8, 31) }));
    }

    [Fact]
    public void MultipleLeaveTypesBelongToOneEmployeeWithoutRequiringIdentityDocuments()
    {
        var preview = reader.Read(Csv + "\nEX002,Alex,EX_SICK,30,19,0,3,16", Options);
        Assert.Equal(2, preview.Rows.Count);
        Assert.Empty(preview.Issues);
        Assert.Contains(reader.Read(Csv + "\nEX002,Alex,EX_ANNUAL,15,10,0,0,10", Options).Issues, issue => issue.RuleCode == "DuplicateLeaveBalance");
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("0.00001")]
    [InlineData("")]
    [InlineData("NaN")]
    [InlineData("1.00000")]
    [InlineData("-79228162514264337593543950335")]
    [InlineData("79228162514264337593543950335")]
    public void InvalidTakenAmountsAreNotRoundedOrMadeZero(string taken)
    {
        var preview = reader.Read(Header + $"\nEX002,Alex,EX_ANNUAL,15,10,0,{taken},10", Options);
        Assert.Contains(preview.Issues, issue => issue.SourceField == "Taken" && issue.RuleCode == "InvalidLeaveQuantity");
    }

    [Fact]
    public void NegativeBalancesArePreservedAndMissingColumnsOrWrongDelimiterAreActionable()
    {
        var preview = reader.Read(Header + "\nEX002,Alex,EX_ANNUAL,15,-2,0,0,-2", Options);
        Assert.Empty(preview.Issues);
        Assert.Throws<InvalidDataException>(() => reader.Read("EmployeeCode\nEX002", Options));
        Assert.Contains("delimiter", Assert.Throws<InvalidDataException>(() => reader.Read(Csv.Replace(',', ';'), Options)).Message);
        Assert.Throws<InvalidDataException>(() => reader.Read(Csv, Options with { UnitCode = "Hours" }));
        Assert.Throws<InvalidDataException>(() => reader.Read(Csv, Options with { TakenBasis = "YTD" }));
    }

    [Fact]
    public async Task UploadUsesTheConfirmedDaysPeriodContractAndStagesOnlyOnExplicitRead()
    {
        var repository = new LeaveTestRepository();
        var service = new LeaveImportService(reader, repository);
        await using var file = new MemoryStream(Encoding.UTF8.GetBytes(Csv));
        await service.StageAsync(file, "C:\\exports\\leave.csv", Options, "synthetic-admin");
        Assert.Equal(1, repository.StageCalls);
        Assert.Equal("Days", repository.ImportOptions!.UnitCode);
        Assert.Equal("Period", repository.ImportOptions.TakenBasis);
        Assert.Equal("synthetic-admin", repository.Actor);
        Assert.Empty(repository.Preview!.Issues);
    }
}
