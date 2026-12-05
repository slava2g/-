using System.Security.Claims;
using System.Globalization;
using FarmManagement.Infrastructure;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Npgsql;

namespace FarmManagement.Controllers;

public class EggsController(NpgsqlDataSource database) : Controller
{
    private const int Limit = 100;

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] int? flockId, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || flockId is <= 0)
        {
            return BadRequest();
        }

        await using var command = database.CreateCommand("""
            SELECT e.id, e.collected_on, f.name, e.eggs_total, e.eggs_broken
            FROM egg_collections AS e
            JOIN flocks AS f ON f.id = e.flock_id
            WHERE (@flockId = 0 OR f.id = @flockId)
            ORDER BY e.collected_on DESC, f.name
            LIMIT @limit;
            """);
        command.Parameters.AddWithValue("flockId", flockId ?? 0);
        command.Parameters.AddWithValue("limit", Limit);

        var entries = new List<EggEntry>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                entries.Add(new EggEntry(
                    reader.GetInt32(0),
                    reader.GetFieldValue<DateOnly>(1),
                    reader.GetString(2),
                    reader.GetInt32(3),
                    reader.GetInt32(4)));
            }
        }

        string? flockName = null;
        if (flockId is { } id)
        {
            await using var nameCommand = database.CreateCommand("SELECT name FROM flocks WHERE id = @id;");
            nameCommand.Parameters.AddWithValue("id", id);
            flockName = await nameCommand.ExecuteScalarAsync(cancellationToken) as string;
        }

        ViewData["Limit"] = Limit;
        return View(new EggJournal(entries, flockId, flockName));
    }

    [HttpGet]
    public Task<ViewResult> Create(CancellationToken cancellationToken)
    {
        return FormViewAsync(
            new EggForm { CollectedOn = DateOnly.FromDateTime(DateTime.Today) }, null, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(EggForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, null, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
    {
        EggForm form;

        await using (var command = database.CreateCommand(
            "SELECT flock_id, collected_on, eggs_total, eggs_broken FROM egg_collections WHERE id = @id;"))
        {
            command.Parameters.AddWithValue("id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return NotFound();
            }

            form = new EggForm
            {
                FlockId = reader.GetInt32(0),
                CollectedOn = reader.GetFieldValue<DateOnly>(1),
                EggsTotal = reader.GetInt32(2),
                EggsBroken = reader.GetInt32(3)
            };
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit([FromRoute] int id, EggForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("DELETE FROM egg_collections WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(EggForm form, int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await FormViewAsync(form, id, cancellationToken);
        }

        var sql = id.HasValue
            ? """
              UPDATE egg_collections
              SET flock_id = @flockId, collected_on = @collectedOn,
                  eggs_total = @eggsTotal, eggs_broken = @eggsBroken
              WHERE id = @id;
              """
            : """
              WITH added AS (
                  INSERT INTO egg_collections (flock_id, collected_on, eggs_total, eggs_broken)
                  VALUES (@flockId, @collectedOn, @eggsTotal, @eggsBroken)
                  RETURNING id
              )
              INSERT INTO notifications (user_id, message)
              SELECT @userId, 'Запис про збір яєць додано.' FROM added;
              """;

        await using var command = database.CreateCommand(sql);
        command.Parameters.AddWithValue("flockId", form.FlockId!.Value);
        command.Parameters.AddWithValue("collectedOn", form.CollectedOn!.Value);
        command.Parameters.AddWithValue("eggsTotal", form.EggsTotal!.Value);
        command.Parameters.AddWithValue("eggsBroken", form.EggsBroken!.Value);

        if (id.HasValue)
        {
            command.Parameters.AddWithValue("id", id.Value);
        }
        else
        {
            command.Parameters.AddWithValue("userId",
                int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!));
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
            ModelState.AddModelError(nameof(form.CollectedOn), "Для цього стада вже є запис за вибрану дату.");
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.FlockId), "Оберіть стадо зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.EggsTotal), exception.MessageText);
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    private async Task<ViewResult> FormViewAsync(EggForm form, int? id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand(
            "SELECT id, name, birds_count FROM flocks ORDER BY name;");

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            form.Flocks.Add(new SelectListItem(
                $"{reader.GetString(1)} ({reader.GetInt32(2)} птахів)",
                reader.GetInt32(0).ToString(CultureInfo.InvariantCulture)));
        }

        ViewData["EggId"] = id;
        return View(nameof(Create), form);
    }
}
