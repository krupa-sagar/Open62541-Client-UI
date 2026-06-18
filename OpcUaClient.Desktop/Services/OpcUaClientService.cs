using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;
using OpcUaClient.Desktop.Models;

namespace OpcUaClient.Desktop.Services;

public sealed class OpcUaClientService : IOpcUaClientService
{
    private const int MaxFlatBrowseNodes = 10000;
    private static readonly string[] StationFolders = ["AEC", "DIA", "LAG"];

    private readonly Dictionary<string, MonitoredItem> _monitoredItems = new();
    private ApplicationConfiguration? _configuration;
    private Session? _session;
    private Subscription? _subscription;

    public event EventHandler<MonitoredValueChangedEventArgs>? MonitoredValueChanged;

    public bool IsConnected => _session?.Connected == true;

    public async Task ConnectAsync(string endpointUrl, CancellationToken cancellationToken = default)
    {
        await DisconnectAsync();
        _configuration = await CreateApplicationConfigurationAsync();

        var selectedEndpoint = CoreClientUtils.SelectEndpoint(_configuration, endpointUrl, false, 15000);
        var endpointConfiguration = EndpointConfiguration.Create(_configuration);
        var endpoint = new ConfiguredEndpoint(null, selectedEndpoint, endpointConfiguration);

        _session = await Session.Create(
            _configuration,
            endpoint,
            false,
            "Professional OPC UA Client",
            60000,
            new UserIdentity(new AnonymousIdentityToken()),
            null,
            cancellationToken);

        _session.KeepAlive += OnKeepAlive;
    }

    public async Task DisconnectAsync()
    {
        if (_subscription is not null)
        {
            _subscription.Delete(true);
            _subscription.Dispose();
            _subscription = null;
        }

        _monitoredItems.Clear();

        if (_session is not null)
        {
            _session.KeepAlive -= OnKeepAlive;
            await Task.Run(() =>
            {
                _session.Close();
                _session.Dispose();
            });
            _session = null;
        }
    }

    public Task<IReadOnlyList<OpcNodeModel>> BrowseRootAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();
        var roots = new[]
        {
            CreateKnownNode(ObjectIds.ObjectsFolder, "Objects", "Objects", NodeClass.Object),
            CreateKnownNode(ObjectIds.TypesFolder, "Types", "Types", NodeClass.Object),
            CreateKnownNode(ObjectIds.ViewsFolder, "Views", "Views", NodeClass.Object)
        };

