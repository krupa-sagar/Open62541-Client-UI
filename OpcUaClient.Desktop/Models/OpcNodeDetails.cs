namespace OpcUaClient.Desktop.Models;

public sealed class OpcNodeDetails
{
    public string NodeId { get; init; } = "";

    public string BrowseName { get; init; } = "";

    public string DisplayName { get; init; } = "";

    public string DataType { get; init; } = "";

    public string AccessLevel { get; init; } = "";

    public string CurrentValue { get; init; } = "";

    public DateTime? Timestamp { get; init; }

    public string Quality { get; init; } = "";

    public bool IsWritable { get; init; }
}
