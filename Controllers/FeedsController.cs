using System.Globalization;
using FarmManagement.Infrastructure;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Npgsql;

namespace FarmManagement.Controllers;

public class FeedsController(NpgsqlDataSource database) : Controller
{
    private const int UsageLimit = 60;
    private const int PurchaseLimit = 30;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var feeds = new List<FeedItem>();
        var balance = new List<FeedBalanceRow>();
        var purchases = new List<FeedPurchaseRow>();
        var usage = new List<FeedUsageRow>();

        await using (var command = database.CreateCommand("SELECT id, name FROM feeds ORDER BY name;"))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                feeds.Add(new FeedItem(reader.GetInt32(0), reader.GetString(1)));
            }
        }

        await using (var command = database.CreateCommand(
            "SELECT name, purchased_kg, used_kg, balance_kg FROM v_feed_balance ORDER BY name;"))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                balance.Add(new FeedBalanceRow(
                    reader.GetString(0), reader.GetDecimal(1), reader.GetDecimal(2), reader.GetDecimal(3)));
            }
        }

        await using (var command = database.CreateCommand("""
            SELECT p.id, p.purchased_on, f.name, p.kilograms, p.cost
            FROM feed_purchases AS p
            JOIN feeds AS f ON f.id = p.feed_id
            ORDER BY p.purchased_on DESC, f.name
            LIMIT @limit;
            """))
        {
            command.Parameters.AddWithValue("limit", PurchaseLimit);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                purchases.Add(new FeedPurchaseRow(
                    reader.GetInt32(0), reader.GetFieldValue<DateOnly>(1), reader.GetString(2),
                    reader.GetDecimal(3), reader.GetDecimal(4)));
            }
        }

        await using (var command = database.CreateCommand("""
            SELECT u.id, u.used_on, f.name, u.kilograms
            FROM feed_usage AS u
            JOIN feeds AS f ON f.id = u.feed_id
            ORDER BY u.used_on DESC, f.name
            LIMIT @limit;
            """))
        {
            command.Parameters.AddWithValue("limit", UsageLimit);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                usage.Add(new FeedUsageRow(
                    reader.GetInt32(0), reader.GetFieldValue<DateOnly>(1), reader.GetString(2),
                    reader.GetDecimal(3)));
            }
        }

        ViewData["UsageLimit"] = UsageLimit;
        ViewData["PurchaseLimit"] = PurchaseLimit;
        return View(new FeedsPage(feeds, balance, purchases, usage));
    }

    // ---------- Довідник кормів ----------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddFeed(string? name, CancellationToken cancellationToken)
    {
        name = name?.Trim();

        if (string.IsNullOrEmpty(name) || name.Length > 100)
        {
            TempData["FeedError"] = "Введіть назву корму довжиною від 1 до 100 символів.";
            return RedirectToAction(nameof(Index));
        }

        await using var command = database.CreateCommand("""
            INSERT INTO feeds (name)
            VALUES (@name)
            ON CONFLICT (name) DO NOTHING;
            """);

        command.Parameters.AddWithValue("name", name);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            TempData["FeedError"] = "Корм із такою назвою вже є у довіднику.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteFeed([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("DELETE FROM feeds WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);

        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return NotFound();
            }
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            TempData["FeedError"] = "Корм не можна видалити: для нього є закупівлі або записи витрат.";
        }

        return RedirectToAction(nameof(Index));
    }

    // ---------- Витрати кормів ----------

    [HttpGet]
    public Task<ViewResult> Create(CancellationToken cancellationToken)
    {
        return UsageViewAsync(
            new FeedUsageForm { UsedOn = DateOnly.FromDateTime(DateTime.Today) }, null, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(FeedUsageForm form, CancellationToken cancellationToken)
    {
        return SaveUsageAsync(form, null, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
    {
        FeedUsageForm form;

        await using (var command = database.CreateCommand(
            "SELECT feed_id, used_on, kilograms FROM feed_usage WHERE id = @id;"))
        {
            command.Parameters.AddWithValue("id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return NotFound();
            }

            form = new FeedUsageForm
            {
                FeedId = reader.GetInt32(0),
                UsedOn = reader.GetFieldValue<DateOnly>(1),
                Kilograms = reader.GetDecimal(2).ToString("0.00", CultureInfo.CurrentCulture)
            };
        }

        return await UsageViewAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit([FromRoute] int id, FeedUsageForm form, CancellationToken cancellationToken)
    {
        return SaveUsageAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("DELETE FROM feed_usage WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveUsageAsync(
        FeedUsageForm form, int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await UsageViewAsync(form, id, cancellationToken);
        }

        if (!DbErrors.TryParseDecimal(form.Kilograms, out var kilograms) || kilograms <= 0)
        {
            ModelState.AddModelError(nameof(form.Kilograms), "Кількість має бути більшою за нуль.");
            return await UsageViewAsync(form, id, cancellationToken);
        }

        var sql = id.HasValue
            ? """
              UPDATE feed_usage
              SET feed_id = @feedId, used_on = @usedOn, kilograms = @kilograms
              WHERE id = @id;
              """
            : """
              INSERT INTO feed_usage (feed_id, used_on, kilograms)
              VALUES (@feedId, @usedOn, @kilograms);
              """;

        await using var command = database.CreateCommand(sql);
        command.Parameters.AddWithValue("feedId", form.FeedId!.Value);
        command.Parameters.AddWithValue("usedOn", form.UsedOn!.Value);
        command.Parameters.AddWithValue("kilograms", kilograms);

        if (id.HasValue)
        {
            command.Parameters.AddWithValue("id", id.Value);
        }

        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Index));
        }
        catch (PostgresException exception) when (DbErrors.IsUnique(exception))
        {
            ModelState.AddModelError(nameof(form.UsedOn), "Для цього корму вже є запис за вибрану дату.");
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.FeedId), "Оберіть корм зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.Kilograms), exception.MessageText);
        }

        return await UsageViewAsync(form, id, cancellationToken);
    }

    private async Task<ViewResult> UsageViewAsync(
        FeedUsageForm form, int? id, CancellationToken cancellationToken)
    {
        form.Feeds = await LoadFeedOptionsAsync(cancellationToken);
        ViewData["UsageId"] = id;
        return View(nameof(Create), form);
    }

    // ---------- Закупівлі кормів ----------

    [HttpGet]
    public Task<ViewResult> CreatePurchase(CancellationToken cancellationToken)
    {
        return PurchaseViewAsync(
            new FeedPurchaseForm { PurchasedOn = DateOnly.FromDateTime(DateTime.Today) }, null, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreatePurchase(FeedPurchaseForm form, CancellationToken cancellationToken)
    {
        return SavePurchaseAsync(form, null, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> EditPurchase([FromRoute] int id, CancellationToken cancellationToken)
    {
        FeedPurchaseForm form;

        await using (var command = database.CreateCommand(
            "SELECT feed_id, purchased_on, kilograms, cost FROM feed_purchases WHERE id = @id;"))
        {
            command.Parameters.AddWithValue("id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return NotFound();
            }

            form = new FeedPurchaseForm
            {
                FeedId = reader.GetInt32(0),
                PurchasedOn = reader.GetFieldValue<DateOnly>(1),
                Kilograms = reader.GetDecimal(2).ToString("0.00", CultureInfo.CurrentCulture),
                Cost = reader.GetDecimal(3).ToString("0.00", CultureInfo.CurrentCulture)
            };
        }

        return await PurchaseViewAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> EditPurchase(
        [FromRoute] int id, FeedPurchaseForm form, CancellationToken cancellationToken)
    {
        return SavePurchaseAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePurchase([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("DELETE FROM feed_purchases WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);

        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return NotFound();
            }
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            TempData["Error"] = exception.MessageText;
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SavePurchaseAsync(
        FeedPurchaseForm form, int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await PurchaseViewAsync(form, id, cancellationToken);
        }

        if (!DbErrors.TryParseDecimal(form.Kilograms, out var kilograms) || kilograms <= 0)
        {
            ModelState.AddModelError(nameof(form.Kilograms), "Кількість має бути більшою за нуль.");
            return await PurchaseViewAsync(form, id, cancellationToken);
        }

        if (!DbErrors.TryParseDecimal(form.Cost, out var cost) || cost < 0)
        {
            ModelState.AddModelError(nameof(form.Cost), "Вартість не може бути від'ємною.");
            return await PurchaseViewAsync(form, id, cancellationToken);
        }

        var sql = id.HasValue
            ? """
              UPDATE feed_purchases
              SET feed_id = @feedId, purchased_on = @purchasedOn, kilograms = @kilograms, cost = @cost
              WHERE id = @id;
              """
            : """
              INSERT INTO feed_purchases (feed_id, purchased_on, kilograms, cost)
              VALUES (@feedId, @purchasedOn, @kilograms, @cost);
              """;

        await using var command = database.CreateCommand(sql);
        command.Parameters.AddWithValue("feedId", form.FeedId!.Value);
        command.Parameters.AddWithValue("purchasedOn", form.PurchasedOn!.Value);
        command.Parameters.AddWithValue("kilograms", kilograms);
        command.Parameters.AddWithValue("cost", cost);

        if (id.HasValue)
        {
            command.Parameters.AddWithValue("id", id.Value);
        }

        try
        {
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Index));
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.FeedId), "Оберіть корм зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.Kilograms), exception.MessageText);
        }

        return await PurchaseViewAsync(form, id, cancellationToken);
    }

    private async Task<ViewResult> PurchaseViewAsync(
        FeedPurchaseForm form, int? id, CancellationToken cancellationToken)
    {
        form.Feeds = await LoadFeedOptionsAsync(cancellationToken);
        ViewData["PurchaseId"] = id;
        return View("Purchase", form);
    }

    private async Task<List<SelectListItem>> LoadFeedOptionsAsync(CancellationToken cancellationToken)
    {
        var feeds = new List<SelectListItem>();

        await using var command = database.CreateCommand("SELECT id, name FROM feeds ORDER BY name;");

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            feeds.Add(new SelectListItem(
                reader.GetString(1),
                reader.GetInt32(0).ToString(CultureInfo.InvariantCulture)));
        }

        return feeds;
    }
}
