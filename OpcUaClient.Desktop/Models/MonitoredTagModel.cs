using System.ComponentModel;
using System.Runtime.CompilerServices;
using Opc.Ua;

namespace OpcUaClient.Desktop.Models;

public sealed class MonitoredTagModel : INotifyPropertyChanged
{
    private string _value = "";
    private DateTime? _timestamp;
    private string _quality = "";

    public MonitoredTagModel(NodeId nodeId, string browseName, string displayName)
    {
        NodeId = nodeId;
        BrowseName = browseName;
        DisplayName = displayName;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public NodeId NodeId { get; }

    public string BrowseName { get; }

    public string DisplayName { get; }

    public string Value
    {
        get => _value;
        set => SetField(ref _value, value);
    }

    public DateTime? Timestamp
    {
        get => _timestamp;
        set => SetField(ref _timestamp, value);
    }

    public string Quality
    {
        get => _quality;
        set => SetField(ref _quality, value);
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
