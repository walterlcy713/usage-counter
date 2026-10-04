# Wayfinder tracker (local markdown)

This repo has no hosted issue tracker yet, so wayfinding lives here.

- **Map**: [`map.md`](map.md) — the one issue labelled `wayfinder:map`.
- **Tickets**: `tickets/NNN-slug.md` — child issues of the map. The `NNN` is the ticket id.

## Ticket frontmatter

```yaml
id: 003
title: <the ticket's name — refer to it by this>
labels: [wayfinder:research]   # one of research | prototype | grilling | task
parent: map
status: open                    # open | closed
assignee:                       # empty = unclaimed; set it before any work (the claim)
blocked_by: []                  # ids of tickets that must close first
```

## Operations

- **Frontier**: tickets with `status: open`, empty `assignee`, and every `blocked_by` id closed.
- **Claim**: set `assignee` before starting work.
- **Resolve**: append a `## Resolution` section (the resolution comment), set `status: closed`, add a one-line pointer under the map's *Decisions so far*.
- **Assets** (research notes, prototypes) are linked from the ticket, not pasted in. Research findings land in `docs/research/` on a `research/<name>` branch.
