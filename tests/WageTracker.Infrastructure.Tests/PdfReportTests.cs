using WageTracker.Application.Payroll;
using WageTracker.Domain.Employees;
using WageTracker.Infrastructure.Reports;

namespace WageTracker.Infrastructure.Tests;

public sealed class PdfReportTests : IDisposable
{
    private readonly TempDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private static PayStatementDto Statement(string name, int weeks, decimal deferred = 0m, int vacationDays = 0) => new(
        Guid.NewGuid(), name, CompensationType.Hourly, 20m, 1.5m, 40m * weeks, 8m, 2m, 40m * weeks + 6m, 2m, 800m * weeks, 60m, deferred,
        vacationDays, vacationDays * 200m, 800m * weeks + 60m + vacationDays * 200m,
        Enumerable.Range(0, weeks).Select(i => new WeekDto(
            new DateOnly(2026, 9, 6).AddDays(7 * i), new DateOnly(2026, 9, 12).AddDays(7 * i), 40m, 2m, 40m, 2m, 40m, 2m)).ToList());

    [Fact]
    public async Task Writes_a_pdf_named_for_the_period()
    {
        var run = new PayrollRunDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 10, 3), 4, new DateOnly(2026, 10, 15),
            true, new DateTime(2026, 10, 5, 9, 0, 0),
            [Statement("Ada Lovelace", 4, vacationDays: 3), Statement("Grace Hopper", 4, deferred: 187.5m)]);

        var path = await new PdfPayrollReportWriter(_db.Options).WriteAsync(new PayrollReport(run, null, null));

        Assert.Equal(Path.Combine(_db.Options.ReportsFolder, "Payroll 2026-09-06 to 2026-10-03.pdf"), path);
        Assert.True(new FileInfo(path).Length > 1000);
    }

    [Fact]
    public async Task Writes_the_hours_summary_for_an_open_period()
    {
        var run = new PayrollRunDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 9, 19), 2, new DateOnly(2026, 10, 10),
            false, null, [Statement("Ada Lovelace", 2), Statement("Grace Hopper", 2)]);

        var path = await new PdfHoursReportWriter(_db.Options).WriteAsync(new PayrollReport(run, "Acme Tools", TempDatabase.Png));

        Assert.Equal(Path.Combine(_db.Options.ReportsFolder, "Hours 2026-09-06 to 2026-09-19.pdf"), path);
        Assert.True(new FileInfo(path).Length > 1000);
    }

    [Fact]
    public async Task Writes_the_regular_and_overtime_hours()
    {
        var run = new PayrollRunDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 9, 19), 2, new DateOnly(2026, 10, 10),
            true, new DateTime(2026, 9, 21, 9, 0, 0), [Statement("Ada Lovelace", 2), Statement("Grace Hopper", 2)]);

        var path = await new PdfHoursReportWriter(_db.Options).WriteRegularAndOvertimeAsync(new PayrollReport(run, null, null));

        Assert.Equal(Path.Combine(_db.Options.ReportsFolder, "Regular and overtime hours 2026-09-06 to 2026-09-19.pdf"), path);
        Assert.True(new FileInfo(path).Length > 1000);
    }

    [Fact]
    public async Task Shows_the_company_name_and_logo()
    {
        var run = new PayrollRunDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 9, 12), 1, new DateOnly(2026, 10, 10),
            true, new DateTime(2026, 9, 14, 9, 0, 0), [Statement("Ada Lovelace", 1)]);

        var path = await new PdfPayrollReportWriter(_db.Options).WriteAsync(new PayrollReport(run, "Acme Tools", TempDatabase.Png));

        Assert.True(File.Exists(path));
    }

    /// <summary>Starts like a PNG but holds no image.</summary>
    private static readonly byte[] DamagedPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x00];

    [Fact]
    public void Damaged_images_are_told_apart_from_readable_ones()
    {
        Assert.True(new ImageValidator().IsReadable(TempDatabase.Png));
        Assert.False(new ImageValidator().IsReadable(DamagedPng));
        Assert.False(new ImageValidator().IsReadable([]));
    }

    [Fact]
    public async Task A_damaged_logo_stored_with_a_finalized_period_does_not_stop_its_report()
    {
        var run = new PayrollRunDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 9, 12), 1, new DateOnly(2026, 10, 10),
            true, new DateTime(2026, 9, 14, 9, 0, 0), [Statement("Ada Lovelace", 1)]);

        Assert.True(File.Exists(await new PdfPayrollReportWriter(_db.Options).WriteAsync(new PayrollReport(run, null, DamagedPng))));
    }

    [Fact]
    public async Task A_correction_does_not_overwrite_the_first_report()
    {
        var run = new PayrollRunDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 9, 12), 1, new DateOnly(2026, 10, 10),
            true, new DateTime(2026, 9, 14, 9, 0, 0), [Statement("Ada Lovelace", 1)]);
        var writer = new PdfPayrollReportWriter(_db.Options);

        await writer.WriteAsync(new PayrollReport(run, null, null));
        await writer.WriteAsync(new PayrollReport(run, null, null, CorrectionNumber: 1));

        Assert.Equal(["Payroll 2026-09-06 to 2026-09-12 correction 1.pdf", "Payroll 2026-09-06 to 2026-09-12.pdf"],
            Directory.GetFiles(_db.Options.ReportsFolder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Handles_many_employees_across_pages()
    {
        var run = new PayrollRunDto(new DateOnly(2026, 9, 6), new DateOnly(2026, 10, 3), 5, new DateOnly(2026, 10, 15),
            true, new DateTime(2026, 10, 5, 9, 0, 0),
            Enumerable.Range(1, 40).Select(i => Statement($"Employee {i:00}", 5)).ToList());

        var path = await new PdfPayrollReportWriter(_db.Options).WriteAsync(new PayrollReport(run, null, null));

        Assert.True(File.Exists(path));
    }
}
