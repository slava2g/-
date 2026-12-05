namespace FarmManagement.Models;

public record FarmDashboard(
    long AnimalCount,
    long BirdCount,
    decimal MilkLiters,
    long EggsCollected,
    decimal FeedKilograms,
    decimal WoolKilograms,
    long VetDueSoon);
