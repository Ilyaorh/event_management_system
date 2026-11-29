using EventManagement.Core.Contracts;
using EventManagement.Core.Reports;
using Xunit;

namespace EventManagement.Tests;

public class ReportTests
{
    [Fact]
    public void Csv_HasHeaderAndRow()
    {
        var row = new RegistrationRow(Guid.NewGuid(), Guid.NewGuid(), "Бизнес-форум", "Анна Морозова",
            DateTimeOffset.UtcNow, "Active", Guid.NewGuid(), "AB12CD34", "Valid");
        var lines = ReportService.ToCsv([row]).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Участник;Мероприятие", lines[0]);
        Assert.Contains("Анна Морозова;Бизнес-форум", lines[1]);
        Assert.EndsWith("AB12CD34;Действует", lines[1]);
    }

    [Fact]
    public void Csv_QuotesValueWithSemicolon()
    {
        var row = new RegistrationRow(Guid.NewGuid(), Guid.NewGuid(), "Лекция; часть 1", "Иван",
            DateTimeOffset.UtcNow, "Cancelled", Guid.NewGuid(), "XY", "Cancelled");
        var csv = ReportService.ToCsv([row]);
        Assert.Contains("\"Лекция; часть 1\"", csv);
        Assert.Contains("Отменена", csv);
    }
}
