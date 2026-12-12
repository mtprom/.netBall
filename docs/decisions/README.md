# .netBall decision log

Record choices that change how future work should be done. Give each decision a stable ID, date, status, rationale, consequence and evidence. When a decision changes, link the old entry to its replacement. Keep proposed changes in the [plan](../plans/README.md) until decided.

## ADR-001 · One writer per change

**Adopted locally · December 12, 2026**

The lead owns edits and integration. Use independent investigation and fresh review selectively. A shared writer avoids conflicting edits to tests and contracts. The tradeoff is less parallel implementation. The [workflow](../../tools/netball/README.md) limits verification to one repair and reports existing failures. Helper instructions alone cannot enforce read-only access.

## ADR-002 · Deterministic daily selection

**Separate local prototype · December 12, 2026**

The worker can select and publish an edition without a runtime model or mandatory manual approval. Optional editorial controls let a person choose a lead, hold the edition or edit a tagline. Deterministic rules make offline replay possible but limit the kinds of stories recognized. The prototype is outside this branch.

## ADR-003 · Historical claims require scoped evidence

**Editorial rule accepted · December 8, 2026 · Demonstrated offline December 12**

Use free data and state the time span the evidence actually covers. A prior high must precede the featured game and apply to the same player and competition. “Nearly doubled” requires a verified positive baseline and a ratio of at least 1.8 and below 2. Show both numbers. Incomplete evidence can leave a story without a comparison, which avoids overstating a record. The prototype used a fictional example. Live historical verification remains open.
