using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FarmManagement.Models;

public record WoolEntry(int Id, int AnimalId, string EarTag, string AnimalName, DateOnly ShornOn, decimal WeightKg);

public record WoolJournal(IReadOnlyList<WoolEntry> Entries, int? AnimalId);

public class WoolForm : IValidatableObject
{
    [Display(Name = "Вівця")]
    [Required(ErrorMessage = "Оберіть вівцю.")]
    public int? AnimalId { get; set; }

    [Display(Name = "Дата стрижки")]
    [Required(ErrorMessage = "Вкажіть дату стрижки.")]
    public DateOnly? ShornOn { get; set; }

    [Display(Name = "Вага вовни, кг")]
    [Required(ErrorMessage = "Вкажіть вагу вовни.")]
    [RegularExpression(@"[0-9]{1,3}([.,][0-9]{1,2})?",
        ErrorMessage = "Введіть вагу до 999,99 кг, наприклад 2,8.")]
    public string WeightKg { get; set; } = string.Empty;

    [BindNever]
    public List<SelectListItem> Sheep { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ShornOn is { } date && date > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата стрижки не може бути в майбутньому.", [nameof(ShornOn)]);
        }
    }
}
