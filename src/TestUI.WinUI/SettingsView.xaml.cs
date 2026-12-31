namespace TestUI.WinUI;

/// <summary>The settings page.</summary>
public sealed partial class SettingsView : WindowPart
{
    /// <summary>Creates the page.</summary>
    public SettingsView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnViewModelChanged()
    {
        Bindings.Update();
    }
}
