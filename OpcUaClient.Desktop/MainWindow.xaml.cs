using System.Windows;
using System.Windows.Controls;
using OpcUaClient.Desktop.Models;
using OpcUaClient.Desktop.Services;
using OpcUaClient.Desktop.ViewModels;

namespace OpcUaClient.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel(new OpcUaClientService());
        DataContext = _viewModel;
    }

    private void TreeViewItem_Expanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem { DataContext: OpcNodeModel node })
        {
            _viewModel.LoadChildrenCommand.Execute(node);
        }
    }
}
