namespace TestUI.WinUI;

/// <summary>The page that is shown while nothing is open.</summary>
public sealed partial class StartView : WindowPart
{
    /// <summary>Creates the page.</summary>
    public StartView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnViewModelChanged()
    {
        Bindings.Update();
    }
}
