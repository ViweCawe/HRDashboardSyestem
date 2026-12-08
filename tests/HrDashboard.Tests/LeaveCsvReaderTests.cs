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

    private const string SpacerHeader = "Employee Code;Display Name;Leave   Definition Code;;Entitlement;Balance Brought Forward;Accrued This   Period;Taken;Balance Carried Forward;;;";

    [Fact]
    public void EmptySpacerColumnsDoNotShiftNamedLeaveAmounts()
    {
        var preview = reader.Read(SpacerHeader + "\nEX001;Test Employee;TEST_ANNUAL;;15;0,65;1,25;0;1,9;;;", Options, ";");
        Assert.Empty(preview.Issues);
        var row = Assert.Single(preview.Rows);
        var record = JsonSerializer.Deserialize<LeaveImportRecord>(row.NormalizedDataJson)!;
        Assert.Equal(15m, record.Entitlement);
        Assert.Equal(0.65m, record.BalanceBroughtForward);
        Assert.Equal(1.25m, record.AccruedThisPeriod);
        Assert.Equal(0m, record.Taken);
        Assert.Equal(1.9m, record.BalanceCarriedForward);
        var raw = JsonDocument.Parse(row.RawDataJson).RootElement;
        Assert.Equal("1,25", raw.GetProperty("Accrued This   Period").GetString());
        Assert.Equal("", raw.GetProperty("[Unnamed column 4]").GetString());
        Assert.Equal("", raw.GetProperty("[Unnamed column 12]").GetString());
    }

    [Fact]
    public void PopulatedUnnamedColumnsRequireReviewEvenWhenTheirValueIsZero()
    {
        var preview = reader.Read(SpacerHeader + "\nEX001;Test Employee;TEST_ANNUAL;;15;10;0;1;9;0;;", Options, ";");
        Assert.Contains(preview.Issues, issue => issue.SourceField == "Unnamed column 10" && issue.RuleCode == "UnmappedLeaveColumn");
        var row = Assert.Single(preview.Rows);
        Assert.Equal("Invalid", row.ValidationStatus);
        Assert.Equal("0", JsonDocument.Parse(row.RawDataJson).RootElement.GetProperty("[Unnamed column 10]").GetString());
    }

    [Fact]
    public void MisalignedSourceValuesAreNotMovedIntoEmptyRequiredFields()
    {
        var preview = reader.Read(SpacerHeader + "\nEX001;Test Employee;TEST_STUDY;;;;10;10;0;;0;10", Options, ";");
        var row = Assert.Single(preview.Rows);
        var record = JsonSerializer.Deserialize<LeaveImportRecord>(row.NormalizedDataJson)!;
        Assert.Equal("Invalid", row.ValidationStatus);
        Assert.Null(record.Entitlement);
        Assert.Null(record.BalanceBroughtForward);
        Assert.Contains(preview.Issues, issue => issue.SourceField == "Entitlement");
        Assert.Contains(preview.Issues, issue => issue.SourceField == "Unnamed column 12");
    }

    [Fact]
    public void RealDuplicateHeadingsStillIdentifyTheConflictingPositions()
    {
        var error = Assert.Throws<InvalidDataException>(() => reader.Read(Header + ",, Taken ", Options));
        Assert.Contains("named column 'Taken'", error.Message);
        Assert.Contains("7, 10", error.Message);
    }

    [Fact]
    public void HeadingWhitespaceIsNormalizedWithoutRewritingRawNamedKeys()
    {
        var csv = Csv.Replace("Leave Definition Code", "Leave   Definition\tCode")
            .Replace("Accrued This Period", "Accrued\u00a0This  Period")
            .Replace("Period End Date", "Period   End Date");
        var preview = reader.Read(csv, Options);
        Assert.Empty(preview.Issues);
        var raw = JsonDocument.Parse(preview.Rows[0].RawDataJson).RootElement;
        Assert.Equal("EX_ANNUAL", raw.GetProperty("Leave   Definition\tCode").GetString());
    }

    [Theory]
    [InlineData(";")]
    [InlineData(",")]
    public void DecimalCommaDaysWorkWithSemicolonsOrQuotedCommaCsv(string delimiter)
    {
        var fields = new[] { "EX001", "Test Employee", "TEST_ANNUAL", "15", "5,75", "1,25", "1", "6" };
        var csv = Header.Replace(",", delimiter) + "\n"
            + string.Join(delimiter, fields.Select(value => delimiter == "," ? $"\"{value}\"" : value));
        var preview = reader.Read(csv, Options, delimiter);
        Assert.Empty(preview.Issues);
        Assert.Equal(5.75m, JsonSerializer.Deserialize<LeaveImportRecord>(preview.Rows[0].NormalizedDataJson)!.BalanceBroughtForward);
        Assert.Equal("5,75", JsonDocument.Parse(preview.Rows[0].RawDataJson).RootElement.GetProperty("Balance Brought Forward").GetString());
    }

    [Theory]
    [InlineData("1.234,50")]
    [InlineData("1,234.50")]
    [InlineData("1,234,50")]
    [InlineData("0,00001")]
    [InlineData("1 234,50")]
    public void MixedGroupingSeparatorsAndExcessCommaPrecisionRemainInvalid(string amount)
    {
        var csv = Header.Replace(',', ';') + $"\nEX001;Test Employee;TEST_ANNUAL;15;10;0;{amount};10";
        Assert.Contains(reader.Read(csv, Options, ";").Issues,
            issue => issue.SourceField == "Taken" && issue.RuleCode == "InvalidLeaveQuantity");
    }

    [Fact]
    public void GeneratedUnnamedKeysCannotOverwriteAnActualSourceHeading()
    {
        var csv = Header + ",,[Unnamed column 9]\nEX001,Test Employee,TEST_ANNUAL,15,10,0,0,10,,source metadata";
        var preview = reader.Read(csv, Options);
        Assert.Empty(preview.Issues);
        var raw = JsonDocument.Parse(preview.Rows[0].RawDataJson).RootElement;
        Assert.Equal("source metadata", raw.GetProperty("[Unnamed column 9]").GetString());
        Assert.Equal("", raw.GetProperty("[Unnamed column 9]_").GetString());
    }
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
