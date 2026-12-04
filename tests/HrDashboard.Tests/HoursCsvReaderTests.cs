using System.Text.Json;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.ImportAndStaging.Services;
using Xunit;

namespace HrDashboard.Tests;

public sealed class HoursCsvReaderTests
{
    private readonly HoursCsvReader reader = new();
    private const string ClockHeader = "Employee Code,Normal Hours,Over Time_15,Sunday_15,Sunday_2";
    private static HoursImportOptions Options(string format = HoursImportContract.HoursMinutes, string layout = HoursImportContract.Clocking)
        => new(new DateTime(2026, 7, 1), new DateTime(2026, 7, 31), layout, format);

    [Theory]
    [InlineData("138.02", "8282")]
    [InlineData("149.3", "8970")]
    [InlineData("0.53", "53")]
    [InlineData("4.5", "290")]
    [InlineData("0", "0")]
    public void HoursMinutesUsesDecimalPlacesRatherThanDecimalHours(string source, string expectedMinutes)
    {
        var result = reader.Read(ClockHeader + "\nC00001," + source + ",0,0,0", Options());
        Assert.Empty(result.Issues);
        var record = Record(result);
        Assert.Equal(decimal.Parse(expectedMinutes, System.Globalization.CultureInfo.InvariantCulture), record.Values[0].MinutesQuantity);
        Assert.Equal(source, JsonDocument.Parse(result.Rows[0].RawDataJson).RootElement.GetProperty("Normal Hours").GetString());
    }

    [Theory]
    [InlineData("0.53", "31.8")]
    [InlineData("6.62", "397.2")]
    [InlineData("0.0001", "0.006")]
    public void DecimalHoursPreservesFractionalMinutesWithoutRounding(string source, string expectedMinutes)
    {
        var result = reader.Read(ClockHeader + "\n000123," + source + ",0,0,0", Options(HoursImportContract.DecimalHours));
        Assert.Empty(result.Issues);
        Assert.Equal("000123", Record(result).EmployeeCode);
        Assert.Equal(decimal.Parse(expectedMinutes, System.Globalization.CultureInfo.InvariantCulture), Record(result).Values[0].MinutesQuantity);
    }

    [Theory]
    [InlineData("6.62")]
    [InlineData("1.60")]
    [InlineData("1.999")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("1:30")]
    [InlineData("999999999999999999999")]
    public void InvalidHoursMinutesRequireReviewInsteadOfGuessing(string source)
    {
        var result = reader.Read(ClockHeader + "\nC1," + source + ",0,0,0", Options());
        Assert.Contains(result.Issues, issue => issue.SourceField == "Normal Hours" && issue.RuleCode == "InvalidHours");
        Assert.Equal("Invalid", result.Rows[0].ValidationStatus);
    }

    [Fact]
    public void DecimalHoursCannotSilentlyLoseSourcePrecision()
    {
        var result = reader.Read(ClockHeader + "\nC1,0.00001,0,0,0", Options(HoursImportContract.DecimalHours));
        Assert.Contains(result.Issues, issue => issue.RuleCode == "InvalidHours");
    }

    [Fact]
    public void SalariedLayoutKeepsEveryPayrollCategorySeparate()
    {
        var result = reader.Read("EmployeeCode;OT1;Sun15;Sun OT;PPH1;PPH2\nC1;0.53;0;0;4.5;0",
            Options(HoursImportContract.DecimalHours, HoursImportContract.Salaried), ";");
        Assert.Empty(result.Issues);
        Assert.Equal(5, Record(result).Values.Count);
        Assert.Equal(31.8m, Record(result).Values.Single(value => value.CategoryCode == "SAL_OT1").MinutesQuantity);
        Assert.Equal(270m, Record(result).Values.Single(value => value.CategoryCode == "SAL_PPH1").MinutesQuantity);
    }

