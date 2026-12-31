using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace TestUI.Presentation;

/// <summary>One of several choices that exclude each other, for a menu.</summary>
public sealed class MenuOption : ObservableObject
{
    private bool _isSelected;

    internal MenuOption(string label, Action select)
    {
        Label = label;
        Select = new RelayCommand(select);
    }

    /// <summary>Name of the choice.</summary>
    public string Label { get; }

    /// <summary>Whether it is the current choice.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Makes it the current choice.</summary>
    public IRelayCommand Select { get; }
}
