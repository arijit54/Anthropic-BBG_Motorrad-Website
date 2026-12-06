namespace BBG.Members.Domain;

public sealed class Motorcycle
{
    private Motorcycle() { } // EF Core

    internal Motorcycle(string make, string model, int year, string? registrationNumber)
    {
        Id = Guid.NewGuid();
        Make = make;
        Model = model;
        Year = year;
        RegistrationNumber = registrationNumber;
    }

    public Guid Id { get; private set; }
    public string Make { get; private set; } = string.Empty;
    public string Model { get; private set; } = string.Empty;
    public int Year { get; private set; }
    public string? RegistrationNumber { get; private set; }
}
