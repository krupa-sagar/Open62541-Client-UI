using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Opc.Ua;
using OpcUaClient.Desktop.Models;
using OpcUaClient.Desktop.Services;

namespace OpcUaClient.Desktop.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly IOpcUaClientService _opcUaClient;
    private string _endpointUrl = "opc.tcp://localhost:4840";
    private bool _isConnected;
    private bool _isBusy;
    private string _status = "Disconnected";
    private OpcNodeModel? _selectedNode;
    private OpcNodeDetails? _selectedNodeDetails;
    private string _writeValue = "";
    private MonitoredTagModel? _selectedMonitoredTag;

    public MainViewModel(IOpcUaClientService opcUaClient)
    {
        _opcUaClient = opcUaClient;
        _opcUaClient.MonitoredValueChanged += OnMonitoredValueChanged;

        ConnectCommand = new AsyncRelayCommand(ConnectAsync, () => !IsConnected && !IsBusy);
        DisconnectCommand = new AsyncRelayCommand(DisconnectAsync, () => IsConnected && !IsBusy);
        LoadChildrenCommand = new AsyncRelayCommand(LoadChildrenAsync, node => IsConnected && node is OpcNodeModel model && model.MayHaveChildren);
        ReadCommand = new AsyncRelayCommand(ReadSelectedNodeAsync, () => IsConnected && SelectedNode is not null && !IsBusy);
        WriteCommand = new AsyncRelayCommand(WriteSelectedNodeAsync, () => IsConnected && SelectedNode is not null && SelectedNodeDetails?.IsWritable == true && !IsBusy);
        SubscribeCommand = new AsyncRelayCommand(SubscribeSelectedNodeAsync, () => IsConnected && SelectedNode?.NodeClass == NodeClass.Variable && !IsBusy);
        UnsubscribeCommand = new AsyncRelayCommand(UnsubscribeSelectedTagAsync, () => IsConnected && SelectedMonitoredTag is not null && !IsBusy);
        ClearLogsCommand = new RelayCommand(_ => Logs.Clear());
    }

    public ObservableCollection<OpcNodeModel> ServerNodes { get; } = [];

    public ObservableCollection<MonitoredTagModel> MonitoredTags { get; } = [];

    public ObservableCollection<string> Logs { get; } = [];

    public string EndpointUrl
    {
        get => _endpointUrl;
        set => SetProperty(ref _endpointUrl, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (SetProperty(ref _isConnected, value))
            {
                RefreshCommands();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RefreshCommands();
            }
        }
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public OpcNodeModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (!SetProperty(ref _selectedNode, value))
            {
                return;
            }

            _ = ReadSelectedNodeAsync();
            RefreshCommands();
        }
    }

    public OpcNodeDetails? SelectedNodeDetails
    {
        get => _selectedNodeDetails;
        private set
        {
            if (SetProperty(ref _selectedNodeDetails, value))
            {
                WriteValue = value?.CurrentValue ?? "";
                RefreshCommands();
            }
        }
    }

    public string WriteValue
    {
        get => _writeValue;
        set => SetProperty(ref _writeValue, value);
    }

    public MonitoredTagModel? SelectedMonitoredTag
    {
        get => _selectedMonitoredTag;
        set
        {
            if (SetProperty(ref _selectedMonitoredTag, value))
            {
                RefreshCommands();
            }
        }
    }

    public ICommand ConnectCommand { get; }

    public ICommand DisconnectCommand { get; }

    public ICommand LoadChildrenCommand { get; }

    public ICommand ReadCommand { get; }

    public ICommand WriteCommand { get; }

    public ICommand SubscribeCommand { get; }

    public ICommand UnsubscribeCommand { get; }

    public ICommand ClearLogsCommand { get; }

    public async Task LoadChildrenAsync(object? parameter)
    {
        if (parameter is not OpcNodeModel node || node.ChildrenLoaded || !node.MayHaveChildren)
        {
            return;
        }

        try
        {
            var children = await _opcUaClient.BrowseChildrenAsync(node);
            node.Children.Clear();

            foreach (var child in children)
            {
                node.Children.Add(child);
            }

            node.ChildrenLoaded = true;
            AddLog($"Browsed {children.Count} children from {node.DisplayName.Text}.");
        }
        catch (Exception ex)
        {
            node.Children.Clear();
            AddLog($"Browse failed: {ex.Message}");
        }
    }

    private async Task ConnectAsync()
    {
        if (string.IsNullOrWhiteSpace(EndpointUrl))
        {
            AddLog("Endpoint URL is required.");
            return;
        }

        await RunBusyAsync(async () =>
        {
            Status = "Connecting...";
            await _opcUaClient.ConnectAsync(EndpointUrl.Trim());
            IsConnected = true;
            Status = "Connected";
            AddLog($"Connected to {EndpointUrl}.");

            ServerNodes.Clear();
            foreach (var root in await _opcUaClient.BrowseRootAsync())
            {
                ServerNodes.Add(root);
            }
        });
    }

    private async Task DisconnectAsync()
    {
        await RunBusyAsync(async () =>
        {
            await _opcUaClient.DisconnectAsync();
            IsConnected = false;
            Status = "Disconnected";
            ServerNodes.Clear();
            MonitoredTags.Clear();
            SelectedNodeDetails = null;
            AddLog("Disconnected.");
        });
    }

    private async Task ReadSelectedNodeAsync()
    {
        if (!IsConnected || SelectedNode is null || SelectedNode == OpcNodeModel.Placeholder)
        {
            return;
        }

        try
        {
            SelectedNodeDetails = await _opcUaClient.ReadNodeDetailsAsync(SelectedNode);
            AddLog($"Read {SelectedNodeDetails.NodeId}.");
        }
        catch (Exception ex)
        {
            SelectedNodeDetails = null;
            AddLog($"Read failed: {ex.Message}");
        }
    }

    private async Task WriteSelectedNodeAsync()
    {
        if (SelectedNode is null)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            await _opcUaClient.WriteValueAsync(SelectedNode.NodeId, WriteValue);
            SelectedNodeDetails = await _opcUaClient.ReadNodeDetailsAsync(SelectedNode);
            AddLog($"Wrote value to {SelectedNode.NodeId}.");
        });
    }

    private async Task SubscribeSelectedNodeAsync()
    {
        if (SelectedNode is null || MonitoredTags.Any(t => t.NodeId == SelectedNode.NodeId))
        {
            return;
        }

        await _opcUaClient.SubscribeAsync(SelectedNode);
        MonitoredTags.Add(new MonitoredTagModel(
            SelectedNode.NodeId,
            SelectedNode.BrowseName.ToString(),
            SelectedNode.DisplayName.Text ?? SelectedNode.BrowseName.Name));
        AddLog($"Subscribed to {SelectedNode.NodeId}.");
    }

    private async Task UnsubscribeSelectedTagAsync()
    {
        if (SelectedMonitoredTag is null)
        {
            return;
        }

        var tag = SelectedMonitoredTag;
        await _opcUaClient.UnsubscribeAsync(tag.NodeId);
        MonitoredTags.Remove(tag);
        AddLog($"Unsubscribed from {tag.NodeId}.");
    }

    private async Task RunBusyAsync(Func<Task> operation)
    {
        try
        {
            IsBusy = true;
            await operation();
        }
        catch (Exception ex)
        {
            AddLog(ex.Message);
            Status = IsConnected ? "Connected" : "Disconnected";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnMonitoredValueChanged(object? sender, MonitoredValueChangedEventArgs e)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var tag = MonitoredTags.FirstOrDefault(t => t.NodeId == e.NodeId);
            if (tag is null)
            {
                return;
            }

            tag.Value = e.Value;
            tag.Timestamp = e.Timestamp;
            tag.Quality = e.Quality;
        });
    }

    private void AddLog(string message)
    {
        var entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
        Application.Current.Dispatcher.Invoke(() =>
        {
            Logs.Insert(0, entry);
            while (Logs.Count > 500)
            {
                Logs.RemoveAt(Logs.Count - 1);
            }
        });
    }

    private void RefreshCommands()
    {
        (ConnectCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (DisconnectCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (LoadChildrenCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (ReadCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (WriteCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (SubscribeCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (UnsubscribeCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
