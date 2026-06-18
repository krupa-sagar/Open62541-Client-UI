using System.Collections.ObjectModel;
using Opc.Ua;

namespace OpcUaClient.Desktop.Models;

public sealed class OpcNodeModel
{
    public OpcNodeModel(
        NodeId nodeId,
        ExpandedNodeId expandedNodeId,
        QualifiedName browseName,
        LocalizedText displayName,
        NodeClass nodeClass,
        bool mayHaveChildren,
        string stationName = "")
    {
        NodeId = nodeId;
        ExpandedNodeId = expandedNodeId;
        BrowseName = browseName;
        DisplayName = displayName;
        NodeClass = nodeClass;
        MayHaveChildren = mayHaveChildren;
        StationName = stationName;

        if (mayHaveChildren)
        {
            Children.Add(Placeholder);
        }
    }

    public static OpcNodeModel Placeholder { get; } = new(
        NodeId.Null,
        ExpandedNodeId.Null,
        QualifiedName.Null,
        "Loading...",
        NodeClass.Unspecified,
        false);

    public NodeId NodeId { get; }

    public ExpandedNodeId ExpandedNodeId { get; }

    public QualifiedName BrowseName { get; }

    public LocalizedText DisplayName { get; }

    public NodeClass NodeClass { get; }

    public bool MayHaveChildren { get; }

    public string StationName { get; }

    public bool ChildrenLoaded { get; set; }

    public ObservableCollection<OpcNodeModel> Children { get; } = [];

    public string Icon => NodeClass switch
    {
        NodeClass.Object => "O",
        NodeClass.Variable => "V",
        NodeClass.Method => "M",
        _ => "F"
    };

    public override string ToString() => DisplayName.Text ?? BrowseName.Name;
}
