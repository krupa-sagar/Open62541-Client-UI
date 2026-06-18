using System.ComponentModel;
using System.Runtime.CompilerServices;
using OpcUaClient.Desktop.Services;

namespace OpcUaClient.Desktop.Models;

public sealed class ServerSessionModel : INotifyPropertyChanged, IAsyncDisposable
{
    private string _status = "Disconnected";
    private bool _isConnected;
    private bool _isBusy;
    private int _tagCount;

    public ServerSessionModel(string endpointUrl, IOpcUaClientService client)
    {
        EndpointUrl = endpointUrl;
        Client = client;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string EndpointUrl { get; }

    public IOpcUaClientService Client { get; }

    public string Status
    {
        get => _status;
        set => SetField(ref _status, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        set => SetField(ref _isConnected, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetField(ref _isBusy, value);
    }

    public int TagCount
    {
        get => _tagCount;
        set => SetField(ref _tagCount, value);
    }

    public async ValueTask DisposeAsync() => await Client.DisposeAsync();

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
