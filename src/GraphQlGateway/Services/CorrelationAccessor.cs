namespace GraphQlGateway.Services;

public interface ICorrelationAccessor
{
    string CorrelationId { get; }
    void Set(string correlationId);
}

public sealed class CorrelationAccessor : ICorrelationAccessor
{
    private static readonly AsyncLocal<string?> Current = new();

    public string CorrelationId => Current.Value ?? "unknown";

    public void Set(string correlationId)
    {
        Current.Value = correlationId;
    }
}
