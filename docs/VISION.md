# cruqs — product vision

## What we're building

A **.NET library for CQRS-style apps** where you focus on business logic and aggregates, not plumbing. Commands produce facts (events); aggregates apply them; nested graphs are first-class. The goal is to make CQRS **easy to build with** and **fast enough** for real services via compaction and sane nesting semantics.

## User stories

1. **As an application developer**, I want `Create` / `Update` / `Delete` commands to become typed facts and in-memory state without hand-writing boilerplate CRUD pipelines.
2. **As a domain modeler**, I want **nested aggregates** (`HasOne` / `HasMany`) so parent/child commands route correctly and deletes cascade without corrupting the graph.
3. **As someone running event-sourced loads**, I want **compaction and snapshots** so replaying a long fact stream does not get slower forever — snapshot + tail reload.
4. **As a host author**, I want **Microsoft.Extensions.DependencyInjection**, a Minimal API sample, and a clear path to HTTP endpoints without the core being tied to ASP.NET.
5. **As a maintainer**, I want nesting and compaction covered by tests so “double nested” and cold-load paths **do not break silently**.

## Design commitments

| Area | Intent |
|------|--------|
| **Nesting** | Commands on children go through the root; FK/parent checks; cascade delete; cold-load via persisted root type |
| **Compaction** | `SnapshotFact` + `FactCompactor` MVP; full repository contract in [COMPACTION.md](COMPACTION.md) |
| **Facts on properties** | `[ProducesFact]` spike — e.g. `Deleted` emitted when `Deleted=true` on an Update |
| **Performance** | Compaction for read path; avoid full replay when snapshot exists |

## Getting started

[README.md](../README.md) · Compaction design: [COMPACTION.md](COMPACTION.md)
