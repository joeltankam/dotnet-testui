using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using TestUI.Presentation;

namespace TestUI.WinUI;

/// <summary>A part of the window. All parts show the same view model.</summary>
public partial class WindowPart : UserControl
{
    /// <summary>Identifies <see cref="ViewModel"/>.</summary>
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(MainViewModel),
        typeof(WindowPart),
        new PropertyMetadata(null, (sender, _) => ((WindowPart)sender).OnViewModelChanged()));

    /// <summary>View model of the window. The window sets it once, before the part is shown.</summary>
    public MainViewModel ViewModel
    {
        get => (MainViewModel)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <summary>Connects the bindings of the part.</summary>
    protected virtual void OnViewModelChanged()
    {
    }
}
