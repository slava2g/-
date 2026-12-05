using System.Diagnostics;
using FarmManagement.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace FarmManagement.Controllers;

public class HomeController : Controller
{
    public async Task<IActionResult> Index(
        [FromServices] NpgsqlDataSource database,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        try
        {
            await using var command = database.CreateCommand("""
                SELECT
                    (SELECT COUNT(*) FROM animals),
                    (SELECT COALESCE(SUM(birds_count), 0) FROM flocks),
                    (SELECT COALESCE(SUM(liters), 0)
                     FROM milk_yields
                     WHERE milk_date BETWEEN @monthStart AND @today),
                    (SELECT COALESCE(SUM(eggs_total - eggs_broken), 0)
                     FROM egg_collections
                     WHERE collected_on BETWEEN @monthStart AND @today),
                    (SELECT COALESCE(SUM(kilograms), 0)
                     FROM feed_usage
                     WHERE used_on BETWEEN @monthStart AND @today),
                    (SELECT COALESCE(SUM(weight_kg), 0)
                     FROM wool_harvests
                     WHERE shorn_on BETWEEN @monthStart AND @today),
                    (SELECT COUNT(*)
                     FROM vet_records
                     WHERE next_due IS NOT NULL AND next_due <= @today + 14);
                """);

            command.Parameters.AddWithValue("monthStart", monthStart);
            command.Parameters.AddWithValue("today", today);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);

            return View(new FarmDashboard(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetDecimal(2),
                reader.GetInt64(3),
                reader.GetDecimal(4),
                reader.GetDecimal(5),
                reader.GetInt64(6)));
        }
        catch (NpgsqlException)
        {
            // База даних недоступна: показуємо сторінку без показників.
            return View();
        }
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
