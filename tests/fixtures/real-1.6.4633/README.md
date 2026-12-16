# Real-data fixtures (1.6.4633)

Captured from a running RimWorld 1.6.4633 with RimBridge on a copy of a late-game colony (all five DLCs). The `data` part of each response is stored per section. Colonist, player-settlement and faction names are replaced by placeholders and free-form game text is replaced by `[placeholder text]`; shapes, numbers and def names are unchanged. `trade_open.json` is a trade window that was open.

Regenerate: `scripts/sanitize-fixtures.py <raw capture dir> --trade-open <trade.json>`. Golden outputs are refreshed with `UPDATE_GOLDEN=1` when the test suites run.
