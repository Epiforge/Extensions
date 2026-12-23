# The casts a substitution added

*2026-11-27 — `TickingWindowBenchmarks`, against Expressions 7.1.8*

## The question

An application passes every predicate through `SubstituteMethods` before observing it, swapping its interface query methods for its own implementations, and on 7.1.8 its clock window was still computed by every element on every tick. Substitution cast what each call is made on to the type declaring the substitution, and cast every argument, identity casts included. The analyzer had no rule for a cast, so a cast of something captured looked like a part reading nothing of the argument which can change, and was shared; a call made on it whose value is disposed of then could not be held, and the whole lambda shared nothing.

A cast which invokes nothing and keeps the object it casts, being identity or between reference types, is now fixed where what it casts is; a shared part is as invariant to the analyzer as what it stands for; and `SubstituteMethods` casts only what a call cannot be made on as it is, and no argument.

The question is what a tick costs a filtered query whose predicate has been substituted, against 7.1.8, and whether the shapes 7.1.8 already shared moved.

## One tick

The arms are those of 2026-11-27's window baseline, at 1,000 and 10,000 slices over thirty days. The substituted arms also require of each slice a disposable query opened through an interface on a captured core (`slice => core.Open(slice).Included`, combined with the window comparison by a non-short-circuiting and), and observe the predicate after substituting the core's own `Open` for the interface's.

| arm | 7.1.8 | current | | 7.1.8 | current |
|---|---:|---:|---:|---:|---:|
| still tick, substituted, 10,000 | 287,444.38 ns | **27.99 ns** | **0.0001x** | 0 B | 32 B |
| moving tick, substituted, 10,000 | 385,474.73 ns | **315,864.01 ns** | **0.82x** | 0 B | 32 B |
| still tick, 1,000 | 26.71 ns | 27.25 ns | 1.02x | 32 B | 32 B |
| still tick, 10,000 | 27.22 ns | 27.08 ns | 0.99x | 32 B | 32 B |
| moving tick, 1,000 | 18,732.03 ns | 18,486.83 ns | 0.99x | 32 B | 32 B |
| moving tick, 10,000 | 254,152.28 ns | 248,415.55 ns | 0.98x | 32 B | 32 B |
| moving tick, two ends, 10,000 | 251,684.84 ns | 250,355.04 ns | 0.99x | 120 B | 120 B |
| control, clock unobserved | 10.99 ns | 10.67 ns | 0.97x | 0 B | 0 B |

**A substituted predicate now shares its window**: a still tick at 10,000 went from 287.4 μs, every slice evaluating the window again, to 28.0 ns, 1.03x the unsubstituted still tick. **A moving tick costs 0.82x**, every slice being evaluated once from the shared window rather than computing the window itself.

**The shapes 7.1.8 already shared did not move**: 0.97x to 1.02x, allocation equal. Every lambda the Expressions suite compiles was found eligible or not alike with the old and the new rule in a sandbox check, so no shape changed mechanism.

**What it costs: the boxed shared value**, 32 bytes per tick, as on every shared window, where 7.1.8 allocated nothing on this shape because it shared nothing.

## Predictions against outcome

- Substituted still tick on 7.1.8 between 150 and 450 μs: 287.4 μs.
- Substituted still tick on the change under 1 μs and within 0.7x–1.3x of the unsubstituted one: 28.0 ns, 1.03x.
- 32 B against 0 B on it: as predicted.
- Substituted moving tick 0.7x–1.1x of 7.1.8: 0.82x.
- Existing arms 0.9x–1.1x, allocation unchanged: 0.97x–1.02x, unchanged.
- Control equal across the jobs: 0.97x.

## What was not measured

Construction and compilation: the analyzer now also takes a cast as a subscription source and resolves it once per observation, which may change the bytes per element of a shape reading a member through a cast; no arm has such a shape.
