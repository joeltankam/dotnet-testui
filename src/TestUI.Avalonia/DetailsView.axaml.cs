using System.ComponentModel;

using Avalonia.Controls;

using TestUI.Presentation;

namespace TestUI.Desktop;

/// <summary>The details of the selected row.</summary>
internal sealed partial class DetailsView : UserControl
{
    public DetailsView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.PropertyChanged += OnPropertyChanged;
        }
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SelectedNode))
        {
            Scroll.ScrollToHome();
        }
    }
}
