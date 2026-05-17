using System.Windows;
using System.Windows.Controls;

namespace OpcUaClient.Desktop.Behaviors;

public static class TreeViewSelectedItemBehavior
{
    public static readonly DependencyProperty SelectedItemProperty = DependencyProperty.RegisterAttached(
        "SelectedItem",
        typeof(object),
        typeof(TreeViewSelectedItemBehavior),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedItemChanged));

    public static object? GetSelectedItem(DependencyObject obj) => obj.GetValue(SelectedItemProperty);

    public static void SetSelectedItem(DependencyObject obj, object? value) => obj.SetValue(SelectedItemProperty, value);

    private static void OnSelectedItemChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        if (dependencyObject is not TreeView treeView)
        {
            return;
        }

        treeView.SelectedItemChanged -= OnTreeViewSelectedItemChanged;
        treeView.SelectedItemChanged += OnTreeViewSelectedItemChanged;
    }

    private static void OnTreeViewSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (sender is TreeView treeView)
        {
            SetSelectedItem(treeView, e.NewValue);
        }
    }
}