    [Theory]
    [InlineData(HoursImportContract.Salaried)]
    [InlineData(HoursImportContract.SalariedShift)]
    public void OfficeAndShiftExportsUseTheSameFiveCategories(string layout)
    {
        var result = reader.Read("EmployeeCode,OT1,Sun15,SunOT,PPH1,PPH2\nEX002,1,2,3,4,5",
            Options(HoursImportContract.DecimalHours, layout));
        Assert.Empty(result.Issues);
        Assert.Equal(new[] { "SAL_OT1", "SAL_SUN15", "SAL_SUNOT", "SAL_PPH1", "SAL_PPH2" },
            Record(result).Values.Select(value => value.CategoryCode));
        Assert.Equal(new decimal[] { 60, 120, 180, 240, 300 },
            Record(result).Values.Select(value => value.MinutesQuantity));
    }

    [Fact]
    public void ContractExportRetainsAllSixQuantitiesAndRawEvidence()
    {
        var result = reader.Read("EmployeeCode,Norm,OT1,Sun15,SunOT,PPH1,PPH2\nEX002,74.70,2.62,21.23,0.72,0,6.05",
            Options(HoursImportContract.DecimalHours, HoursImportContract.Contract));
        Assert.Empty(result.Issues);
        var record = Record(result);
        Assert.Equal("EX002", record.EmployeeCode);
        Assert.Equal(new[] { "SAL_NORMAL", "SAL_OT1", "SAL_SUN15", "SAL_SUNOT", "SAL_PPH1", "SAL_PPH2" },
            record.Values.Select(value => value.CategoryCode));
        Assert.Equal(new decimal[] { 4482, 157.2m, 1273.8m, 43.2m, 0, 363 },
            record.Values.Select(value => value.MinutesQuantity));
        Assert.Equal("74.70", JsonDocument.Parse(result.Rows[0].RawDataJson).RootElement.GetProperty("Norm").GetString());
    }

    [Fact]
    public void ContractQuantitiesCannotBeSilentlyInterpretedAsHoursMinutes()
    {
        var result = reader.Read("EmployeeCode,Norm,OT1,Sun15,SunOT,PPH1,PPH2\nEX002,74.70,2.62,21.23,0.72,0,6.05",
            Options(HoursImportContract.HoursMinutes, HoursImportContract.Contract));
        Assert.Equal("Invalid", result.Rows[0].ValidationStatus);
        Assert.Equal(new[] { "Norm", "OT1", "SunOT" }, result.Issues.Select(issue => issue.SourceField));
    }

    [Theory]
    [InlineData(",", ";", "semicolons")]
    [InlineData(";", ",", "commas")]
    public void WrongDelimiterExplainsHowToCorrectTheImport(string selected, string actual, string expected)
    {
        var csv = "EmployeeCode,Norm,OT1,Sun15,SunOT,PPH1,PPH2\nEX002,1,0,0,0,0,0".Replace(",", actual);
        var exception = Assert.Throws<InvalidDataException>(() => reader.Read(csv,
            Options(HoursImportContract.DecimalHours, HoursImportContract.Contract), selected));
        Assert.Contains(expected, exception.Message);
        Assert.Contains("CSV delimiter", exception.Message);
    }

    [Fact]
    public void ContractLayoutRequiresBothPublicHolidayColumns()
    {
        var exception = Assert.Throws<InvalidDataException>(() => reader.Read(
            "EmployeeCode,Norm,OT1,Sun15,SunOT\nEX002,1,0,0,0",
            Options(HoursImportContract.DecimalHours, HoursImportContract.Contract)));
        Assert.Contains("PPH1, PPH2", exception.Message);
    }

    [Theory]
    [InlineData(HoursImportContract.Salaried)]
    [InlineData(HoursImportContract.SalariedShift)]
    public void SalariedSelectionCannotDiscardTheContractNormalHours(string layout)
    {
        var exception = Assert.Throws<InvalidDataException>(() => reader.Read(
            "EmployeeCode,Norm,OT1,Sun15,SunOT,PPH1,PPH2\nEX002,74.70,2.62,21.23,0.72,0,6.05",
            Options(HoursImportContract.DecimalHours, layout)));
        Assert.Contains("Choose the Contract layout", exception.Message);
    }

