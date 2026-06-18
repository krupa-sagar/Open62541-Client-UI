using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using OpcUaClient.Desktop.Models;
using OpcUaClient.Desktop.Services;

namespace OpcUaClient.Desktop.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private string _endpointUrl = "opc.tcp://localhost:4840";
    private string _status = "Ready";
    private string _sessionFilter = "";
    private string _tagFilter = "";
    private string _nodeIdFilter = "";
    private string _dataTypeFilter = "";
    private string _qualityFilter = "";
    private string _stationFilter = "";
    private string _equipmentFilter = "";
    private string _bulkWriteValue = "";
    private DateTime? _timestampFrom;
    private DateTime? _timestampTo;
    private bool _showFilters;
    private ServerSessionModel? _selectedSession;
    private MonitoredTagModel? _selectedTag;

    public MainViewModel()
    {
        FilteredTags = CollectionViewSource.GetDefaultView(Tags);
        FilteredTags.Filter = FilterTag;

        ConnectCommand = new AsyncRelayCommand(ConnectNewSessionAsync, () => !string.IsNullOrWhiteSpace(EndpointUrl));
        DisconnectSessionCommand = new AsyncRelayCommand(DisconnectSessionAsync, parameter => parameter is ServerSessionModel { IsBusy: false });
        RefreshSessionTagsCommand = new AsyncRelayCommand(RefreshSessionTagsAsync, parameter => parameter is ServerSessionModel { IsConnected: true, IsBusy: false });
        WriteTagCommand = new AsyncRelayCommand(WriteTagAsync, parameter => parameter is MonitoredTagModel { IsWritable: true });
        WriteSelectedTagsCommand = new AsyncRelayCommand(WriteSelectedTagsAsync, _ => SelectedTags.Any(t => t.IsWritable) && !string.IsNullOrWhiteSpace(BulkWriteValue));
        WriteAllFilteredTagsCommand = new AsyncRelayCommand(WriteAllFilteredTagsAsync, _ => FilteredWritableTags().Any() && !string.IsNullOrWhiteSpace(BulkWriteValue));
        ToggleFiltersCommand = new RelayCommand(_ => ShowFilters = !ShowFilters);
        ClearFiltersCommand = new RelayCommand(_ => ClearFilters());
        ClearLogsCommand = new RelayCommand(_ => Logs.Clear());
    }

    public ObservableCollection<ServerSessionModel> Sessions { get; } = [];

    public ObservableCollection<MonitoredTagModel> Tags { get; } = [];

    public ObservableCollection<MonitoredTagModel> SelectedTags { get; } = [];

    public ICollectionView FilteredTags { get; }

    public ObservableCollection<string> Logs { get; } = [];

    public string EndpointUrl
    {
        get => _endpointUrl;
        set
        {
            if (SetProperty(ref _endpointUrl, value))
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

    public string SessionFilter
    {
        get => _sessionFilter;
        set => SetFilterProperty(ref _sessionFilter, value);
    }

    public string TagFilter
    {
        get => _tagFilter;
        set => SetFilterProperty(ref _tagFilter, value);
    }

    public string NodeIdFilter
    {
        get => _nodeIdFilter;
        set => SetFilterProperty(ref _nodeIdFilter, value);
    }

    public string DataTypeFilter
    {
        get => _dataTypeFilter;
        set => SetFilterProperty(ref _dataTypeFilter, value);
    }

    public string QualityFilter
    {
        get => _qualityFilter;
        set => SetFilterProperty(ref _qualityFilter, value);
    }

    public string StationFilter
    {
        get => _stationFilter;
        set => SetFilterProperty(ref _stationFilter, value);
    }

    public string EquipmentFilter
    {
        get => _equipmentFilter;
        set => SetFilterProperty(ref _equipmentFilter, value);
    }

    public string BulkWriteValue
    {
        get => _bulkWriteValue;
        set
        {
            if (SetProperty(ref _bulkWriteValue, value))
            {
                RefreshCommands();
            }
        }
    }

    public DateTime? TimestampFrom
    {
        get => _timestampFrom;
        set => SetFilterProperty(ref _timestampFrom, value);
    }

    public DateTime? TimestampTo
    {
        get => _timestampTo;
        set => SetFilterProperty(ref _timestampTo, value);
    }

    public bool ShowFilters
    {
        get => _showFilters;
        set => SetProperty(ref _showFilters, value);
    }

    public ServerSessionModel? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (SetProperty(ref _selectedSession, value))
            {
                SelectedTag = null;
                SelectedTags.Clear();
                FilteredTags.Refresh();
                RefreshCommands();
            }
        }
    }

    public MonitoredTagModel? SelectedTag
    {
        get => _selectedTag;
        set
        {
            if (SetProperty(ref _selectedTag, value))
            {
                RefreshCommands();
            }
        }
    }

    public ICommand ConnectCommand { get; }

    public ICommand DisconnectSessionCommand { get; }

    public ICommand RefreshSessionTagsCommand { get; }

    public ICommand WriteTagCommand { get; }

    public ICommand WriteSelectedTagsCommand { get; }

    public ICommand WriteAllFilteredTagsCommand { get; }

    public ICommand ToggleFiltersCommand { get; }

    public ICommand ClearFiltersCommand { get; }

    public ICommand ClearLogsCommand { get; }

    private async Task ConnectNewSessionAsync()
    {
        var endpoint = EndpointUrl.Trim();
        var client = new OpcUaClientService();
        var session = new ServerSessionModel(endpoint, client)
        {
            Status = "Connecting...",
            IsBusy = true
        };

        client.MonitoredValueChanged += OnMonitoredValueChanged;
        Sessions.Add(session);
        SelectedSession = session;
        Status = "Connecting...";
        AddLog($"Connecting to {endpoint}.");

        try
        {
            await client.ConnectAsync(endpoint);
            session.IsConnected = true;
            session.Status = "Loading tags...";
            Status = "Loading tags...";
            AddLog($"Connected to {endpoint}.");
            await LoadTagsForSessionAsync(session);
            session.Status = "Connected";
            Status = $"Connected sessions: {Sessions.Count(s => s.IsConnected)}";
        }
        catch (Exception ex)
        {
            session.Status = "Failed";
            Status = "Connection failed";
            AddLog($"Connection failed for {endpoint}: {ex.Message}");
            client.MonitoredValueChanged -= OnMonitoredValueChanged;
            await session.DisposeAsync();
            Sessions.Remove(session);
        }
        finally
        {
            session.IsBusy = false;
            RefreshCommands();
        }
    }

    private async Task DisconnectSessionAsync(object? parameter)
    {
        if (parameter is not ServerSessionModel session)
        {
            return;
        }

        session.IsBusy = true;
        session.Status = "Disconnecting...";
        RefreshCommands();

        try
        {
            session.Client.MonitoredValueChanged -= OnMonitoredValueChanged;
            await session.Client.DisconnectAsync();
            RemoveSessionTags(session);
            Sessions.Remove(session);
            if (ReferenceEquals(SelectedSession, session))
            {
                SelectedSession = Sessions.FirstOrDefault();
            }

            AddLog($"Disconnected {session.EndpointUrl}.");
            Status = Sessions.Count == 0 ? "Ready" : $"Connected sessions: {Sessions.Count(s => s.IsConnected)}";
        }
        catch (Exception ex)
        {
            session.Status = "Disconnect failed";
            AddLog($"Disconnect failed for {session.EndpointUrl}: {ex.Message}");
        }
        finally
        {
            session.IsBusy = false;
            RefreshCommands();
        }
    }

    private async Task RefreshSessionTagsAsync(object? parameter)
    {
        if (parameter is not ServerSessionModel session)
        {
            return;
        }

        session.IsBusy = true;
        session.Status = "Refreshing tags...";
        RefreshCommands();

        try
        {
            RemoveSessionTags(session);
            await LoadTagsForSessionAsync(session);
            session.Status = "Connected";
            AddLog($"Refreshed tags for {session.EndpointUrl}.");
        }
        catch (Exception ex)
        {
            session.Status = "Refresh failed";
            AddLog($"Refresh failed for {session.EndpointUrl}: {ex.Message}");
        }
        finally
        {
            session.IsBusy = false;
            RefreshCommands();
        }
    }

    private async Task LoadTagsForSessionAsync(ServerSessionModel session)
    {
        var nodes = await session.Client.BrowseStationVariableNodesAsync();
        var added = 0;

        foreach (var node in nodes)
        {
            try
            {
                var details = await session.Client.ReadNodeDetailsAsync(node);
                var tag = new MonitoredTagModel(
                    session,
                    node.NodeId,
                    node.BrowseName.ToString(),
                    string.IsNullOrWhiteSpace(details.DisplayName) ? node.DisplayName.Text ?? node.BrowseName.Name : details.DisplayName,
                    node.StationName,
                    details.DataType,
                    details.AccessLevel,
                    details.IsWritable);
                tag.AcceptValue(details.CurrentValue);
                tag.Timestamp = details.Timestamp;
                tag.Quality = details.Quality;

                Tags.Add(tag);
                added++;

                try
                {
                    await session.Client.SubscribeAsync(node);
                }
                catch (Exception ex)
                {
                    tag.WriteStatus = "Live update unavailable";
                    AddLog($"Subscribe skipped for {tag.NodeIdText}: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                AddLog($"Skipped {node.NodeId}: {ex.Message}");
            }
        }

        session.TagCount = added;
        AddLog($"Loaded {added} AEC/DIA/LAG station tags from {session.EndpointUrl}.");
        FilteredTags.Refresh();
    }

    private async Task WriteTagAsync(object? parameter)
    {
        if (parameter is not MonitoredTagModel tag)
        {
            return;
        }

        await WriteSingleTagAsync(tag);
        FilteredTags.Refresh();
        RefreshCommands();
    }

    private async Task WriteSelectedTagsAsync(object? parameter) =>
        await WriteTagsAsync(SelectedTags.Where(t => t.IsWritable).ToList(), "selected", BulkWriteValue);

    private async Task WriteAllFilteredTagsAsync(object? parameter) =>
        await WriteTagsAsync(FilteredWritableTags().ToList(), "filtered", BulkWriteValue);

    private async Task WriteTagsAsync(IReadOnlyList<MonitoredTagModel> tags, string scope, string valueToWrite)
    {
        if (tags.Count == 0 || string.IsNullOrWhiteSpace(valueToWrite))
        {
            return;
        }

        AddLog($"Writing '{valueToWrite}' to {tags.Count} {scope} tag(s).");

        foreach (var tag in tags)
        {
            tag.PendingValue = valueToWrite;
            await WriteSingleTagAsync(tag);
        }

        FilteredTags.Refresh();
        RefreshCommands();
    }

    private async Task WriteSingleTagAsync(MonitoredTagModel tag)
    {
        tag.WriteStatus = "Writing...";
        RefreshCommands();

        try
        {
            await tag.Session.Client.WriteValueAsync(tag.NodeId, tag.PendingValue);
            var details = await tag.Session.Client.ReadNodeDetailsAsync(tag.NodeId);
            tag.AcceptValue(details.CurrentValue);
            tag.Timestamp = details.Timestamp;
            tag.Quality = details.Quality;
            tag.WriteStatus = "Written";
            AddLog($"Wrote {tag.NodeIdText} on {tag.EndpointUrl}.");
        }
        catch (Exception ex)
        {
            tag.WriteStatus = $"Write failed: {ex.Message}";
            AddLog($"Write failed for {tag.NodeIdText}: {ex.Message}");
        }
    }

    public void ReplaceSelectedTags(IEnumerable<MonitoredTagModel> tags)
    {
        SelectedTags.Clear();
        foreach (var tag in tags)
        {
            SelectedTags.Add(tag);
        }

        RefreshCommands();
    }

    private void OnMonitoredValueChanged(object? sender, MonitoredValueChangedEventArgs e)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var tag = Tags.FirstOrDefault(t => ReferenceEquals(t.Session.Client, sender) && t.NodeId == e.NodeId);
            if (tag is null)
            {
                return;
            }

            tag.Value = e.Value;
            tag.Timestamp = e.Timestamp;
            tag.Quality = e.Quality;
            FilteredTags.Refresh();
        });
    }

    private void RemoveSessionTags(ServerSessionModel session)
    {
        foreach (var tag in Tags.Where(t => ReferenceEquals(t.Session, session)).ToList())
        {
            Tags.Remove(tag);
        }

        session.TagCount = 0;
        FilteredTags.Refresh();
    }

    private bool FilterTag(object item)
    {
        if (item is not MonitoredTagModel tag)
        {
            return false;
        }

        return (SelectedSession is null || ReferenceEquals(tag.Session, SelectedSession))
               && Contains(tag.EndpointUrl, SessionFilter)
               && Contains(tag.DisplayName, TagFilter)
               && Contains(tag.StationName, StationFilter)
               && Contains(tag.EquipmentName, EquipmentFilter)
               && Contains(tag.NodeIdText, NodeIdFilter)
               && Contains(tag.DataType, DataTypeFilter)
               && Contains(tag.Quality, QualityFilter)
               && MatchesTimestamp(tag);
    }

    private bool MatchesTimestamp(MonitoredTagModel tag)
    {
        if (TimestampFrom.HasValue && (!tag.Timestamp.HasValue || tag.Timestamp.Value.Date < TimestampFrom.Value.Date))
        {
            return false;
        }

        if (TimestampTo.HasValue && (!tag.Timestamp.HasValue || tag.Timestamp.Value.Date > TimestampTo.Value.Date))
        {
            return false;
        }

        return true;
    }

    private static bool Contains(string value, string filter) =>
        string.IsNullOrWhiteSpace(filter) || value.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private void ClearFilters()
    {
        SessionFilter = "";
        TagFilter = "";
        StationFilter = "";
        EquipmentFilter = "";
        NodeIdFilter = "";
        DataTypeFilter = "";
        QualityFilter = "";
        TimestampFrom = null;
        TimestampTo = null;
    }

    private void SetFilterProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, value, propertyName))
        {
            FilteredTags.Refresh();
        }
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
        (DisconnectSessionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (RefreshSessionTagsCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (WriteTagCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (WriteSelectedTagsCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (WriteAllFilteredTagsCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private IEnumerable<MonitoredTagModel> FilteredWritableTags() =>
        FilteredTags.Cast<MonitoredTagModel>().Where(t => t.IsWritable);
}
