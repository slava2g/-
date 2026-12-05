namespace FarmManagement.Models;

public record AnimalListItem(
    int Id,
    string EarTag,
    string Name,
    DateOnly BirthDate,
    string BreedName,
    string SpeciesName);