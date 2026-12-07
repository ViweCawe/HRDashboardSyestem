using System.Security.Claims;
using System.Text;
using Bunit;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.HoursAndLeave.Models;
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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.JSInterop;
using Xunit;
using HoursPage = HrDashboard.Components.Pages.Imports.Hours;
using BatchPage = HrDashboard.Components.Pages.Imports.HoursBatch;

namespace HrDashboard.Tests;

public sealed class HoursInteractionTests : BunitContext
{
    private readonly HoursTestRepository repository = new();
    private readonly MutableAuthentication authentication = new();

    public HoursInteractionTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddLogging();
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(options =>
        {
            options.AddPolicy(HrPolicies.Read, policy => policy.RequireRole("HRAdmin", "HRReader"));
            options.AddPolicy(HrPolicies.Import, policy => policy.RequireRole("HRAdmin"));
        });
        Services.AddCascadingAuthenticationState();
        Services.AddSingleton<IHostEnvironment>(new TestHrEnvironment());
        Services.AddScoped<HrErrorReporter>();
        Services.AddSingleton<IHoursImportRepository>(repository);
        Services.AddSingleton<IHoursRepository>(repository);
        Services.AddSingleton<AuthenticationStateProvider>(authentication);
        Services.AddSingleton<HoursCsvReader>();
        Services.AddSingleton<HoursImportService>();
        Services.AddSingleton<IEmployeeRepository, HrAccessTests.FixtureEmployeeRepository>();
    }

    [Theory]
    [InlineData("Clocking", "HoursMinutes")]
    [InlineData("Salaried", "DecimalHours")]
    [InlineData("SalariedShift", "DecimalHours")]
    [InlineData("Contract", "DecimalHours")]
    public void ValidationStagesTheSelectedLayoutFormatAndPeriod(string layout, string format)
    {
        var page = Render<HoursPage>();
        SetOptions(page, layout, format);
        var csv = layout switch
        {
            "Clocking" => HoursImportServiceTests.Csv,
            "Contract" => "EmployeeCode,Norm,OT1,Sun15,SunOT,PPH1,PPH2\nEX002,74.70,2.62,21.23,0.72,0,6.05",
            _ => "EmployeeCode,OT1,Sun15,SunOT,PPH1,PPH2\nEX002,0.53,0,0,4.5,0"
        };
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(csv, "hours.csv"));
        Assert.Equal(0, repository.StageCalls);
        page.Find("#validate-hours").Click();
        page.WaitForAssertion(() => Assert.EndsWith("imports/hours/71", Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Equal(layout, repository.Options!.Layout);
        Assert.Equal(format, repository.Options.HoursFormat);
        Assert.Equal(new DateTime(2026, 7, 1), repository.Options.PeriodStart);
        Assert.Equal(new DateTime(2026, 7, 31), repository.Options.PeriodEnd);
        Assert.Equal("hours-admin", repository.Actor);
    }

    [Fact]
    public void LayoutChoicesExplainTheActualContractAndSalariedHeaders()
    {
        var page = Render<HoursPage>();
        Assert.Contains("Salaried (office hours)", page.Markup);
        Assert.Contains("Salaried 0.5 (shift)", page.Markup);
        page.Find("#hours-layout").Change("Contract");
        Assert.Contains("Norm, OT1, Sun15, SunOT, PPH1, PPH2", page.Markup);
        page.Find("#hours-layout").Change("SalariedShift");
        Assert.DoesNotContain("Norm, OT1", page.Markup);
        Assert.Contains("OT1, Sun15, SunOT, PPH1, PPH2", page.Markup);
    }

    [Fact]
    public async Task FileSelectionOnlyReadsMetadataAndRequiresExplicitSettings()
    {
        var page = Render<HoursPage>();
        var file = new BrowserFile();
        await page.InvokeAsync(() => page.FindComponent<InputFile>().Instance.OnChange.InvokeAsync(new InputFileChangeEventArgs([file])));
        Assert.Equal(0, file.Reads);
        Assert.Equal(0, repository.StageCalls);
        Assert.True(page.Find("#validate-hours").HasAttribute("disabled"));
        SetOptions(page);
        Assert.False(page.Find("#validate-hours").HasAttribute("disabled"));
        Assert.Equal(0, file.Reads);
    }

    [Fact]
    public void InvalidPeriodAndLayoutColumnsDoNotReachStaging()
    {
        var page = Render<HoursPage>();
        SetOptions(page);
        page.Find("#hours-period-end").Change("2026-06-30");
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(HoursImportServiceTests.Csv, "hours.csv"));
        page.Find("#validate-hours").Click();
        page.WaitForAssertion(() => Assert.Contains("cannot precede", page.Markup));
        Assert.Equal(0, repository.StageCalls);
        page.Find("#hours-period-end").Change("2026-07-31");
        page.Find("#hours-layout").Change("Salaried");
        page.Find("#validate-hours").Click();
        page.WaitForAssertion(() => Assert.Contains("Missing columns", page.Markup));
        Assert.Equal(0, repository.StageCalls);
    }

    [Fact]
    public async Task BrowserReadFailureCanRecoverWithANewSelection()
    {
        var page = Render<HoursPage>();
        SetOptions(page);
        await page.InvokeAsync(() => page.FindComponent<InputFile>().Instance.OnChange.InvokeAsync(new InputFileChangeEventArgs([new BrowserFile(true)])));
        page.Find("#validate-hours").Click();
        page.WaitForAssertion(() => Assert.Contains("HR-FILE-READ", page.Markup));
        Assert.Equal(0, repository.StageCalls);
        Assert.True(page.Find("#validate-hours").HasAttribute("disabled"));
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(HoursImportServiceTests.Csv, "retry.csv"));
        page.Find("#validate-hours").Click();
        page.WaitForAssertion(() => Assert.Equal(1, repository.StageCalls));
    }

    [Fact]
    public void FailedRecentImportsPauseSelectionUntilRefreshSucceeds()
    {
        repository.RecentFailure = new InvalidOperationException("Private SQL configuration");
        var page = Render<HoursPage>();
        Assert.True(page.Find("#hours-file").HasAttribute("disabled"));
        Assert.DoesNotContain("Private SQL configuration", page.Markup);
        repository.RecentFailure = null;
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Refresh").Click();
        page.WaitForAssertion(() => Assert.False(page.Find("#hours-file").HasAttribute("disabled")));
    }

    [Fact]
    public void ReviewShowsSourceConversionAndAnEmployeeProfileLink()
    {
        var page = Render<BatchPage>(parameters => parameters.Add(value => value.BatchId, 71));
        Assert.Contains("138.02", page.Markup);
        Assert.Contains("8282", page.Markup);
        Assert.NotNull(page.Find("a[href='employees/101']"));
        page.Find("#publish-hours").Click();
        page.WaitForAssertion(() => Assert.Contains("Hours published", page.Markup));
        Assert.Equal(1, repository.PublishCalls);
        Assert.Empty(page.FindAll("#publish-hours"));
    }

    [Fact]
    public void MissingEmployeesMustBeRecheckedBeforePublishBecomesAvailable()
    {
        repository.HasIssue = true;
        repository.Status = "Review";
        var page = Render<BatchPage>(parameters => parameters.Add(value => value.BatchId, 71));
        Assert.Empty(page.FindAll("#publish-hours"));
        Assert.Empty(page.FindAll("a[href='employees/101']"));
        page.Find("#recheck-hours").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#publish-hours")));
        Assert.Equal(1, repository.RecheckCalls);
    }

    [Fact]
    public void DeletionRequiresConfirmationAndRestorationIsExplicit()
    {
        repository.Status = "Published";
        var page = Render<BatchPage>(parameters => parameters.Add(value => value.BatchId, 71));
        page.Find("#delete-hours").Click();
        Assert.Equal(0, repository.DeletionCalls);
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();
        Assert.Equal(0, repository.DeletionCalls);
        page.Find("#delete-hours").Click();
        page.Find("#confirm-hours-removal").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#restore-hours")));
        Assert.Equal("hours-admin", repository.Actor);
        page.Find("#restore-hours").Click();
        page.Find("#confirm-hours-removal").Click();
        page.WaitForAssertion(() => Assert.Equal("Published", repository.Status));
        Assert.Equal(2, repository.DeletionCalls);
    }

    [Theory]
    [InlineData("publish")]
    [InlineData("recheck")]
    [InlineData("delete")]
    public void MutationsRecheckAdministratorAccessAtTheEvent(string operation)
    {
        var page = Render<BatchPage>(parameters => parameters.Add(value => value.BatchId, 71));
        if (operation == "delete")
        {
            page.Find("#delete-hours").Click();
        }

        authentication.Role = "HRReader";
        page.Find(operation switch
        {
            "publish" => "#publish-hours",
            "recheck" => "#recheck-hours",
            _ => "#confirm-hours-removal"
        }).Click();
        page.WaitForAssertion(() => Assert.Contains("HR-REQUEST", page.Markup));
        Assert.Equal(0, repository.PublishCalls + repository.RecheckCalls + repository.DeletionCalls);
    }

    [Fact]
    public void ProfileHoursUseTheSelectedEngagementAndHistoryRange()
    {
        repository.EmployeeRows = [new EmployeeHoursRow
        {
            EmploymentId = 101,
            PeriodStart = new(2026, 7, 1),
            PeriodEnd = new(2026, 7, 31),
            CategoryName = "Normal Hours",
            SourceQuantity = 138.02m,
            MinutesQuantity = 8282m,
            HoursFormat = "HoursMinutes",
            FileName = "synthetic-hours.csv"
        }];
        Services.GetRequiredService<NavigationManager>().NavigateTo("employees/101?tab=hours");
        var page = Render<HrDashboard.Components.Pages.Employees.Overview>(parameters => parameters.Add(value => value.EmploymentId, 101));
        Assert.Equal(101, repository.LastEmploymentId);
        Assert.Equal(ClassLibrary.Reporting.FinancialYear.Start(DateTime.Today), repository.LastFromDate);
        Assert.Contains("138.02", page.Find("#employee-hours").TextContent);
        Assert.Contains("8282", page.Find("#employee-hours").TextContent);
        page.Find("#all-history").Change(true);
        Assert.Null(repository.LastFromDate);
    }

    [Fact]
    public void DocumentSelectorRoutesHoursToItsOwnPipeline()
    {
        var employees = new HrAccessTests.FixtureImportRepository();
        Services.AddSingleton<IEmployeeImportRepository>(employees);
        Services.AddSingleton<EmployeeCsvReader>();
        Services.AddSingleton<EmployeeImportService>();
        var page = Render<HrDashboard.Components.Pages.Imports.Employees>();
        page.Find("#document-type").Change("Hours");
        Assert.EndsWith("imports/hours", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal(0, employees.StageCalls);
    }

    [Fact]
    public void UploadRechecksAdministratorAccessBeforeReadingTheSelectedStream()
    {
        var page = Render<HoursPage>();
        SetOptions(page);
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(HoursImportServiceTests.Csv, "hours.csv"));
        authentication.Role = "HRReader";
        page.Find("#validate-hours").Click();
        page.WaitForAssertion(() => Assert.Contains("HR-REQUEST", page.Markup));
        Assert.Equal(0, repository.StageCalls);
    }

    [Theory]
    [InlineData("HRReader", true)]
    [InlineData("OrdinaryUser", false)]
    public void EmployeeHoursRecheckReadAccess(string role, bool canRead)
    {
        authentication.Role = role;
        var page = Render<EmployeeHours>(parameters => parameters.Add(value => value.EmploymentId, 101));
        Assert.Equal(canRead ? 101L : null, repository.LastEmploymentId);
        if (!canRead)
        {
            Assert.Contains("HR reader access is required", page.Markup);
        }
    }

    private static void SetOptions(IRenderedComponent<HoursPage> page, string layout = "Clocking", string format = "HoursMinutes")
    {
        page.Find("#hours-layout").Change(layout);
        page.Find("#hours-format").Change(format);
        page.Find("#hours-period-start").Change("2026-07-01");
        page.Find("#hours-period-end").Change("2026-07-31");
    }

    private sealed class MutableAuthentication : AuthenticationStateProvider
    {
        public string Role { get; set; } = "HRAdmin";
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, "hours-admin"), new Claim(ClaimTypes.Role, Role)], "Test"))));
    }

    private sealed class BrowserFile(bool fail = false) : IBrowserFile
    {
        public int Reads { get; private set; }
        public string Name => "metadata.csv";
        public DateTimeOffset LastModified => DateTimeOffset.UtcNow;
        public long Size => Encoding.UTF8.GetByteCount(HoursImportServiceTests.Csv);
        public string ContentType => "text/csv";
        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
        {
            Reads++;
            return fail ? throw new JSException("Disconnected browser stream")
                : new MemoryStream(Encoding.UTF8.GetBytes(HoursImportServiceTests.Csv));
        }
    }
}
