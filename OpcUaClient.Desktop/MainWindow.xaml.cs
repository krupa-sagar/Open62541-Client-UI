using System.Windows;
using System.Windows.Controls;
using OpcUaClient.Desktop.Models;
using OpcUaClient.Desktop.ViewModels;

namespace OpcUaClient.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
    }

    private void TagsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not DataGrid dataGrid)
        {
            return;
        }

        _viewModel.ReplaceSelectedTags(dataGrid.SelectedItems.OfType<MonitoredTagModel>());
    }
}
