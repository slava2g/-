using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace FarmManagement.Controllers;

public class ReportsController(NpgsqlDataSource database) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var start = from ?? new DateOnly(today.Year, today.Month, 1);
        var end = to ?? today;

        if (!ModelState.IsValid)
        {
            return View(EmptyReport(start, end, "Вкажіть коректні дати."));
        }

        if (start > end)
        {
            return View(EmptyReport(start, end, "Початкова дата має бути не пізнішою за кінцеву."));
        }

        // Надої, стрижка та витрати кормів: одним запитом із полем-розділом.
        await using var command = database.CreateCommand("""
            SELECT 1 AS section,
                   a.ear_tag || ' — ' || a.name AS label,
                   SUM(m.liters) AS total
            FROM milk_yields AS m
            JOIN animals AS a ON a.id = m.animal_id
            WHERE m.milk_date BETWEEN @from AND @to
            GROUP BY a.id, a.ear_tag, a.name

            UNION ALL

            SELECT 2, a.ear_tag || ' — ' || a.name, SUM(w.weight_kg)
            FROM wool_harvests AS w
            JOIN animals AS a ON a.id = w.animal_id
            WHERE w.shorn_on BETWEEN @from AND @to
            GROUP BY a.id, a.ear_tag, a.name

            UNION ALL

            SELECT 3, f.name, SUM(u.kilograms)
            FROM feed_usage AS u
            JOIN feeds AS f ON f.id = u.feed_id
            WHERE u.used_on BETWEEN @from AND @to
            GROUP BY f.id, f.name

            ORDER BY section, label;
            """);

        command.Parameters.AddWithValue("from", start);
        command.Parameters.AddWithValue("to", end);

        var milk = new List<ReportTotal>();
        var wool = new List<ReportTotal>();
        var feed = new List<ReportTotal>();

        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new ReportTotal(reader.GetString(1), reader.GetDecimal(2));

                switch (reader.GetInt32(0))
                {
                    case 1: milk.Add(row); break;
                    case 2: wool.Add(row); break;
                    default: feed.Add(row); break;
                }
            }
        }

        // Яйця за стадами.
        var eggs = new List<EggReportRow>();
        await using (var eggCommand = database.CreateCommand("""
            SELECT f.name, SUM(e.eggs_total), SUM(e.eggs_broken)
            FROM egg_collections AS e
            JOIN flocks AS f ON f.id = e.flock_id
            WHERE e.collected_on BETWEEN @from AND @to
            GROUP BY f.id, f.name
            ORDER BY f.name;
            """))
        {
            eggCommand.Parameters.AddWithValue("from", start);
            eggCommand.Parameters.AddWithValue("to", end);

            await using var reader = await eggCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                eggs.Add(new EggReportRow(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2)));
            }
        }

        // Залишки кормів на складі (на сьогодні, не залежать від періоду).
        var stock = new List<StockRow>();
        await using (var stockCommand = database.CreateCommand(
            "SELECT name, purchased_kg, used_kg, balance_kg FROM v_feed_balance ORDER BY name;"))
        {
            await using var reader = await stockCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                stock.Add(new StockRow(
                    reader.GetString(0), reader.GetDecimal(1), reader.GetDecimal(2), reader.GetDecimal(3)));
            }
        }

        return View(new FarmReport(start, end, milk, wool, eggs, feed, stock));
    }

    private static FarmReport EmptyReport(DateOnly start, DateOnly end, string error) =>
        new(start, end, [], [], [], [], [], error);
}
