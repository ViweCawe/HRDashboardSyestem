using System.Security.Claims;
using Bunit;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.HoursAndLeave.Models;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Services;
using ClassLibrary.PeoplAndEmployment.Data;
using ClassLibrary.Reporting;
using HrDashboard.Components.Layout;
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
using ImportPage = HrDashboard.Components.Pages.Imports.Leave;
using BatchPage = HrDashboard.Components.Pages.Imports.LeaveBatch;
using CapturePage = HrDashboard.Components.Pages.Leave.New;
using EmployeePage = HrDashboard.Components.Pages.Employees.Overview;

namespace HrDashboard.Tests;

public sealed class LeaveInteractionTests : BunitContext
{
    private readonly LeaveTestRepository repository = new();
    private readonly MutableAuthentication authentication = new();
    public LeaveInteractionTests()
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
        Services.AddSingleton<ILeaveRepository>(repository);
        Services.AddSingleton<ILeaveImportRepository>(repository);
        Services.AddSingleton<IDashboardRepository>(repository);
        Services.AddSingleton<IEmployeeRepository, HrAccessTests.FixtureEmployeeRepository>();
        Services.AddSingleton<IHoursRepository, HoursTestRepository>();
        Services.AddSingleton<LeaveCsvReader>();
        Services.AddSingleton<LeaveImportService>();
        Services.AddSingleton<AuthenticationStateProvider>(authentication);
    }

    [Fact]
    public void LeaveUploadUsesDaysAndPeriodWithExplicitValidation()
    {
        var page = Render<ImportPage>();
        page.Find("#leave-period-start").Change("2026-07-01");
        page.Find("#leave-period-end").Change("2026-07-31");
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(LeaveCsvReaderTests.Csv, "leave.csv"));
        Assert.Equal(0, repository.StageCalls);
        page.Find("#validate-leave").Click();
        page.WaitForAssertion(() => Assert.EndsWith("imports/leave/81", Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Equal("Days", repository.ImportOptions!.UnitCode);
        Assert.Equal("Period", repository.ImportOptions.TakenBasis);
        Assert.Equal("leave-admin", repository.Actor);
    }

    [Fact]
    public void InvalidOrUnavailableFilesNeverReachStaging()
    {
        var page = Render<ImportPage>();
        Assert.True(page.Find("#validate-leave").HasAttribute("disabled"));
        page.Find("#leave-period-start").Change("2026-07-01");
        page.Find("#leave-period-end").Change("2026-07-31");
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("EmployeeCode\nEX002", "invalid.csv"));
        page.Find("#validate-leave").Click();
        page.WaitForAssertion(() => Assert.Contains("Missing leave columns", page.Markup));
        Assert.Equal(0, repository.StageCalls);
    }

    [Fact]
    public void ReviewRequiresLinksAndShowsTheEmployeeLeaveLink()
    {
        repository.HasIssue = true;
        var page = Render<BatchPage>(parameters => parameters.Add(value => value.BatchId, 81));
        Assert.Empty(page.FindAll("#publish-leave"));
        page.Find("#recheck-leave").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#publish-leave")));
        Assert.Single(page.FindAll("a[href='employees/101?tab=leave']"));
        page.Find("#publish-leave").Click();
        page.WaitForAssertion(() => Assert.Contains("Leave published", page.Markup));
        Assert.Equal(1, repository.PublishCalls);
    }

    [Fact]
    public void LeaveImportDeletionIsConfirmedAndRestorable()
    {
        repository.BatchStatus = "Published";
        var page = Render<BatchPage>(parameters => parameters.Add(value => value.BatchId, 81));
        page.Find("#delete-leave").Click();
        Assert.Equal(0, repository.DeletionCalls);
        page.Find("#confirm-leave-removal").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll("#restore-leave")));
        Assert.Equal("leave-admin", repository.Actor);
        page.Find("#restore-leave").Click();
        page.Find("#confirm-leave-removal").Click();
        page.WaitForAssertion(() => Assert.Equal("Published", repository.BatchStatus));
    }

    [Fact]
    public void HrCapturesActualPartialDaysForTheSelectedEngagement()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("leave/new?employee=101");
        var page = Render<CapturePage>();
        page.Find("#request-type").Change("EX_ANNUAL");
        page.Find(".leave-date").Change("2026-07-31");
        page.Find(".leave-days").Change("0.5");
        page.Find("#add-leave-date").Click();
        page.FindAll(".leave-date")[1].Change("2026-08-03");
        page.FindAll(".leave-days")[1].Change("1");
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.NotNull(repository.Draft));
        Assert.Equal(101, repository.Draft!.EmploymentId);
        Assert.Equal(1.5m, repository.Draft.Dates.Sum(day => day.Days));
        Assert.Equal("leave-admin", repository.Actor);
        Assert.EndsWith("leave?employee=101", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void MissingDateAllocationsCannotCreateRequests()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("leave/new?employee=101");
        var page = Render<CapturePage>();
        page.Find("#request-type").Change("EX_ANNUAL");
        page.Find("form").Submit();
        Assert.Null(repository.Draft);
        Assert.Contains("every allocation", page.Markup);
    }

    [Fact]
    public void InvalidNumericInputCannotSubmitAnEarlierValidDayAmount()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("leave/new?employee=101");
        var page = Render<CapturePage>();
        page.Find("#request-type").Change("EX_ANNUAL");
        page.Find(".leave-date").Change("2026-07-31");
        page.Find(".leave-days").Change("0.5");
        page.Find(".leave-days").Change("invalid");
        page.Find("form").Submit();
        Assert.Null(repository.Draft);
        Assert.NotEmpty(page.FindAll(".validation-errors"));
    }

    [Fact]
    public void ApprovingLeaveRequiresConfirmationAndRecordsTheActor()
    {
        AddPendingRequest();
        var page = Render<LeaveRequests>(parameters => parameters.Add(value => value.EmploymentId, 101));
        page.FindAll("button").Single(button => button.TextContent == "Approve").Click();
        Assert.Equal(0, repository.DecisionCalls);
        page.Find("#confirm-leave-status").Click();
        page.WaitForAssertion(() => Assert.Equal("Approved", repository.Requests[0].Status));
        Assert.Equal("leave-admin", repository.Actor);
        Assert.Contains("Leave decision saved", page.Markup);
    }

    [Fact]
    public void DecisionRechecksAuthorizationAfterThePageWasOpened()
    {
        AddPendingRequest();
        var page = Render<LeaveRequests>();
        page.FindAll("button").Single(button => button.TextContent == "Approve").Click();
        authentication.Role = "HRReader";
        page.Find("#confirm-leave-status").Click();
        page.WaitForAssertion(() => Assert.Contains("administrator access", page.Markup));
        Assert.Equal(0, repository.DecisionCalls);
    }

    [Fact]
    public void ReaderSeesHistoryAndBalancesWithoutDecisionControls()
    {
        authentication.Role = "HRReader";
        AddPendingRequest();
        var page = Render<LeaveRequests>();
        Assert.DoesNotContain(page.FindAll("button"), button => button.TextContent == "Approve");
        Assert.Empty(page.FindAll("a[href='leave/new']"));
        page.FindAll("button").Single(button => button.TextContent == "Details / history").Click();
        page.WaitForAssertion(() => Assert.Contains("0.5 days", page.Markup));
        Assert.Contains("synthetic-admin", page.Markup);
    }

    [Fact]
    public void EmployeeTabsRenderOnlyTheSelectedFeature()
    {
        var page = Render<EmployeePage>(parameters => parameters.Add(value => value.EmploymentId, 101));
        Assert.Single(page.FindAll("#history"));
        Assert.Empty(page.FindComponents<EmployeeHours>());
        Assert.Empty(page.FindComponents<EmployeeLeave>());
        Services.GetRequiredService<NavigationManager>().NavigateTo("employees/101?tab=leave");
        Assert.Single(page.FindComponents<EmployeeLeave>());
        Assert.Empty(page.FindAll("#history"));
        Services.GetRequiredService<NavigationManager>().NavigateTo("employees/101?tab=hours");
        Assert.Single(page.FindComponents<EmployeeHours>());
        Assert.Empty(page.FindComponents<EmployeeLeave>());
    }

    [Fact]
    public void DashboardReadsActualRepositoryValuesAndCanChangeThePeriod()
    {
        var page = Render<DashboardContent>();
        Assert.Equal(6, page.FindComponents<MonthlyLineChart>().Count);
        Assert.Contains("87", page.Markup);
        Assert.Contains("25%", page.Markup);
        Assert.Contains("Sage reported days taken", page.Markup);
        Assert.Contains("Unavailable", page.Markup);
        page.Find("#dashboard-from").Change("2026-07-01");
        page.Find("#dashboard-to").Change("2026-09-30");
        page.Find("#dashboard-leave-type").Change("EX_ANNUAL");
        page.Find("#apply-dashboard").Click();
        Assert.Equal(new DateTime(2026, 7, 1), repository.ReportFrom);
        Assert.Equal(new DateTime(2026, 9, 30), repository.ReportTo);
        Assert.Equal("EX_ANNUAL", repository.ReportType);
    }

    [Fact]
    public void ChartHasLabelsLegendTooltipsAndGapsForMissingData()
    {
        var page = Render<MonthlyLineChart>(parameters => parameters.Add(value => value.Title, "Working hours").Add(value => value.Unit, "hours").Add(value => value.Series, new MonthlyChartSeries[] { new("Normal hours", [new(new(2026, 7, 1), 10), new(new(2026, 8, 1), null), new(new(2026, 9, 1), 20)]) }));
        Assert.Equal(2, page.FindAll("polyline").Count);
        Assert.Equal(2, page.FindAll("circle[tabindex='0'] title").Count);
        Assert.Contains("Jul 2026: 10 hours", page.Markup);
        Assert.Contains("Unavailable", page.Markup);
        Assert.Contains("Normal hours (hours)", page.Markup);
    }

    [Fact]
    public void MainNavigationRoutesAndHighlightsTheCurrentSection()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("leave/new");
        var page = Render<NavMenu>();
        Assert.Single(page.FindAll("a[href='dashboard']"));
        Assert.Single(page.FindAll("a[href='employees']"));
        Assert.Contains("active", page.Find("a[href='leave']").ClassList);
        navigation.NavigateTo("employees/101?tab=leave");
        page.WaitForAssertion(() => Assert.Contains("active", page.Find("a[href='employees']").ClassList));
    }

    private void AddPendingRequest() => repository.Requests.Add(new() { LeaveRequestId = 901, EmploymentId = 101, EmployeeCode = "EX002", DisplayName = "Alex Example", LeaveTypeCode = "EX_ANNUAL", Status = "Pending", StartDate = new(2026, 7, 15), EndDate = new(2026, 7, 15), Days = 0.5m, Version = BitConverter.GetBytes(1L) });
    private sealed class MutableAuthentication : AuthenticationStateProvider
    {
        public string Role { get; set; } = "HRAdmin";

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "leave-admin"), new Claim(ClaimTypes.Role, Role)], "Test"))));
    }
}
