using System.Security.Claims;
using System.Globalization;
using FarmManagement.Infrastructure;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Npgsql;

namespace FarmManagement.Controllers;

public class WoolController(NpgsqlDataSource database) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] int? animalId, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || animalId is <= 0)
        {
            return BadRequest();
        }

        await using var command = database.CreateCommand("""
            SELECT w.id, a.id, a.ear_tag, a.name, w.shorn_on, w.weight_kg
            FROM wool_harvests AS w
            JOIN animals AS a ON a.id = w.animal_id
            WHERE (@animalId = 0 OR a.id = @animalId)
            ORDER BY w.shorn_on DESC, a.ear_tag;
            """);
        command.Parameters.AddWithValue("animalId", animalId ?? 0);

        var entries = new List<WoolEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            entries.Add(new WoolEntry(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetFieldValue<DateOnly>(4),
                reader.GetDecimal(5)));
        }

        return View(new WoolJournal(entries, animalId));
    }

    [HttpGet]
    public Task<ViewResult> Create(CancellationToken cancellationToken)
    {
        return FormViewAsync(
            new WoolForm { ShornOn = DateOnly.FromDateTime(DateTime.Today) }, null, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(WoolForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, null, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
    {
        WoolForm form;

        await using (var command = database.CreateCommand("""
            SELECT animal_id, shorn_on, weight_kg
            FROM wool_harvests
            WHERE id = @id;
            """))
        {
            command.Parameters.AddWithValue("id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return NotFound();
            }

            form = new WoolForm
            {
                AnimalId = reader.GetInt32(0),
                ShornOn = reader.GetFieldValue<DateOnly>(1),
                WeightKg = reader.GetDecimal(2).ToString("0.00", CultureInfo.CurrentCulture)
            };
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit([FromRoute] int id, WoolForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("DELETE FROM wool_harvests WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(WoolForm form, int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await FormViewAsync(form, id, cancellationToken);
        }

        if (!DbErrors.TryParseDecimal(form.WeightKg, out var weightKg) || weightKg <= 0)
        {
            ModelState.AddModelError(nameof(form.WeightKg), "Вага вовни має бути більшою за нуль.");
            return await FormViewAsync(form, id, cancellationToken);
        }

        var sql = id.HasValue
            ? """
              UPDATE wool_harvests
              SET animal_id = @animalId, shorn_on = @shornOn, weight_kg = @weightKg
              WHERE id = @id;
              """
            : """
              WITH added AS (
                  INSERT INTO wool_harvests (animal_id, shorn_on, weight_kg)
                  VALUES (@animalId, @shornOn, @weightKg)
                  RETURNING id
              )
              INSERT INTO notifications (user_id, message)
              SELECT @userId, 'Запис про стрижку додано.' FROM added;
              """;

        await using var command = database.CreateCommand(sql);
        command.Parameters.AddWithValue("animalId", form.AnimalId!.Value);
        command.Parameters.AddWithValue("shornOn", form.ShornOn!.Value);
        command.Parameters.AddWithValue("weightKg", weightKg);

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
        catch (PostgresException exception) when (
            DbErrors.IsUnique(exception) &&
            exception.ConstraintName == "wool_harvests_animal_date_key")
        {
            ModelState.AddModelError(nameof(form.ShornOn), "Для цієї вівці вже є запис за вибрану дату.");
        }
        catch (PostgresException exception) when (DbErrors.IsForeignKey(exception))
        {
            ModelState.AddModelError(nameof(form.AnimalId), "Оберіть вівцю зі списку.");
        }
        catch (PostgresException exception) when (DbErrors.IsBusinessRule(exception))
        {
            ModelState.AddModelError(nameof(form.AnimalId), exception.MessageText);
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    private async Task<ViewResult> FormViewAsync(WoolForm form, int? id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("""
            SELECT a.id, a.ear_tag, a.name
            FROM animals AS a
            JOIN breeds AS b ON b.id = a.breed_id
            JOIN species AS s ON s.id = b.species_id
            WHERE s.gives_wool OR a.id = (
                SELECT animal_id FROM wool_harvests WHERE id = @entryId
            )
            ORDER BY a.ear_tag;
            """);
        command.Parameters.AddWithValue("entryId", id ?? 0);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            form.Sheep.Add(new SelectListItem(
                $"{reader.GetString(1)} — {reader.GetString(2)}",
                reader.GetInt32(0).ToString(CultureInfo.InvariantCulture)));
        }

        ViewData["WoolId"] = id;
        return View(nameof(Create), form);
    }
}
