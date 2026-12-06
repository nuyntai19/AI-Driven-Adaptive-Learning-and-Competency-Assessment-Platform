namespace EduTwin.Contracts.Organization;

// Omit Contact to keep existing values; null fields within Contact explicitly clear them.
public sealed record AccountContactUpdate(string? Email, string? Phone, DateOnly? DateOfBirth);