    [Fact]
    public void BlankIsMissingWhileZeroIsAnExplicitQuantity()
    {
        var result = reader.Read(ClockHeader + "\nC1,,0,,", Options());
        Assert.Empty(result.Issues);
        Assert.Equal("CLOCK_OT15", Assert.Single(Record(result).Values).CategoryCode);
        Assert.Equal(0m, Record(result).Values[0].SourceQuantity);
        Assert.Contains(reader.Read(ClockHeader + "\nC1,,,,", Options()).Issues, issue => issue.RuleCode == "MissingHours");
    }

    [Fact]
    public void WorkDateMustBelongToTheSelectedPeriod()
    {
        var result = reader.Read(ClockHeader + ",Work Date\nC1,1,0,0,0,2026/08/01", Options());
        Assert.Contains(result.Issues, issue => issue.SourceField == "Work Date" && issue.RuleCode == "InvalidRange");
    }

    [Fact]
    public void BindingDatesAndExtraSourceFieldsAreRetainedWithoutRequiringIdentityDocuments()
    {
        var result = reader.Read("\uFEFF" + ClockHeader + ",Date Engaged,Work Date,Extra\nC1,1,0,0,0,2/7/2012,2026/07/03,raw-value", Options());
        Assert.Empty(result.Issues);
        Assert.Equal(new DateTime(2012, 7, 2), Record(result).DateEngaged);
        Assert.Equal(new DateTime(2026, 7, 3), Record(result).WorkDate);
        Assert.Contains("raw-value", result.Rows[0].RawDataJson);
    }

    [Fact]
    public void DuplicatePeriodRowsNeedReviewButDifferentWorkDatesAreAllowed()
    {
        var duplicate = reader.Read(ClockHeader + "\nC1,1,0,0,0\nC1,2,0,0,0", Options());
        Assert.Contains(duplicate.Issues, issue => issue.RuleCode == "DuplicateHoursRow");
        var dated = reader.Read(ClockHeader + ",Work Date\nC1,1,0,0,0,2026/07/01\nC1,2,0,0,0,2026/07/02", Options());
        Assert.Empty(dated.Issues);
    }

    [Theory]
    [InlineData("", "HoursMinutes")]
    [InlineData("Clocking", "")]
    [InlineData("Other", "DecimalHours")]
    public void MissingOrUnknownImportSettingsAreNotGuessed(string layout, string format)
    {
        Assert.Throws<InvalidDataException>(() => reader.Read(ClockHeader + "\nC1,1,0,0,0", Options(format, layout)));
    }

    [Fact]
    public void InvalidPeriodAndMissingLayoutColumnsFailBeforeStaging()
    {
        Assert.Throws<InvalidDataException>(() => reader.Read(ClockHeader + "\nC1,1,0,0,0",
            Options() with { PeriodEnd = new DateTime(2026, 6, 30) }));
        Assert.Throws<InvalidDataException>(() => reader.Read(ClockHeader + "\nC1,1,0,0,0",
            Options(HoursImportContract.DecimalHours, HoursImportContract.Salaried)));
        Assert.Throws<InvalidDataException>(() => reader.Read("Employee Code,EmployeeCode,Normal Hours,Over Time_15,Sunday_15,Sunday_2\nC1,C1,1,0,0,0", Options()));
    }

    [Fact]
    public void StructuralCsvErrorsAreNotPartiallyImported()
    {
        Assert.Throws<InvalidDataException>(() => reader.Read(ClockHeader + "\nC1,1,0", Options()));
        Assert.Throws<InvalidDataException>(() => reader.Read(ClockHeader + "\n\"C1,1,0,0,0", Options()));
        Assert.Throws<InvalidDataException>(() => reader.Read(ClockHeader, Options()));
    }

    private static HoursImportRecord Record(HoursImportPreview result)
        => JsonSerializer.Deserialize<HoursImportRecord>(result.Rows[0].NormalizedDataJson)!;
}