        return Task.FromResult<IReadOnlyList<OpcNodeModel>>(roots);
    }

    public Task<IReadOnlyList<OpcNodeModel>> BrowseChildrenAsync(OpcNodeModel parent, CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();

        return Task.Run<IReadOnlyList<OpcNodeModel>>(() =>
        {
            var session = _session!;
            var browser = new Browser(session)
            {
                BrowseDirection = BrowseDirection.Forward,
                ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
                IncludeSubtypes = true,
                NodeClassMask = (int)(NodeClass.Object | NodeClass.Variable | NodeClass.Method),
                ResultMask = (uint)BrowseResultMask.All
            };

            var references = browser.Browse(parent.NodeId);

            return references
                .Cast<ReferenceDescription>()
                .Where(r => r.NodeId is not null && !r.NodeId.IsNull)
                .Select(reference => CreateNode(reference))
                .OrderBy(n => n.NodeClass == NodeClass.Variable ? 1 : n.NodeClass == NodeClass.Method ? 2 : 0)
                .ThenBy(n => n.DisplayName.Text)
                .ToList();
        }, cancellationToken);
    }

    public Task<IReadOnlyList<OpcNodeModel>> BrowseAllVariableNodesAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();

        return Task.Run<IReadOnlyList<OpcNodeModel>>(() =>
        {
            var variables = new List<OpcNodeModel>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<OpcNodeModel>();
            pending.Push(CreateKnownNode(ObjectIds.ObjectsFolder, "Objects", "Objects", NodeClass.Object));

            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var parent = pending.Pop();
                var key = parent.NodeId.ToString();
                if (!visited.Add(key))
                {
                    continue;
                }

                foreach (var child in BrowseDirectChildren(parent))
                {
                    if (visited.Count + pending.Count + variables.Count > MaxFlatBrowseNodes)
                    {
                        throw new InvalidOperationException($"Browse stopped after {MaxFlatBrowseNodes:N0} nodes. Add filters or narrow the server namespace.");
                    }

                    if (child.NodeClass == NodeClass.Variable)
                    {
                        variables.Add(child);
                    }

                    if (child.MayHaveChildren)
                    {
                        pending.Push(child);
                    }
                }
            }

            return variables
                .OrderBy(n => n.DisplayName.Text)
                .ThenBy(n => n.NodeId.ToString())
                .ToList();
        }, cancellationToken);
    }

    public Task<IReadOnlyList<OpcNodeModel>> BrowseStationVariableNodesAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();

        return Task.Run<IReadOnlyList<OpcNodeModel>>(() =>
        {
            var variables = new List<OpcNodeModel>();
            var objectsFolder = CreateKnownNode(ObjectIds.ObjectsFolder, "Objects", "Objects", NodeClass.Object);
            var stationRoots = BrowseDirectChildren(objectsFolder)
                .Where(n => StationFolders.Contains(GetNodeName(n), StringComparer.OrdinalIgnoreCase))
                .ToList();

            foreach (var stationRoot in stationRoots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BrowseStationVariables(stationRoot, GetNodeName(stationRoot), variables, cancellationToken);
            }

            return variables
                .OrderBy(n => n.StationName)
                .ThenBy(n => n.DisplayName.Text)
                .ThenBy(n => n.NodeId.ToString())
                .ToList();
        }, cancellationToken);
    }

    public Task<OpcNodeDetails> ReadNodeDetailsAsync(OpcNodeModel node, CancellationToken cancellationToken = default) =>
        ReadNodeDetailsAsync(node.NodeId, cancellationToken);

    public Task<OpcNodeDetails> ReadNodeDetailsAsync(NodeId nodeId, CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();

        return Task.Run(() =>
        {
            var session = _session!;
            var value = session.ReadValue(nodeId);
            var attributes = ReadAttributes(session, nodeId);
            var dataTypeNodeId = attributes.TryGetValue(Attributes.DataType, out var dataType) ? dataType.Value as NodeId : null;
            var accessLevel = attributes.TryGetValue(Attributes.AccessLevel, out var access) ? access.Value as byte? : null;

            return new OpcNodeDetails
            {
                NodeId = nodeId.ToString(),
                BrowseName = FormatValue(attributes, Attributes.BrowseName),
                DisplayName = FormatValue(attributes, Attributes.DisplayName),
                DataType = FormatDataType(session, dataTypeNodeId),
                AccessLevel = FormatAccessLevel(accessLevel),
                CurrentValue = FormatVariant(value.WrappedValue),
                Timestamp = GetBestTimestamp(value),
                Quality = value.StatusCode.ToString(),
                IsWritable = accessLevel.HasValue && ((accessLevel.Value & AccessLevels.CurrentWrite) == AccessLevels.CurrentWrite)
            };
        }, cancellationToken);
    }

    public Task WriteValueAsync(NodeId nodeId, string textValue, CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();

        return Task.Run(() =>
        {
            var session = _session!;
            var attributes = ReadAttributes(session, nodeId);
            var dataTypeNodeId = attributes.TryGetValue(Attributes.DataType, out var dataTypeValue)
                ? dataTypeValue.Value as NodeId
                : null;

            if (dataTypeNodeId is null)
            {
                throw new InvalidOperationException("The selected node does not expose a writable DataType attribute.");
            }

            var builtInType = TypeInfo.GetBuiltInType(dataTypeNodeId, session.TypeTree);
            var convertedValue = ConvertTextValue(textValue, builtInType);

            var valuesToWrite = new WriteValueCollection
            {
                new()
                {
                    NodeId = nodeId,
                    AttributeId = Attributes.Value,
                    Value = new DataValue(new Variant(convertedValue))
                }
            };

            session.Write(
                null,
                valuesToWrite,
                out StatusCodeCollection results,
                out DiagnosticInfoCollection diagnosticInfos);

            ClientBase.ValidateResponse(results, valuesToWrite);
            ClientBase.ValidateDiagnosticInfos(diagnosticInfos, valuesToWrite);

            if (StatusCode.IsBad(results[0]))
            {
                throw new ServiceResultException(results[0]);
            }
        }, cancellationToken);
    }

    public Task SubscribeAsync(OpcNodeModel node, CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();

        return Task.Run(() =>
        {
            var key = node.NodeId.ToString();
            if (_monitoredItems.ContainsKey(key))
            {
                return;
            }

            var session = _session!;
            _subscription ??= new Subscription(session.DefaultSubscription)
            {
                PublishingInterval = 500,
                DisplayName = "Live monitored tags"
            };

            if (_subscription.Created == false)
            {
                session.AddSubscription(_subscription);
                _subscription.Create();
            }

            var item = new MonitoredItem(_subscription.DefaultItem)
            {
                StartNodeId = node.NodeId,
                AttributeId = Attributes.Value,
                DisplayName = node.DisplayName.Text ?? node.BrowseName.Name,
                SamplingInterval = 250,
                QueueSize = 20,
                DiscardOldest = true
            };

            item.Notification += OnMonitoredItemNotification;
            _subscription.AddItem(item);
            _subscription.ApplyChanges();
            _monitoredItems[key] = item;
        }, cancellationToken);
    }

    public Task UnsubscribeAsync(NodeId nodeId, CancellationToken cancellationToken = default)
    {
        ThrowIfDisconnected();

        return Task.Run(() =>
        {
            var key = nodeId.ToString();
            if (_subscription is null || !_monitoredItems.Remove(key, out var item))
            {
                return;
            }

            item.Notification -= OnMonitoredItemNotification;
            _subscription.RemoveItem(item);
            _subscription.ApplyChanges();
        }, cancellationToken);
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync();

    private static async Task<ApplicationConfiguration> CreateApplicationConfigurationAsync()
    {
        var configuration = new ApplicationConfiguration
        {
            ApplicationName = "Professional OPC UA Client",
            ApplicationUri = Utils.Format(@"urn:{0}:ProfessionalOpcUaClient", Utils.GetHostName()),
            ApplicationType = ApplicationType.Client,
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = "CertificateStores/own",
                    SubjectName = "CN=Professional OPC UA Client"
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = "CertificateStores/trusted"
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = "CertificateStores/issuers"
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = "CertificateStores/rejected"
                },
                AutoAcceptUntrustedCertificates = true,
                AddAppCertToTrustedStore = true
            },
            TransportConfigurations = [],
            TransportQuotas = new TransportQuotas
            {
                OperationTimeout = 15000,
                MaxStringLength = 1_048_576,
                MaxByteStringLength = 1_048_576,
                MaxArrayLength = 65_535,
                MaxMessageSize = 4_194_304,
                MaxBufferSize = 65_535,
                ChannelLifetime = 300000,
                SecurityTokenLifetime = 3600000
            },
            ClientConfiguration = new ClientConfiguration
            {
                DefaultSessionTimeout = 60000,
                MinSubscriptionLifetime = 10000
            },
            DisableHiResClock = false
        };

        await configuration.Validate(ApplicationType.Client);

        var application = new ApplicationInstance
        {
            ApplicationName = configuration.ApplicationName,
            ApplicationType = ApplicationType.Client,
            ApplicationConfiguration = configuration
        };

        await application.CheckApplicationInstanceCertificatesAsync(false, 2048);
        configuration.CertificateValidator.CertificateValidation += (_, e) => e.Accept = true;

        return configuration;
    }

    private static OpcNodeModel CreateKnownNode(NodeId nodeId, string browseName, string displayName, NodeClass nodeClass) =>
        new(nodeId, nodeId, new QualifiedName(browseName), displayName, nodeClass, true);

    private OpcNodeModel CreateNode(ReferenceDescription reference, string stationName = "")
    {
        var nodeId = ExpandedNodeId.ToNodeId(reference.NodeId, _session!.NamespaceUris);
        return new OpcNodeModel(
            nodeId,
            reference.NodeId,
            reference.BrowseName,
            reference.DisplayName,
            reference.NodeClass,
            reference.NodeClass is NodeClass.Object or NodeClass.Variable,
            stationName);
    }

    private IReadOnlyList<OpcNodeModel> BrowseDirectChildren(OpcNodeModel parent)
    {
        var session = _session!;
        var browser = new Browser(session)
        {
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
            IncludeSubtypes = true,
            NodeClassMask = (int)(NodeClass.Object | NodeClass.Variable),
            ResultMask = (uint)BrowseResultMask.All
        };

        return browser.Browse(parent.NodeId)
            .Cast<ReferenceDescription>()
            .Where(r => r.NodeId is not null && !r.NodeId.IsNull)
            .Select(reference => CreateNode(reference))
            .ToList();
    }

    private void BrowseStationVariables(
        OpcNodeModel stationRoot,
        string stationName,
        ICollection<OpcNodeModel> variables,
        CancellationToken cancellationToken)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<OpcNodeModel>();
        pending.Push(stationRoot);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parent = pending.Pop();
            var key = parent.NodeId.ToString();
            if (!visited.Add(key))
            {
                continue;
            }

            foreach (var child in BrowseDirectChildren(parent, stationName))
            {
                if (visited.Count + pending.Count + variables.Count > MaxFlatBrowseNodes)
                {
                    throw new InvalidOperationException($"Browse stopped after {MaxFlatBrowseNodes:N0} station nodes. Narrow the station folders or increase the limit.");
                }

                if (child.NodeClass == NodeClass.Variable)
                {
                    variables.Add(child);
                }

                if (child.MayHaveChildren)
                {
                    pending.Push(child);
                }
            }
        }
    }

    private IReadOnlyList<OpcNodeModel> BrowseDirectChildren(OpcNodeModel parent, string stationName)
    {
        var session = _session!;
        var browser = new Browser(session)
        {
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
            IncludeSubtypes = true,
            NodeClassMask = (int)(NodeClass.Object | NodeClass.Variable),
            ResultMask = (uint)BrowseResultMask.All
        };

        return browser.Browse(parent.NodeId)
            .Cast<ReferenceDescription>()
            .Where(r => r.NodeId is not null && !r.NodeId.IsNull)
            .Select(r => CreateNode(r, stationName))
            .ToList();
    }

    private static string GetNodeName(OpcNodeModel node) =>
        node.DisplayName.Text ?? node.BrowseName.Name ?? node.NodeId.ToString();

    private static Dictionary<uint, DataValue> ReadAttributes(Session session, NodeId nodeId)
    {
        var nodesToRead = new ReadValueIdCollection
        {
            new() { NodeId = nodeId, AttributeId = Attributes.BrowseName },
            new() { NodeId = nodeId, AttributeId = Attributes.DisplayName },
            new() { NodeId = nodeId, AttributeId = Attributes.DataType },
            new() { NodeId = nodeId, AttributeId = Attributes.AccessLevel }
        };

        session.Read(
            null,
            0,
            TimestampsToReturn.Both,
            nodesToRead,
            out DataValueCollection results,
            out DiagnosticInfoCollection diagnosticInfos);

        ClientBase.ValidateResponse(results, nodesToRead);
        ClientBase.ValidateDiagnosticInfos(diagnosticInfos, nodesToRead);

        return nodesToRead
            .Select((read, index) => new { read.AttributeId, DataValue = results[index] })
            .Where(x => StatusCode.IsGood(x.DataValue.StatusCode))
            .ToDictionary(x => x.AttributeId, x => x.DataValue);
    }

    private static string FormatValue(Dictionary<uint, DataValue> attributes, uint attributeId)
    {
        if (!attributes.TryGetValue(attributeId, out var value))
        {
            return "";
        }

        return value.Value switch
        {
            LocalizedText text => text.Text,
            QualifiedName qualifiedName => qualifiedName.ToString(),
            null => "",
            _ => value.Value.ToString() ?? ""
        };
    }

    private static string FormatDataType(Session session, NodeId? dataTypeNodeId)
    {
        if (dataTypeNodeId is null)
        {
            return "";
        }

        var builtInType = TypeInfo.GetBuiltInType(dataTypeNodeId, session.TypeTree);
        return builtInType == BuiltInType.Null
            ? dataTypeNodeId.ToString()
            : $"{builtInType} ({dataTypeNodeId})";
    }

    private static string FormatAccessLevel(byte? accessLevel)
    {
        if (!accessLevel.HasValue)
        {
            return "";
        }

        var parts = new List<string>();
        if ((accessLevel.Value & AccessLevels.CurrentRead) == AccessLevels.CurrentRead)
        {
            parts.Add("Read");
        }

        if ((accessLevel.Value & AccessLevels.CurrentWrite) == AccessLevels.CurrentWrite)
        {
            parts.Add("Write");
        }

        if ((accessLevel.Value & AccessLevels.HistoryRead) == AccessLevels.HistoryRead)
        {
            parts.Add("History Read");
        }

        if ((accessLevel.Value & AccessLevels.HistoryWrite) == AccessLevels.HistoryWrite)
        {
            parts.Add("History Write");
        }

        return parts.Count == 0 ? accessLevel.Value.ToString() : string.Join(", ", parts);
    }

    private static string FormatVariant(Variant variant)
    {
        if (variant.Value is null)
        {
            return "";
        }

        if (variant.Value is Array array)
        {
            return string.Join(", ", array.Cast<object>());
        }

        return variant.Value.ToString() ?? "";
    }

    private static DateTime? GetBestTimestamp(DataValue value)
    {
        if (value.SourceTimestamp != DateTime.MinValue)
        {
            return value.SourceTimestamp.ToLocalTime();
        }

        if (value.ServerTimestamp != DateTime.MinValue)
        {
            return value.ServerTimestamp.ToLocalTime();
        }

        return null;
    }

    private static object ConvertTextValue(string textValue, BuiltInType builtInType) =>
        builtInType switch
        {
            BuiltInType.Boolean => bool.Parse(textValue),
            BuiltInType.SByte => sbyte.Parse(textValue),
            BuiltInType.Byte => byte.Parse(textValue),
            BuiltInType.Int16 => short.Parse(textValue),
            BuiltInType.UInt16 => ushort.Parse(textValue),
            BuiltInType.Int32 => int.Parse(textValue),
            BuiltInType.UInt32 => uint.Parse(textValue),
            BuiltInType.Int64 => long.Parse(textValue),
            BuiltInType.UInt64 => ulong.Parse(textValue),
            BuiltInType.Float => float.Parse(textValue),
            BuiltInType.Double => double.Parse(textValue),
            BuiltInType.DateTime => DateTime.Parse(textValue).ToUniversalTime(),
            BuiltInType.Guid => Guid.Parse(textValue),
            BuiltInType.String => textValue,
            _ => textValue
        };

    private void OnMonitoredItemNotification(MonitoredItem item, MonitoredItemNotificationEventArgs e)
    {
        foreach (var value in item.DequeueValues())
        {
            MonitoredValueChanged?.Invoke(
                this,
                new MonitoredValueChangedEventArgs(
                    (NodeId)item.StartNodeId,
                    FormatVariant(value.WrappedValue),
                    GetBestTimestamp(value),
                    value.StatusCode.ToString()));
        }
    }

    private static void OnKeepAlive(ISession session, KeepAliveEventArgs e)
    {
        if (ServiceResult.IsBad(e.Status))
        {
            Utils.Trace("OPC UA keep-alive status: {0}", e.Status);
        }
    }

    private void ThrowIfDisconnected()
    {
        if (_session?.Connected != true)
        {
            throw new InvalidOperationException("Connect to an OPC UA server before performing this operation.");
        }
    }
}
