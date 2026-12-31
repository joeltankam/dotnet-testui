using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

using TestUI.Contracts;

namespace TestUI.Desktop;

/// <summary>Shows a test status with a shape and a color.</summary>
internal sealed class StatusIcon : TemplatedControl
{
    public static readonly StyledProperty<TestStatus> StatusProperty = AvaloniaProperty.Register<StatusIcon, TestStatus>(nameof(Status));

    public TestStatus Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == StatusProperty)
        {
            var (before, after) = change.GetOldAndNewValue<TestStatus>();
            PseudoClasses.Set(GetPseudoClass(before), false);
            PseudoClasses.Set(GetPseudoClass(after), true);
        }
    }

    private static string GetPseudoClass(TestStatus status)
    {
        return status switch
        {
            TestStatus.Pending => ":pending",
            TestStatus.Running => ":running",
            TestStatus.Passed => ":passed",
            TestStatus.Failed => ":failed",
            TestStatus.Skipped => ":skipped",
            TestStatus.Aborted => ":aborted",
            TestStatus.Inconclusive => ":inconclusive",
            _ => ":notrun",
        };
    }
}
