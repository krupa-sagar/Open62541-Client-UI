using System.ComponentModel;
using System.Runtime.CompilerServices;
using Opc.Ua;

namespace OpcUaClient.Desktop.Models;

public sealed class MonitoredTagModel : INotifyPropertyChanged
{
    private string _value = "";
    private string _pendingValue = "";
    private bool _pendingValueDirty;
    private DateTime? _timestamp;
    private string _quality = "";
    private string _writeStatus = "";

    public MonitoredTagModel(
        ServerSessionModel session,
        NodeId nodeId,
        string browseName,
        string displayName,
        string stationName,
        string dataType,
        string accessLevel,
        bool isWritable)
    {
        Session = session;
        NodeId = nodeId;
        BrowseName = browseName;
        DisplayName = displayName;
        StationName = stationName;
        DataType = dataType;
        AccessLevel = accessLevel;
        IsWritable = isWritable;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ServerSessionModel Session { get; }

    public string EndpointUrl => Session.EndpointUrl;

    public NodeId NodeId { get; }

    public string NodeIdText => string.IsNullOrWhiteSpace(DisplayName) ? BrowseName : DisplayName;

    public string BrowseName { get; }

    public string DisplayName { get; }

    public string StationName { get; }

    public string EquipmentName => GetNamePart(0);

    public string DataType { get; }

    public string AccessLevel { get; }

    public bool IsWritable { get; }

    public string Value
    {
        get => _value;
        set
        {
            if (SetField(ref _value, value) && !_pendingValueDirty)
            {
                SetPendingValue(value, false);
            }
        }
    }

    public string PendingValue
    {
        get => _pendingValue;
        set => SetPendingValue(value, true);
    }

    public void AcceptValue(string value)
    {
        _pendingValueDirty = false;
        Value = value;
        SetPendingValue(value, false);
        _pendingValueDirty = false;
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

    public string WriteStatus
    {
        get => _writeStatus;
        set => SetField(ref _writeStatus, value);
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private void SetPendingValue(string value, bool isUserEdit)
    {
        if (SetField(ref _pendingValue, value, nameof(PendingValue)) && isUserEdit)
        {
            _pendingValueDirty = true;
        }
    }

    private string GetNamePart(int index)
    {
        var parts = DisplayName
            .Split(['.', '/', '\\', '|', ':'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length > index)
        {
            return parts[index];
        }

        return index == 0 ? DisplayName : "";
    }
}
