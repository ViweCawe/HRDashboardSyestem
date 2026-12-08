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
        Services.AddSingleton<IVisualReportRepository, VisualTestRepository>();
        Services.AddSingleton<IEmployeeRepository, HrAccessTests.FixtureEmployeeRepository>();
        Services.AddSingleton<IHoursRepository, HoursTestRepository>();
        Services.AddSingleton<LeaveCsvReader>();
        Services.AddSingleton<LeaveImportService>();
        Services.AddSingleton<AuthenticationStateProvider>(authentication);
    }

    [Fact]
    public void WorkforceRendersPieLineAndGroupedBarChartsFromReportedValues()
    {
        var page = Render<WorkforceAnalytics>(parameters => parameters.Add(value => value.ReportingDate, new DateTime(2026, 9, 30)));
        Assert.Equal(2, page.FindComponents<CategoryDistributionChart>().Count);
        Assert.All(page.FindComponents<CategoryDistributionChart>(), chart =>
        {
            Assert.True(chart.Instance.Pie);
            Assert.Equal(90m, Assert.Single(chart.Instance.Values).Value);
            Assert.Single(chart.FindAll("path"));
        });
        Assert.Equal(3, page.FindComponents<CategoryComparisonChart>().Count);
        var department = page.FindComponents<CategoryComparisonChart>().Single(chart => chart.Instance.Title == "Departments");
        var comparison = Assert.Single(department.Instance.Values);
        Assert.Equal(90m, comparison.Selected);
        Assert.Equal(79m, comparison.Comparison);
        var trend = page.FindComponent<MonthlyLineChart>().Instance;
        Assert.Equal(2, trend.Series.Count);
        Assert.Equal(3, trend.Series[0].Points.Count);
        Assert.All(trend.Series[0].Points, point => Assert.Equal(87m, point.Value));
        Assert.All(trend.Series[1].Points, point => Assert.Equal(80m, point.Value));
    }

    [Fact]
    public void WorkforceFiltersReachBothPeriodComparisonsAndMonthlyTrend()
    {
        var data = (HrAccessTests.FixtureEmployeeRepository)Services.GetRequiredService<IEmployeeRepository>();
        var page = Render<WorkforceAnalytics>(parameters => parameters.Add(value => value.ReportingDate, new DateTime(2026, 9, 30)));
        page.Find("#filter-Department").Change("5");
        page.Find("#employee-search").Change("EX002");
        page.FindAll("button").Single(button => button.TextContent == "Apply filters").Click();
        Assert.Equal(5, data.LastTrendQuery!.DepartmentId);
        Assert.Equal("EX002", data.LastTrendQuery.Search);
        Assert.Equal(data.LastWorkforceQuery, data.LastTrendQuery);
        Assert.Equal(new DateTime(2026, 7, 1), data.LastTrendFrom);
        page.Find("#workforce-pie-period").Change("comparison");
        Assert.All(page.FindComponents<CategoryDistributionChart>(), chart =>
            Assert.Equal(79m, Assert.Single(chart.Instance.Values).Value));
    }

    [Fact]
    public void WorkforceMissingSnapshotsDoNotBecomeZeroOrDrawPieSegments()
    {
        var data = (HrAccessTests.FixtureEmployeeRepository)Services.GetRequiredService<IEmployeeRepository>();
        data.HasMonthlySnapshots = false;
        var page = Render<WorkforceAnalytics>();
        Assert.All(page.FindComponent<MonthlyLineChart>().Instance.Series,
            series => Assert.All(series.Points, point => Assert.Null(point.Value)));
        Assert.Empty(page.FindAll(".hr-donut path, .hr-bar-chart rect"));
        Assert.Contains("Unavailable", page.Markup);
    }

    [Fact]
    public void PieSegmentsShowSharesAndHandleACompleteCircle()
    {
        var page = Render<CategoryDistributionChart>(parameters => parameters
            .Add(value => value.Pie, true)
            .Add(value => value.Values, new CategoryDistributionValue[] { new("Permanent", 3), new("Seasonal", 1) }));
        Assert.Equal(2, page.FindAll("path").Count);
        Assert.Contains("75%", page.Markup);
        Assert.Contains("25%", page.Markup);
        page.Render(parameters => parameters.Add(value => value.Values, new CategoryDistributionValue[] { new("Permanent", 4) }));
        Assert.Contains("A 85 85 0 1 1 100 185", page.Find("path").GetAttribute("d"));
        Assert.Contains("100%", page.Markup);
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
        Assert.Equal(5, page.FindComponents<MonthlyLineChart>().Count);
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

    [Fact]
    public void LeaveOverviewPivotsEmployeesAndUsesFullPopulationTotals()
    {
        var page = Render<LeaveOverview>();
        var table = page.Find("#leave-overview-grid table");
        Assert.Equal(new[] { "Employee Code", "Display Name", "ANN_15", "STUDY" },
            table.QuerySelectorAll("thead th").Select(cell => cell.TextContent.Trim()));
        Assert.Single(table.QuerySelectorAll("tbody tr"));
        Assert.Contains("0.5", table.QuerySelector("tbody")!.TextContent);
        Assert.Contains("10", table.QuerySelector("tfoot")!.TextContent);
        Assert.Contains("65", table.QuerySelector("tfoot")!.TextContent);
        Assert.Contains("80 engagements", page.Markup);
        Assert.Single(page.FindAll("a[href='employees/101?tab=leave']"));
        Assert.Equal(2, page.FindComponents<LeaveDistributionChart>().Count);
    }

    [Fact]
    public void LeaveOverviewFiltersDatesDepartmentAndCostCentreBeforePaging()
    {
        var page = Render<LeaveOverview>();
        page.FindAll("button").Single(button => button.TextContent == "Next").Click();
        Assert.Equal(50, repository.LastOverviewQuery!.Offset);
        page.Find("#leave-overview-from").Change("2026-07-01");
        page.Find("#leave-overview-to").Change("2026-08-31");
        page.Find("#leave-overview-department").Change("5");
        page.Find("#leave-overview-cost-centre").Change("4");
        page.Find("#leave-overview-search").Change("EX002");
        page.Find("#apply-leave-overview").Click();
        Assert.Equal(new DateTime(2026, 7, 1), repository.LastOverviewQuery!.FromDate);
        Assert.Equal(new DateTime(2026, 8, 31), repository.LastOverviewQuery.ToDate);
        Assert.Equal(5, repository.LastOverviewQuery.DepartmentId);
        Assert.Equal(4, repository.LastOverviewQuery.CostCentreId);
        Assert.Equal("EX002", repository.LastOverviewQuery.Search);
        Assert.Equal(0, repository.LastOverviewQuery.Offset);
    }

    [Fact]
    public void LeaveGridDistinguishesMissingTypeFromAnExplicitZero()
    {
        repository.OverviewReport.Cells[0].DaysTaken = 0;
        var page = Render<LeaveOverview>();
        var cells = page.FindAll("#leave-overview-grid tbody td");
        Assert.Contains(cells, cell => cell.TextContent.Trim() == "0");
        Assert.Contains(cells, cell => cell.TextContent.Trim() == "—");
    }

    [Fact]
    public void LeaveOverviewHasNoRequestCaptureOrApprovalControls()
    {
        var page = Render<HrDashboard.Components.Pages.Leave.Index>();
        Assert.Single(page.FindComponents<LeaveOverview>());
        Assert.Empty(page.FindComponents<LeaveBalanceHistory>());
        Assert.Empty(page.FindAll("a[href='leave/new']"));
        Assert.DoesNotContain("Approve", page.Markup);
        Assert.DoesNotContain("Requests", page.Markup);
    }
    [Fact]
    public void IndividualLeaveUsesTheSameGridWithOptionalSourceHistory()
    {
        var page = Render<EmployeeLeave>(parameters => parameters.Add(value => value.EmploymentId, 101));
        Assert.Equal(101, repository.LastOverviewQuery!.EmploymentId);
        Assert.Empty(page.FindComponents<LeaveBalanceHistory>());
        page.FindAll("button").Single(button => button.TextContent.Trim() == "Show detailed source balance history").Click();
        Assert.Single(page.FindComponents<LeaveBalanceHistory>());
    }

    [Fact]
    public void OrganizationHoursShowOnePersonAndLoadTheBreakdownOnlyWhenExpanded()
    {
        var fixture = (HoursTestRepository)Services.GetRequiredService<IHoursRepository>();
        var page = Render<HrDashboard.Components.Pages.Hours.Index>();
        Assert.Contains("80", page.Markup);
        Assert.Contains("900", page.Markup);
        Assert.Single(page.FindAll("#organization-hours > .hr-table-wrap > table > tbody > tr"));
        Assert.Contains("EX002, EX099", page.Markup);
        Assert.Equal(0, fixture.BreakdownCalls);
        page.Find(".hr-employee-expand").Click();
        Assert.Equal(1, fixture.LastPersonId);
        Assert.Single(page.FindAll("a[href='employees/101?tab=hours']"));
        Assert.Contains("138.02", page.Markup);
        Assert.Contains("138.0333", page.Markup);
        page.FindAll("button").Single(button => button.TextContent == "Next breakdown").Click();
        Assert.Equal(50, fixture.LastBreakdownQuery!.Offset);
        page.FindAll("button").Single(button => button.TextContent == "Next").Click();
        Assert.Equal(50, fixture.LastOverviewQuery!.Offset);
        Assert.Empty(page.FindComponents<EmployeeHoursBreakdown>());
        Assert.Contains("80 matching employees", page.Markup);
    }

    [Fact]
    public void OrganizationHoursFiltersReachTheRepositoryAndResetPaging()
    {
        var fixture = (HoursTestRepository)Services.GetRequiredService<IHoursRepository>();
        var page = Render<HrDashboard.Components.Pages.Hours.Index>();
        page.FindAll("button").Single(button => button.TextContent == "Next").Click();
        page.Find("#hours-overview-from").Change("2026-07-01");
        page.Find("#hours-overview-to").Change("2026-07-31");
        page.Find("#hours-overview-department").Change("5");
        page.Find("#hours-overview-cost-centre").Change("4");
        page.Find("#hours-overview-category").Change("1");
        page.Find("#hours-overview-layout").Change("Contract");
        page.Find("#hours-overview-search").Change("EX002");
        page.Find("#apply-hours-overview").Click();
        Assert.Equal(5, fixture.LastOverviewQuery!.DepartmentId);
        Assert.Equal(4, fixture.LastOverviewQuery.CostCentreId);
        Assert.Equal(1, fixture.LastOverviewQuery.CategoryId);
        Assert.Equal("Contract", fixture.LastOverviewQuery.Layout);
        Assert.Equal("EX002", fixture.LastOverviewQuery.Search);
        Assert.Equal(0, fixture.LastOverviewQuery.Offset);
        Assert.Equal(new DateTime(2026, 7, 31), fixture.LastOverviewQuery.ToDate);
    }

    [Fact]
    public void OrganizationHoursMissingNormalHoursRemainUnavailable()
    {
        var fixture = (HoursTestRepository)Services.GetRequiredService<IHoursRepository>();
        fixture.OrganizationReport.Summary.NormalHours = null;
        var page = Render<HrDashboard.Components.Pages.Hours.Index>();
        Assert.Contains("Unavailable", page.Markup);
    }

    [Fact]
    public void InvalidReadRangesClearStaleReportsAndDoNotQueryAgain()
    {
        var page = Render<LeaveOverview>();
        var previous = repository.LastOverviewQuery;
        page.Find("#leave-overview-to").Change("1900-01-01");
        page.Find("#apply-leave-overview").Click();
        Assert.Contains("valid leave period", page.Markup);
        Assert.Empty(page.FindAll("#leave-overview-grid"));
        Assert.Same(previous, repository.LastOverviewQuery);
    }

    [Fact]
    public void ReadAccessIsRecheckedOnOverviewRefresh()
    {
        var page = Render<LeaveOverview>();
        var previous = repository.LastOverviewQuery;
        authentication.Role = "OrdinaryUser";
        page.Find("#apply-leave-overview").Click();
        Assert.Contains("HR access is required", page.Markup);
        Assert.Same(previous, repository.LastOverviewQuery);
        Assert.Empty(page.FindAll("#leave-overview-grid"));
    }

    [Fact]
    public void HoursNavigationHighlightsTheOrganizationPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("hours");
        var page = Render<NavMenu>();
        Assert.Contains("active", page.Find("a[href='hours']").ClassList);
    }

    [Fact]
    public void VisualReportsUseDepartmentValuesAndKeepDaysAndHoursSeparate()
    {
        var page = Render<HrDashboard.Components.Pages.Reports.Index>();
        var pies = page.FindComponents<CategoryDistributionChart>();
        Assert.Equal(2, pies.Count);
        Assert.All(pies, pie => Assert.True(pie.Instance.Pie));
        Assert.Equal(9m, pies[0].Instance.Values.Sum(value => value.Value));
        Assert.Equal(100m, pies[1].Instance.Values.Sum(value => value.Value));
        var bars = page.FindComponents<CategoryComparisonChart>();
        Assert.Equal(2, bars.Count);
        Assert.False(bars[0].Instance.ShowComparison);
        Assert.Equal("days", bars[0].Instance.Unit);
        Assert.Equal("hours", bars[1].Instance.Unit);
        Assert.Equal(4m, bars[1].Instance.Values[0].Comparison);
        var trends = page.FindComponents<MonthlyLineChart>();
        Assert.Equal(3, trends.Count);
        Assert.Equal(new[] { "Operations", "Retail" }, trends[0].Instance.Series.Select(series => series.Label));
        Assert.Null(trends[0].Instance.Series[0].Points[1].Value);
        Assert.Equal(0m, trends[0].Instance.Series[1].Points[1].Value);
        Assert.DoesNotContain("Pending", page.Markup);
    }

    [Fact]
    public void VisualReportFiltersUseTheSameQueryForAllCharts()
    {
        var data = (VisualTestRepository)Services.GetRequiredService<IVisualReportRepository>();
        var page = Render<HrDashboard.Components.Pages.Reports.Index>();
        page.Find("#visual-from").Change("2026-07-01");
        page.Find("#visual-to").Change("2026-09-30");
        page.Find("#visual-department").Change("5");
        page.Find("#visual-cost-centre").Change("4");
        page.Find("#visual-leave-code").Change("SICK_30");
        Assert.Equal(1, data.Calls);
        page.Find("#apply-visual-report").Click();
        Assert.Equal(new VisualReportQuery(new(2026, 7, 1), new(2026, 9, 30), 5, 4, "SICK_30"), data.LastQuery);
        page.Find("#visual-from").Change("2027-01-01");
        page.Find("#apply-visual-report").Click();
        Assert.Equal(2, data.Calls);
        Assert.Contains("Choose a valid reporting range", page.Markup);
        Assert.Empty(page.FindComponents<MonthlyLineChart>());
    }

    [Fact]
    public void VisualReportsAndHoursBreakdownsRecheckReadAccessBeforeLoading()
    {
        var reports = (VisualTestRepository)Services.GetRequiredService<IVisualReportRepository>();
        var page = Render<HrDashboard.Components.Pages.Reports.Index>();
        authentication.Role = "OrdinaryUser";
        page.Find("#apply-visual-report").Click();
        Assert.Equal(1, reports.Calls);
        Assert.Contains("HR access is required", page.Markup);
        Assert.Empty(page.FindComponents<CategoryDistributionChart>());
        var hours = (HoursTestRepository)Services.GetRequiredService<IHoursRepository>();
        var breakdown = Render<EmployeeHoursBreakdown>(parameters => parameters
            .Add(value => value.PersonId, 1)
            .Add(value => value.Query, new HoursOverviewQuery(new(2026, 7, 1), new(2026, 7, 31))));
        Assert.Equal(0, hours.BreakdownCalls);
        Assert.Contains("HR access is required", breakdown.Markup);
    }

    [Fact]
    public void HoursExpansionUsesAppliedFiltersAndCanBeCollapsed()
    {
        var data = (HoursTestRepository)Services.GetRequiredService<IHoursRepository>();
        var page = Render<HrDashboard.Components.Pages.Hours.Index>();
        page.Find("#hours-overview-department").Change("5");
        page.Find("#apply-hours-overview").Click();
        page.Find("#hours-overview-department").Change("4");
        page.Find(".hr-employee-expand").Click();
        Assert.Equal(5, data.LastBreakdownQuery!.DepartmentId);
        Assert.Equal("true", page.Find(".hr-employee-expand").GetAttribute("aria-expanded"));
        page.Find(".hr-employee-expand").Click();
        Assert.Empty(page.FindComponents<EmployeeHoursBreakdown>());
    }

    [Fact]
    public void EmptyVisualReportDoesNotCreateFakeDepartmentSlicesOrTrendPoints()
    {
        var data = (VisualTestRepository)Services.GetRequiredService<IVisualReportRepository>();
        data.Empty = true;
        var page = Render<HrDashboard.Components.Pages.Reports.Index>();
        Assert.Contains("Unavailable", page.Markup);
        Assert.Empty(page.FindAll(".hr-donut path"));
        Assert.All(page.FindComponents<MonthlyLineChart>(), chart => Assert.Empty(chart.Instance.Series));
    }

    [Fact]
    public void VisualReportingNavigationIsHighlighted()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("reports");
        var page = Render<NavMenu>();
        Assert.Contains("active", page.Find("a[href='reports']").ClassList);
    }

    private sealed class MutableAuthentication : AuthenticationStateProvider
    {
        public string Role { get; set; } = "HRAdmin";

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "leave-admin"), new Claim(ClaimTypes.Role, Role)], "Test"))));
    }
}
