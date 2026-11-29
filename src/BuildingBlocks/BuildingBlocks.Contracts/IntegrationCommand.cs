namespace BuildingBlocks.Contracts;

public abstract record IntegrationCommand
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime CreatedOn { get; init; } = DateTime.UtcNow;
}