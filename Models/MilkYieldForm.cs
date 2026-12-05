using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FarmManagement.Models;

public class MilkYieldForm : IValidatableObject
{
    [Required(ErrorMessage = "Оберіть тварину.")]
    public int? AnimalId { get; set; }

    [Required(ErrorMessage = "Вкажіть дату надою.")]
    public DateOnly? MilkDate { get; set; }

    [Required(ErrorMessage = "Вкажіть обсяг молока.")]
    [RegularExpression(@"[0-9]{1,4}([.,][0-9]{1,2})?",
        ErrorMessage = "Введіть число, наприклад 18,5. До двох знаків після коми.")]
    public string Liters { get; set; } = string.Empty;

    [BindNever]
    public List<SelectListItem> Animals { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MilkDate is { } date && date > DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult(
                "Дата надою не може бути в майбутньому.", [nameof(MilkDate)]);
        }
    }
}
