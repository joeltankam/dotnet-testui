using System.Xml;

using Microsoft.VisualStudio.TestPlatform.ObjectModel.DataCollection;

using TestUI.Shared;

namespace TestUI.Collector;

/// <summary>Reports started tests to TestUI, which loggers do not see. VSTest finds it by the name of its file, which must end with Collector.dll.</summary>
[DataCollectorFriendlyName("testui")]
[DataCollectorTypeUri("datacollector://testui")]
public sealed class LiveDataCollector : DataCollector
{
    private LiveEventSender? _sender;

    /// <inheritdoc />
    public override void Initialize(
        XmlElement? configurationElement,
        DataCollectionEvents events,
        DataCollectionSink dataSink,
        DataCollectionLogger logger,
        DataCollectionEnvironmentContext? environmentContext)
    {
        var sender = _sender = new LiveEventSender();
        events.TestHostLaunched += (_, launched) => sender.Send(new LiveEvent { Kind = LiveEventKind.ProcessStarted, Number = launched.TestHostProcessId });
        events.TestCaseStart += (_, started) =>
        {
            if (started.TestElement is not null)
            {
                sender.Send(LiveEventSender.Describe(LiveEventKind.Started, started.TestElement));
            }
        };
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        _sender?.Dispose();
        base.Dispose(disposing);
    }
}
