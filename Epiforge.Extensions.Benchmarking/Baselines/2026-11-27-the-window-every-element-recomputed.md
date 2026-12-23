# The window every element recomputed

*2026-11-27 — `TickingWindowBenchmarks`, against Expressions 7.1.7*

## The question

An application filters slices by comparing each against a window built from its clock: from the start of today to the start of tomorrow, today being the clock's time truncated to its day. The window reads nothing of the slice, so it moves only at midnight, but the clock announces every second, and on the fast path each slice's observation subscribed to the clock and recomputed the window itself. The application measured one tick at 7.7 ms with 800 slices across 80 views and 678 ms with 8,000 across 800.

A part of a lambda observed directly which reads nothing of the argument and can change is now observed once for every observation of that lambda, as the graph observes the node it caches for that part, and an observation is evaluated again only when the part's value changes. Every such part reached outside the operands the lambda defers is observed in one shared observation, so an element is subscribed and told once however many it reads; one reached only inside such an operand is observed alone, when an evaluation first reaches it. An element still pins what a part reads through something which cannot announce, and elements share only what they pinned alike.

The question is what a tick costs a filtered query when the window stays and when it moves, at two sizes, so that the shape shows.

## One tick

The predicate is composed as the application composes one, every function an invocation of a small lambda over its arguments' expressions. The 1,000 and 10,000 slices are spread over thirty days. A still tick moves the clock a second within its day; a moving tick moves it a day, which moves the window and changes the membership of two days' slices. The two-ends arm passes the window's ends to the comparison as two arguments rather than one value, so each slice reads two shared parts which a moving tick moves together. The control ticks a clock nothing observes. The clock announces two properties, each changing and changed, per tick.

| arm | 7.1.7 | current | | 7.1.7 | current |
|---|---:|---:|---:|---:|---:|
| still tick, 1,000 | 15,405.96 ns | **27.52 ns** | **0.0018x** | 0 B | 32 B |
| still tick, 10,000 | 213,214.32 ns | **28.35 ns** | **0.00013x** | 0 B | 32 B |
| moving tick, 1,000 | 19,771.35 ns | 18,681.94 ns | 0.94x | 0 B | 32 B |
| moving tick, 10,000 | 296,422.59 ns | 250,265.46 ns | 0.84x | 0 B | 32 B |
| moving tick, two ends, 10,000 | 288,275.72 ns | 248,292.05 ns | 0.86x | 0 B | 120 B |
| control, clock unobserved | 11.15 ns | 10.91 ns | 0.98x | 0 B | 0 B |

**A tick which leaves the window where it was no longer grows with the elements**: 13.8x from 1,000 to 10,000 on 7.1.7, 1.03x now, and 16.6 ns above the unobserved clock at either size. That is the shared window evaluated once and found unchanged.

**A tick which moves the window evaluates each element once, and costs 0.84x to 0.94x what it did.** Every element is still evaluated, as it must be, but the clock's second property no longer walks an attachment per element to find none wanting it, which is the likeliest account of the saving and was not measured apart. The two-ends arm costs what the one-value arm costs, so an element reading two shared parts is told once and evaluated once.

**What it costs: every evaluation of a shared part allocates its value boxed**, 32 bytes for the window and 120 for the two ends observed together, where 7.1.7 allocated nothing on a tick. The shared observation is compiled to return an object, so that one generic instantiation serves every type a part can have without generating code at run time; comparing before boxing would need a delegate typed for each part. The still ticks allocate the same 32 bytes, because the window is evaluated, and boxed, before it is compared.

## Predictions against outcome

- Still ticks on the change within 0.7x–1.3x between the two sizes and under 1 μs: 1.03x, 27.5 and 28.4 ns.
- Still ticks on 7.1.7 8x–16x between the two sizes: 13.8x.
- Moving ticks on the change 0.7x–1.1x of 7.1.7: 0.84x–0.94x.
- Allocation 0 B on 7.1.7 and 32 B, or 120 B for two ends, on the change: as predicted.
- Control equal across the jobs: 0.98x, within one another's error.

## What was not measured

Construction was measured only in a sandbox probe, which put the change 5 to 7 bytes per element lighter for a window read once or twice; nothing on this machine. A bound which moves every second, such as "ended within the last hour", still evaluates every element every tick, since its value changes every tick.
