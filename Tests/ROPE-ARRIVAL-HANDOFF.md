# Rope arrival handoff

Follow-up to develop-based `62a784c` (first rope4steps/0.8m, second rope6steps/1.2m, first-rope music and second-rope sky).

During rope climbing, only the next map's arrival hold0 is offered to its existing ordinary climb motor. Normal freshness, stability, contact distance and hand restrictions apply. When that motor acquires the arrival hold, the next map resumes without clearing its grip/baseline. The rope releases ownership before any additional rope pull is applied.

The next map is reparented with its world pose preserved. Unearned rope distance is neither credited nor automatically moved. Subsequent ordinary pulling moves both map and prior scenery normally. Music/sky finish the remaining transition using that actual ordinary ascent. Stage progress marks the rope as traversed separately from physical rope ascent.

Evidence under `C6/output/rope-arrival-handoff-20261118/`:

- Real-map replay injects far, stale, future-dated and non-arrival-hold input, then acquires17cm before the rope end. It checks both ropes with opposite hands, unchanged world pose/zero acquisition travel, released rope ownership and a retained5cm ordinary pull.
- Final title185cm/+22cm replay passed both early arrivals (first left hand, second right hand,17cm remaining), both rope checkpoint restores, music/sky continuation and final landing. 691,040 Y-only movement samples included21,491 purple-grip samples (`replay.log`, exit0).
- Normal4/6-step full-rope adapter passed regular/bottom starts, partial relaxation, top regrab and exact0.8/1.2m next-course transition (`full-rope-adapter.log`, exit0).
- Device build/install outcomes are recorded separately after completion.
- No real-hand fix verification or Simulator visual verification is claimed by the automated checks.
