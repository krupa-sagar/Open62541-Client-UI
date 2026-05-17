using Opc.Ua;

namespace OpcUaClient.Desktop.Services;

public sealed class MonitoredValueChangedEventArgs : EventArgs
{
    public MonitoredValueChangedEventArgs(NodeId nodeId, string value, DateTime? timestamp, string quality)
    {
        NodeId = nodeId;
        Value = value;
        Timestamp = timestamp;
        Quality = quality;
    }

    public NodeId NodeId { get; }

    public string Value { get; }

    public DateTime? Timestamp { get; }

    public string Quality { get; }
}
