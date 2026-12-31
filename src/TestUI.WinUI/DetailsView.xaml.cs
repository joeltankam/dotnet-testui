using System.ComponentModel;

using Microsoft.UI.Xaml;

using TestUI.Presentation;

namespace TestUI.WinUI;

/// <summary>The details of the selected row.</summary>
public sealed partial class DetailsView : WindowPart
{
    /// <summary>Creates the view.</summary>
    public DetailsView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnViewModelChanged()
    {
        Bindings.Update();
        ViewModel.PropertyChanged += OnPropertyChanged;
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SelectedNode))
        {
            Scroll.ChangeView(null, 0, null, disableAnimation: true);
        }
    }

    private void OnTestLinkClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Details.SelectTest.Execute(((FrameworkElement)sender).Tag);
    }
}
