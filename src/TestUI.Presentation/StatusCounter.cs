using CommunityToolkit.Mvvm.ComponentModel;

using TestUI.Contracts;

namespace TestUI.Presentation;

/// <summary>A counter above the tree, which also filters it.</summary>
public sealed class StatusCounter : ObservableObject
{
    private readonly Action _onFilterChanged;
    private int _count;
    private bool _isActive;

    internal StatusCounter(TestStatus status, Action onFilterChanged)
    {
        Status = status;
        _onFilterChanged = onFilterChanged;
    }

    /// <summary>Status that is counted.</summary>
    public TestStatus Status { get; }

    /// <summary>Name of the status.</summary>
    public string Label => StatusText.Get(Status);

    /// <summary>Number of tests.</summary>
    public int Count
    {
        get => _count;
        internal set
        {
            if (SetProperty(ref _count, value))
            {
                OnPropertyChanged(nameof(AccessibleName));
                OnPropertyChanged(nameof(IsVisible));
            }
        }
    }

    /// <summary>Whether the counter is worth showing.</summary>
    public bool IsVisible => Count > 0 || IsActive;

    /// <summary>Whether the tree shows only this status, together with the other active counters.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (SetProperty(ref _isActive, value))
            {
                OnPropertyChanged(nameof(IsVisible));
                _onFilterChanged();
            }
        }
    }

    /// <summary>What a screen reader announces.</summary>
    public string AccessibleName => $"{Count} {Label}";
}
