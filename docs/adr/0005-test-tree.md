# 5. One flat, shared test tree

Status: accepted

## Context

The window shows one tree with every test and its live result. It must stay responsive with 50,000 tests while thousands of results arrive. Each UI framework has its own tree control, with different performance and behavior, and Avalonia's virtualized one is commercial.

## Decision

Presentation computes the tree and exposes only its visible rows, as a flat list. A row knows its depth and whether it is expanded. Both apps show the rows in a virtualized list.

Counters are kept on every node and updated by difference from the changed test up to the root.

## Consequences

- Filtering, grouping, expansion and counters are written and tested once.
- Views must provide what a tree control would: indentation, arrow keys and accessibility information.
