using System.Security.Claims;
using Bunit;
using ClassLibrary.DataAccess;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Services;
using ClassLibrary.PeoplAndEmployment.Data;
using HrDashboard.Components.Shared;
using HrDashboard.Diagnostics;
using HrDashboard.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;
using UploadPage = HrDashboard.Components.Pages.Imports.Employees;
using ReviewPage = HrDashboard.Components.Pages.Imports.Batch;

namespace HrDashboard.Tests;

public sealed class ImportInteractionTests : BunitContext
{
    private const string ValidCsv = "Employee Code,First Name,Last Name,Date Engaged,Company,Employee Status,ID Number\nEX002,Alex,Example,01/02/2026,001 - Company,A - Active,TEST-PERSON-001";
    public ImportInteractionTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddLogging();
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(options =>
        {
            options.AddPolicy(HrPolicies.Read, p => p.RequireRole("HRAdmin", "HRReader"));
            options.AddPolicy(HrPolicies.Import, p => p.RequireRole("HRAdmin"));
        });
        Services.AddCascadingAuthenticationState();
        Services.AddSingleton<IHostEnvironment>(new TestHrEnvironment());
        Services.AddScoped<HrErrorReporter>();
        Services.AddSingleton<IEmployeeImportRepository, HrAccessTests.FixtureImportRepository>();
        Services.AddSingleton<IEmployeeRepository, HrAccessTests.FixtureEmployeeRepository>();
        Services.AddSingleton<IHoursRepository, HoursTestRepository>();
        Services.AddSingleton<EmployeeCsvReader>();
        Services.AddSingleton<EmployeeImportService>();
        Services.AddSingleton<AuthenticationStateProvider, TestAuthentication>();
    }
    [Theory]
    [InlineData(",", "01/02/2026")]
    [InlineData(";", "2026/07/01")]
    public void SelectingAndValidatingACsvOpensItsReviewPage(string delimiter, string engagementDate)
    {
        var page = Render<UploadPage>();
        page.Find("#source-date").Change("2026-07-31");
        Assert.True(ValidateButton(page).HasAttribute("disabled"));
        page.Find("#delimiter").Change(delimiter);
        var csv = ValidCsv.Replace("01/02/2026", engagementDate).Replace(",", delimiter);
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(csv, "employees.csv"));
        Assert.False(ValidateButton(page).HasAttribute("disabled"));
        ValidateButton(page).Click();
        page.WaitForAssertion(() => Assert.EndsWith("imports/employees/41", Services.GetRequiredService<NavigationManager>().Uri));
    }
    [Fact]
    public void AnInvalidCsvShowsTheErrorAndDoesNotNavigateToPublication()
    {
        var page = Render<UploadPage>();
        page.Find("#source-date").Change("2026-07-31");
        var originalUri = Services.GetRequiredService<NavigationManager>().Uri;
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("Employee Code\nEX002", "bad.csv"));
        ValidateButton(page).Click();
        page.WaitForAssertion(() => Assert.Contains("Missing columns", page.Find("[role=alert]").TextContent));
        Assert.Equal(originalUri, Services.GetRequiredService<NavigationManager>().Uri);
    }
    [Fact]
    public void PublishingAValidatedBatchReplacesTheActionWithTheEmployeeLink()
    {
        var page = Render<ReviewPage>(parameters => parameters.Add(p => p.BatchId, 41));
        page.FindAll("button").Single(b => b.TextContent.Contains("Publish 1 record")).Click();
        page.WaitForAssertion(() => Assert.Contains("Import published successfully", page.Markup));
        Assert.Single(page.FindAll("a"), a => a.GetAttribute("href") == "employees?asOf=2026-07-31");
        Assert.DoesNotContain(page.FindAll("button"), b => b.TextContent.Contains("Publish 1 record"));
    }
    [Theory]
    [InlineData(null)]
    [InlineData("Not a connection string")]
    public void ConnectionSetupFailurePausesUploadWithoutLosingTheErrorOrLeavingBusyState(string? connectionString)
    {
        Services.AddSingleton<IEmployeeImportRepository>(new EmployeeImportRepository(new SqlConnectionFactory(connectionString)));
        var page = Render<UploadPage>();
        page.Find("#source-date").Change("2026-07-31");
        Assert.Contains("Load recent imports", page.Find("[role=alert]").TextContent);
        Assert.Contains("HR-CONNECTION-CONFIG", page.Markup);
        var originalUri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.True(page.Find("#employee-file").HasAttribute("disabled"));
        Assert.True(ValidateButton(page).HasAttribute("disabled"));
        Assert.Contains("Validate file", ValidateButton(page).TextContent);
        Assert.False(page.FindAll("button").Single(b => b.TextContent.Contains("Refresh")).HasAttribute("disabled"));
        Assert.Equal(originalUri, Services.GetRequiredService<NavigationManager>().Uri);
        page.Find("#document-type").Change("Hours");
        Assert.Contains("HR-CONNECTION-CONFIG", page.Markup);
        Assert.True(ValidateButton(page).HasAttribute("disabled"));
    }
    [Theory]
    [InlineData("LeaveBalances")]
    public void DocumentSelectionClearsTheFileAndCannotStageAnUnsupportedSource(string type)
    {
        var page = Render<UploadPage>();
        page.Find("#source-date").Change("2026-07-31");
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(ValidCsv, "employees.csv"));
        page.Find("#document-type").Change(type);
        Assert.True(ValidateButton(page).HasAttribute("disabled"));
        Assert.True(page.Find("#employee-file").HasAttribute("disabled"));
        Assert.DoesNotContain("employees.csv ·", page.Markup);
        Assert.Contains("coming next", page.Markup);
    }
    [Fact]
    public void SnapshotDateMustBeSelectedExplicitly()
    {
        var page = Render<UploadPage>();
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(ValidCsv, "employees.csv"));
        Assert.True(ValidateButton(page).HasAttribute("disabled"));
        page.Find("#source-date").Change("2026-07-31");
        Assert.False(ValidateButton(page).HasAttribute("disabled"));
    }
    [Fact]
    public void HistoricalFileWithoutIdentityColumnsCanReachBatchReview()
    {
        var page = Render<UploadPage>();
        page.Find("#source-date").Change("2026-06-30");
        page.FindComponent<InputCheckbox>().Find("input").Change(true);
        var csv = "Employee Code,Date Engaged,Company,Employee Status\nEX002,2026/02/01,001 - Company,A - Active";
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(csv, "old-month.csv"));
        ValidateButton(page).Click();
        page.WaitForAssertion(() => Assert.EndsWith("imports/employees/41", Services.GetRequiredService<NavigationManager>().Uri));
    }
    [Fact]
    public void MonthlyComparisonUsesTheSelectedMonthAndShowsTheChange()
    {
        var page = Render<EmployeeMonthComparison>();
        page.Find("#comparison-month").Change("2026-08");
        page.WaitForAssertion(() => Assert.Contains("Jul 2026", page.Markup));
        Assert.Contains("Aug 2026", page.Markup);
        Assert.Contains("+1 active people", page.Markup);
    }
    [Fact]
    public void MissingMonthsAreUnavailableInsteadOfZeroEmployees()
    {
        Services.AddSingleton<IEmployeeRepository>(new HrAccessTests.FixtureEmployeeRepository { HasMonthlySnapshots = false });
        var page = Render<EmployeeMonthComparison>();
        Assert.Contains("No snapshot imported", page.Markup);
        Assert.Contains("Unavailable", page.Markup);
        Assert.DoesNotContain("Change:", page.Markup);
    }
    [Fact]
    public void InvalidReportingMonthDoesNotKeepStaleComparisonResults()
    {
        var page = Render<EmployeeMonthComparison>();
        Assert.Contains("Change:", page.Markup);
        page.Find("#comparison-month").Change("");
        Assert.Contains("Select a valid reporting month", page.Markup);
        Assert.DoesNotContain("Change:", page.Markup);
    }
    [Fact]
    public void BlockedMissingIdBatchExplainsTheHistoricalActionAndKeepsPublicationBlocked()
    {
        var page = Render<ReviewPage>(parameters => parameters.Add(p => p.BatchId, 42));
        Assert.Equal("Import as historical snapshot", page.Find("a[href='imports?historical=true']").TextContent.Trim());
        Assert.Contains("Publish button appears", page.Markup);
        Assert.DoesNotContain(page.FindAll("button"), b => b.TextContent.Contains("Publish 1 record"));
    }
    [Fact]
    public void WorkforceFiltersReachTheRepositoryAndResetPaging()
    {
        var fixture = (HrAccessTests.FixtureEmployeeRepository)Services.GetRequiredService<IEmployeeRepository>();
        var page = Render<HrDashboard.Components.Pages.Employees.Index>();
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Next").Click();
        Assert.Equal(50, fixture.LastWorkforceQuery!.Offset);
        page.Find("#filter-Status").Change("2");
        page.Find("#filter-CompanyRule").Change("3");
        page.Find("#filter-CostCentre").Change("4");
        page.Find("#filter-Department").Change("5");
        page.Find("#filter-Remuneration").Change("6");
        page.Find("#filter-WorkPattern").Change("1");
        page.WaitForAssertion(() =>
        {
            Assert.Equal(2, fixture.LastWorkforceQuery!.StatusId);
            Assert.Equal(3, fixture.LastWorkforceQuery.CompanyRuleId);
            Assert.Equal(4, fixture.LastWorkforceQuery.CostCentreId);
            Assert.Equal(5, fixture.LastWorkforceQuery.DepartmentId);
            Assert.Equal(6, fixture.LastWorkforceQuery.RemunerationDefinitionId);
            Assert.Equal(1, fixture.LastWorkforceQuery.WorkPatternId);
            Assert.Equal(0, fixture.LastWorkforceQuery.Offset);
        });
        Assert.Contains("MP - Monthly Permanent", page.Markup);
        Assert.Contains("SAL - Salaried", page.Markup);
        Assert.Contains("87 matching people", page.Markup); // Only one paged row in this fixture.
        Assert.Contains("+10", page.Markup);
    }
    [Fact]
    public void WorkforceCanCompareLastDecemberAndCustomSourceDates()
    {
        var fixture = (HrAccessTests.FixtureEmployeeRepository)Services.GetRequiredService<IEmployeeRepository>();
        var page = Render<HrDashboard.Components.Pages.Employees.Index>();
        page.FindAll("button").Single(b => b.TextContent.Contains("Now vs last December")).Click();
        Assert.Equal(new DateTime(DateTime.Today.Year - 1, 12, 31), fixture.LastWorkforceQuery!.CompareDate);
        page.Find("#as-of").Change("2026-11-30");
        page.Find("#compare-date").Change("2025-12-31");
        page.FindAll("button").Single(b => b.TextContent == "Apply filters").Click();
        Assert.Equal(new DateTime(2026, 11, 30), fixture.LastWorkforceQuery.AsOfDate);
        Assert.Equal(new DateTime(2025, 12, 31), fixture.LastWorkforceQuery.CompareDate);
    }
    [Fact]
    public void WorkforceMissingSourcesShowUnavailableAndNoInventedZeroDelta()
    {
        Services.AddSingleton<IEmployeeRepository>(new HrAccessTests.FixtureEmployeeRepository { HasMonthlySnapshots = false });
        var page = Render<HrDashboard.Components.Pages.Employees.Index>();
        Assert.Contains("No snapshot imported", page.Markup);
        Assert.Contains("Unavailable", page.Markup);
        Assert.DoesNotContain("+10", page.Markup);
    }
    [Fact]
    public void ImportDeletionNeedsConfirmationAndCanBeRestored()
    {
        var fixture = (HrAccessTests.FixtureImportRepository)Services.GetRequiredService<IEmployeeImportRepository>();
        var page = Render<ReviewPage>(p => p.Add(x => x.BatchId, 43));
        page.Find("#delete-import").Click();
        Assert.Equal(0, fixture.DeletionCalls);
        Assert.Contains("excluded from employee lists", page.Markup);
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Cancel").Click();
        Assert.Equal(0, fixture.DeletionCalls);
        page.Find("#delete-import").Click();
        page.Find("#confirm-import-removal").Click();
        page.WaitForAssertion(() => Assert.Contains("Import deleted from reporting", page.Markup));
        Assert.Equal(1, fixture.DeletionCalls);
        Assert.Equal("test-user", fixture.DeletionActor);
        Assert.Empty(page.FindAll("a[href='employees?asOf=2026-07-31']"));
        page.Find("#restore-import").Click();
        page.Find("#confirm-import-removal").Click();
        page.WaitForAssertion(() => Assert.Contains("Import restored", page.Markup));
        Assert.Single(page.FindAll("a[href='employees?asOf=2026-07-31']"));
    }
    [Fact]
    public void ImportDeletionRechecksAdministratorAccessBeforeWriting()
    {
        Services.AddSingleton<AuthenticationStateProvider, ReaderAuthentication>();
        var fixture = (HrAccessTests.FixtureImportRepository)Services.GetRequiredService<IEmployeeImportRepository>();
        var page = Render<ReviewPage>(p => p.Add(x => x.BatchId, 43));
        page.Find("#delete-import").Click();
        page.Find("#confirm-import-removal").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[role=alert]")));
        Assert.Equal(0, fixture.DeletionCalls);
    }

    private sealed class ReaderAuthentication : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, "reader-user"), new Claim(ClaimTypes.Role, "HRReader")], "Test"))));
    }

    [Fact]
    public void DatabaseFailurePausesUploadAndRefreshResumesAfterRecovery()
    {
        var fixture = (HrAccessTests.FixtureImportRepository)Services.GetRequiredService<IEmployeeImportRepository>();
        fixture.RecentFailure = new InvalidOperationException("Private server information");
        var page = Render<UploadPage>();
        Assert.True(page.Find("#employee-file").HasAttribute("disabled"));
        Assert.True(ValidateButton(page).HasAttribute("disabled"));
        Assert.Contains("Upload is paused", page.Markup);
        Assert.DoesNotContain("Your first import starts here", page.Markup);
        Assert.DoesNotContain("Private server information", page.Markup);
        fixture.RecentFailure = null;
        page.FindAll("button").Single(b => b.TextContent.Contains("Refresh")).Click();
        page.WaitForAssertion(() => Assert.False(page.Find("#employee-file").HasAttribute("disabled")));
        Assert.DoesNotContain("Upload is paused", page.Markup);
        Assert.DoesNotContain("HR-REQUEST", page.Markup);
    }
    [Theory]
    [InlineData("timeout", "HR-IMPORT-INTERRUPTED")]
    [InlineData("cancelled", "HR-IMPORT-INTERRUPTED")]
    [InlineData("browser", "HR-FILE-READ")]
    public async Task InterruptedBrowserUploadStaysUsableAndCanRetry(string failure, string expectedCode)
    {
        var page = Render<UploadPage>();
        page.Find("#source-date").Change("2026-07-31");
        var initialUri = Services.GetRequiredService<NavigationManager>().Uri;
        await page.InvokeAsync(() => page.FindComponent<InputFile>().Instance.OnChange.InvokeAsync(new InputFileChangeEventArgs([new InterruptedBrowserFile(failure)])));
        ValidateButton(page).Click();
        page.WaitForAssertion(() => Assert.Contains(expectedCode, page.Markup));
        Assert.DoesNotContain("Private failure details", page.Markup);
        Assert.True(ValidateButton(page).HasAttribute("disabled"));
        Assert.Equal(initialUri, Services.GetRequiredService<NavigationManager>().Uri);
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(ValidCsv, "retry.csv"));
        ValidateButton(page).Click();
        page.WaitForAssertion(() => Assert.EndsWith("imports/employees/41", Services.GetRequiredService<NavigationManager>().Uri));
    }

    private sealed class InterruptedBrowserFile(string failure) : IBrowserFile
    {
        public string Name => "synthetic.csv";
        public DateTimeOffset LastModified => DateTimeOffset.UtcNow;
        public long Size => 100;
        public string ContentType => "text/csv";
        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
            => throw failure switch
            {
                "timeout" => new TimeoutException("Private failure details"),
                "cancelled" => new OperationCanceledException("Private failure details"),
                _ => new JSException("Private failure details")
            };
    }

    [Theory]
    [InlineData("selected.csv", 100)]
    [InlineData("selected.xlsx", 100)]
    [InlineData("large.csv", 6291456)]
    public async Task SelectingAFileOnlyUpdatesMetadataWithoutReadingOrWriting(string name, long size)
    {
        var fixture = (HrAccessTests.FixtureImportRepository)Services.GetRequiredService<IEmployeeImportRepository>();
        var page = Render<UploadPage>();
        page.Find("#source-date").Change("2026-07-31");
        var originalUri = Services.GetRequiredService<NavigationManager>().Uri;
        var selected = new MetadataOnlyBrowserFile(name, size);
        await page.InvokeAsync(() => page.FindComponent<InputFile>().Instance.OnChange.InvokeAsync(new InputFileChangeEventArgs([selected])));
        Assert.Contains(name, page.Markup);
        Assert.False(ValidateButton(page).HasAttribute("disabled"));
        Assert.Equal(0, selected.ReadAttempts);
        Assert.Equal(0, fixture.StageCalls);
        Assert.Equal(0, fixture.PublishCalls);
        Assert.Equal(originalUri, Services.GetRequiredService<NavigationManager>().Uri);
        Assert.DoesNotContain("HR-REQUEST", page.Markup);
    }

    private sealed class MetadataOnlyBrowserFile(string name, long size) : IBrowserFile
    {
        public int ReadAttempts { get; private set; }
        public string Name => name;
        public DateTimeOffset LastModified => DateTimeOffset.UtcNow;
        public long Size => size;
        public string ContentType => "application/octet-stream";
        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
        {
            ReadAttempts++;
            throw new InvalidOperationException("Selection must not read file contents.");
        }
    }

    [Fact]
    public void WorkforceDefaultsToJulyFinancialYearAndRetainsOlderComparisons()
    {
        var fixture = (HrAccessTests.FixtureEmployeeRepository)Services.GetRequiredService<IEmployeeRepository>();
        var page = Render<HrDashboard.Components.Pages.Employees.Index>();
        Assert.Equal(ClassLibrary.Reporting.FinancialYear.Start(DateTime.Today).Year.ToString(), page.Find("#financial-year").GetAttribute("value"));
        Assert.Empty(page.FindAll("#filter-Company"));
        page.Find("#financial-year").Change("2025");
        Assert.Equal(new DateTime(2026, 6, 30), fixture.LastWorkforceQuery!.AsOfDate);
        page.FindAll("button").Single(b => b.TextContent.Contains("Now vs last December")).Click();
        Assert.Equal(new DateTime(DateTime.Today.Year - 1, 12, 31), fixture.LastWorkforceQuery.CompareDate);
    }
    [Fact]
    public void EmployeeHistoryDefaultsToJulyAndCanRequestAllRetainedDates()
    {
        var fixture = (HrAccessTests.FixtureEmployeeRepository)Services.GetRequiredService<IEmployeeRepository>();
        var page = Render<HrDashboard.Components.Pages.Employees.Overview>(p => p.Add(x => x.EmploymentId, 101));
        Assert.Equal(ClassLibrary.Reporting.FinancialYear.Start(DateTime.Today), fixture.LastHistoryFromDate);
        page.Find("#all-history").Change(true);
        Assert.Null(fixture.LastHistoryFromDate);
        Assert.True(page.Find("#history-from").HasAttribute("disabled"));
        page.Find("#all-history").Change(false);
        page.Find("#history-from").Change("2025-07-01");
        Assert.Equal(new DateTime(2025, 7, 1), fixture.LastHistoryFromDate);
    }

    private static AngleSharp.Dom.IElement ValidateButton(IRenderedComponent<UploadPage> page)
            => page.FindAll("button").Single(b => b.TextContent.Contains("Validate file"));

    private sealed class TestAuthentication : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, "test-user"), new Claim(ClaimTypes.Role, "HRAdmin")], "Test"))));
    }
}
