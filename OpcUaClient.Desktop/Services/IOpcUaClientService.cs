using Opc.Ua;
using OpcUaClient.Desktop.Models;

namespace OpcUaClient.Desktop.Services;

public interface IOpcUaClientService : IAsyncDisposable
{
    event EventHandler<MonitoredValueChangedEventArgs>? MonitoredValueChanged;

    bool IsConnected { get; }

    Task ConnectAsync(string endpointUrl, CancellationToken cancellationToken = default);

    Task DisconnectAsync();

    Task<IReadOnlyList<OpcNodeModel>> BrowseRootAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OpcNodeModel>> BrowseChildrenAsync(OpcNodeModel parent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OpcNodeModel>> BrowseAllVariableNodesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OpcNodeModel>> BrowseStationVariableNodesAsync(CancellationToken cancellationToken = default);

    Task<OpcNodeDetails> ReadNodeDetailsAsync(OpcNodeModel node, CancellationToken cancellationToken = default);

    Task<OpcNodeDetails> ReadNodeDetailsAsync(NodeId nodeId, CancellationToken cancellationToken = default);

    Task WriteValueAsync(NodeId nodeId, string textValue, CancellationToken cancellationToken = default);

    Task SubscribeAsync(OpcNodeModel node, CancellationToken cancellationToken = default);

    Task UnsubscribeAsync(NodeId nodeId, CancellationToken cancellationToken = default);
}
