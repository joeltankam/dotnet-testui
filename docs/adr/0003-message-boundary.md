# 3. Separate the UI and the engine with serializable messages

Status: accepted

## Context

There are two user interfaces now, and there may be others later: a native macOS app, a web page, an editor extension. Some could not load .NET code. Running the engine as a separate process from the start would solve this, but adds startup time, process management and failure cases before anyone needs them.

## Decision

The engine runs inside the app. The UI reaches it only through `IEngineConnection`: it sends commands and reads one ordered stream of events. Commands and events are plain records that can be serialized, in their own project.

## Consequences

- Moving the engine to its own process means writing a new `IEngineConnection`, nothing else.
- A test runs the engine through JSON, so a message that cannot be serialized fails the build.
- The UI cannot call the engine and wait for a return value. It sends a command and reacts to an event.
