using System.Text;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.ImportAndStaging.Services;
using Xunit;

namespace HrDashboard.Tests;

public sealed class HoursImportServiceTests
{
    internal const string Csv = "Employee Code,Normal Hours,Over Time_15,Sunday_15,Sunday_2\nEX002,138.02,0.38,15.07,0";
    internal static HoursImportOptions Options => new(new(2026, 7, 1), new(2026, 7, 31), "Clocking", "HoursMinutes");

    [Fact]
    public async Task StagingPreservesSourceHashPeriodFormatAndActor()
    {
        var repository = new HoursTestRepository();
        var service = new HoursImportService(new(), repository);
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Csv));
        await service.StageAsync(stream, @"C:\Exports\hours.csv", Options, "test-admin");
        Assert.Equal("hours.csv", repository.FileName);
        Assert.Equal("test-admin", repository.Actor);
        Assert.Equal(Options, repository.Options);
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Csv))), repository.FileHash);
        Assert.Empty(repository.Preview!.Issues);
    }

    [Theory]
    [InlineData("hours.xlsx", false)]
    [InlineData("hours.csv", true)]
    public async Task InvalidFileTypeOrEncodingDoesNotReachTheDatabase(string fileName, bool invalidUtf8)
    {
        var repository = new HoursTestRepository();
        var service = new HoursImportService(new(), repository);
        await using var stream = new MemoryStream(invalidUtf8 ? [0xff, 0xfe, 0xc0] : Encoding.UTF8.GetBytes(Csv));
        await Assert.ThrowsAsync<InvalidDataException>(() => service.StageAsync(stream, fileName, Options, "test-admin"));
        Assert.Equal(0, repository.StageCalls);
    }

    [Fact]
    public async Task SizeAndCancellationGatesDoNotPartiallyStage()
    {
        var repository = new HoursTestRepository();
        var service = new HoursImportService(new(), repository);
        await using var large = new MemoryStream(new byte[HoursImportService.MaxFileSize + 1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.StageAsync(large, "hours.csv", Options, "test-admin"));
        await using var normal = new MemoryStream(Encoding.UTF8.GetBytes(Csv));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.StageAsync(normal, "hours.csv", Options,
            "test-admin", cancellationToken: cancellation.Token));
        Assert.Equal(0, repository.StageCalls);
    }

    [Fact]
    public async Task SettingsAndActorAreRequiredBeforeStaging()
    {
        var repository = new HoursTestRepository();
        var service = new HoursImportService(new(), repository);
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Csv));
        await Assert.ThrowsAsync<InvalidDataException>(() => service.StageAsync(stream, "hours.csv", Options with { HoursFormat = "" }, "test-admin"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => service.StageAsync(stream, "hours.csv", Options, " "));
        Assert.Equal(0, repository.StageCalls);
    }

    [Fact]
    public async Task QuantityErrorsRemainReviewableRatherThanLosingSourceRows()
    {
        var repository = new HoursTestRepository();
        var service = new HoursImportService(new(), repository);
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Csv.Replace("138.02", "6.62")));
        Assert.Equal("Review", (await service.StageAsync(stream, "hours.csv", Options, "test-admin")).Status);
        Assert.Equal("Invalid", Assert.Single(repository.Preview!.Rows).ValidationStatus);
    }
}
