using System.Globalization;
using FarmManagement.Infrastructure;
using FarmManagement.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Npgsql;

namespace FarmManagement.Controllers;

public class VetRecordsController(NpgsqlDataSource database) : Controller
{
    private const int Limit = 100;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("""
            SELECT v.id, v.record_date, v.kind, v.description, v.next_due,
                   CASE WHEN v.animal_id IS NOT NULL
                        THEN a.ear_tag || ' — ' || a.name
                        ELSE 'Стадо: ' || f.name END AS target
            FROM vet_records AS v
            LEFT JOIN animals AS a ON a.id = v.animal_id
            LEFT JOIN flocks  AS f ON f.id = v.flock_id
            ORDER BY v.record_date DESC, v.id DESC
            LIMIT @limit;
            """);
        command.Parameters.AddWithValue("limit", Limit);

        var records = new List<VetRecordItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add(new VetRecordItem(
                reader.GetInt32(0),
                reader.GetFieldValue<DateOnly>(1),
                reader.GetString(5),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4)));
        }

        ViewData["Limit"] = Limit;
        return View(records);
    }

    [HttpGet]
    public Task<ViewResult> Create(CancellationToken cancellationToken)
    {
        return FormViewAsync(
            new VetRecordForm { RecordDate = DateOnly.FromDateTime(DateTime.Today) }, null, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(VetRecordForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, null, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Edit([FromRoute] int id, CancellationToken cancellationToken)
    {
        VetRecordForm form;

        await using (var command = database.CreateCommand("""
            SELECT animal_id, flock_id, record_date, kind, description, next_due
            FROM vet_records
            WHERE id = @id;
            """))
        {
            command.Parameters.AddWithValue("id", id);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return NotFound();
            }

            form = new VetRecordForm
            {
                Target = reader.IsDBNull(0) ? $"f:{reader.GetInt32(1)}" : $"a:{reader.GetInt32(0)}",
                RecordDate = reader.GetFieldValue<DateOnly>(2),
                Kind = reader.GetString(3),
                Description = reader.GetString(4),
                NextDue = reader.IsDBNull(5) ? null : reader.GetFieldValue<DateOnly>(5)
            };
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit([FromRoute] int id, VetRecordForm form, CancellationToken cancellationToken)
    {
        return SaveAsync(form, id, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand("DELETE FROM vet_records WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(VetRecordForm form, int? id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await FormViewAsync(form, id, cancellationToken);
        }

        // Target має вигляд "a:12" (тварина) або "f:3" (стадо) — формат перевірено атрибутом.
        var targetId = int.Parse(form.Target![2..], CultureInfo.InvariantCulture);
        var isAnimal = form.Target[0] == 'a';

        var sql = id.HasValue
            ? """
              UPDATE vet_records
              SET animal_id = @animalId, flock_id = @flockId, record_date = @recordDate,
                  kind = @kind, description = @description, next_due = @nextDue
              WHERE id = @id;
              """
            : """
              INSERT INTO vet_records (animal_id, flock_id, record_date, kind, description, next_due)
              VALUES (@animalId, @flockId, @recordDate, @kind, @description, @nextDue);
              """;

        await using var command = database.CreateCommand(sql);
        command.Parameters.Add(new NpgsqlParameter("animalId", NpgsqlTypes.NpgsqlDbType.Integer)
            { Value = isAnimal ? targetId : DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("flockId", NpgsqlTypes.NpgsqlDbType.Integer)
            { Value = isAnimal ? DBNull.Value : targetId });
        command.Parameters.AddWithValue("recordDate", form.RecordDate!.Value);
        command.Parameters.AddWithValue("kind", form.Kind!);
        command.Parameters.AddWithValue("description", form.Description.Trim());
        command.Parameters.Add(new NpgsqlParameter("nextDue", NpgsqlTypes.NpgsqlDbType.Date)
            { Value = form.NextDue is { } due ? due : DBNull.Value });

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
            ModelState.AddModelError(nameof(form.Target), "Оберіть тварину або стадо зі списку.");
        }

        return await FormViewAsync(form, id, cancellationToken);
    }

    private async Task<ViewResult> FormViewAsync(VetRecordForm form, int? id, CancellationToken cancellationToken)
    {
        var animalsGroup = new SelectListGroup { Name = "Тварини" };
        var flocksGroup = new SelectListGroup { Name = "Стада птиці" };

        await using (var command = database.CreateCommand(
            "SELECT id, ear_tag, name FROM animals ORDER BY ear_tag;"))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                form.Targets.Add(new SelectListItem(
                    $"{reader.GetString(1)} — {reader.GetString(2)}",
                    $"a:{reader.GetInt32(0)}")
                { Group = animalsGroup });
            }
        }

        await using (var command = database.CreateCommand("SELECT id, name FROM flocks ORDER BY name;"))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                form.Targets.Add(new SelectListItem(reader.GetString(1), $"f:{reader.GetInt32(0)}")
                { Group = flocksGroup });
            }
        }

        form.Kinds = VetKinds.All.Select(kind => new SelectListItem(kind, kind)).ToList();
        ViewData["VetId"] = id;
        return View(nameof(Create), form);
    }
}
