using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FarmManagement.Models;

public static class VetKinds
{
    public static readonly string[] All = ["Вакцинація", "Огляд", "Лікування", "Дегельмінтизація"];
}

public record VetRecordItem(
    int Id,
    DateOnly RecordDate,
    string Target,
    string Kind,
    string Description,
    DateOnly? NextDue);

public class VetRecordForm : IValidatableObject
{
    [Display(Name = "Тварина або стадо")]
    [Required(ErrorMessage = "Оберіть тварину або стадо.")]
    [RegularExpression(@"[af]:[0-9]{1,9}", ErrorMessage = "Оберіть тварину або стадо зі списку.")]
    public string? Target { get; set; }

    [Display(Name = "Дата запису")]
    [Required(ErrorMessage = "Вкажіть дату запису.")]
    public DateOnly? RecordDate { get; set; }

    [Display(Name = "Вид заходу")]
    [Required(ErrorMessage = "Оберіть вид заходу.")]
    public string? Kind { get; set; }

    [Display(Name = "Опис")]
    [Required(ErrorMessage = "Введіть опис.")]
    [StringLength(300)]
    public string Description { get; set; } = string.Empty;

    [Display(Name = "Наступний захід до")]
    public DateOnly? NextDue { get; set; }

    [BindNever]
    public List<SelectListItem> Targets { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Kinds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RecordDate is { } date && date > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата запису не може бути в майбутньому.", [nameof(RecordDate)]);
        }

        if (Kind is not null && !VetKinds.All.Contains(Kind))
        {
            yield return new ValidationResult("Оберіть вид заходу зі списку.", [nameof(Kind)]);
        }

        if (RecordDate is { } recordDate && NextDue is { } nextDue && nextDue < recordDate)
        {
            yield return new ValidationResult(
                "Наступний захід не може бути раніше за дату запису.", [nameof(NextDue)]);
        }
    }
}
