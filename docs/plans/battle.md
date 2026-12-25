# The inside of the Battle module

Status: plan, 2026-12-25. No code yet. The names of types and calls are proposed to the owner of the campaign's core and not agreed.

**Goal.** Two sides meet, fight for a set time, and one result comes out: who is driven off, what each ship lost, what each side learns. All of it is pure functions over one immutable state, tested alone. Nothing in the game calls it yet: wiring it into the campaign, saves and screens is a later change by another author.

This is the simple version. A battle that plays out minute by minute is meant to replace it later behind the same calls.

## Rules

Whole numbers only. Every division rounds down. The figures in *italics* are data, in `BattleRules`.

| Step | What happens |
| --- | --- |
| Start | The request is checked whole. Both sides see each other at once, by class |
| Ongoing | Until the *length* has passed, or the latest end if that is sooner, nothing changes |
| Fire of a ship | The sum of `damage × base ÷ reload` over her weapons that have salvos and can reach a layer the enemy has ships in, and a *figure* for each aircraft aboard. A ship that sails as part of a convoy has none |
| Strength of a ship | The whole root of `hull points now × fire` |
| Total of a side | The sum of its strengths, times luck. Luck goes from *least* to *most* |
| Driven off | The side with the lower total. Its survivors leave by its exit. Equal totals: nobody leaves |
| Average loss | `ratio = 100 × lower ÷ higher`. The loser's goes from *most*, when hopeless, to *even*, when nearly equal. The winner's goes from 0 to *even*. If neither can fight, nobody loses anything |
| Loss of one ship | That percentage of her full hull points, times something between 0 and 2 by a draw. At 0 hull points she sinks, and her sinking is credited to the enemy's strongest ship |
| Used up | Fuel at cruise for the time, and one salvo for each reload time from every weapon that counted. Never below 0 |
| Ended from outside | `FORCE_END` releases everyone where they are, undamaged, with only the fuel used and no draw |

**Draws** come from the campaign's stream `battle.<id>.hit`, each from 0 to 999, all in the minute of the result: one for each side by identifier, then one for each ship, side by side, by identifier.

**Two outputs.** Records are the truth and are for the campaign only: every sinking, then every release, then the end, numbered from 1 without a gap. News is what one side learns. A side is not told that the enemy left or how badly he was hurt.

## Worked examples, which become the first tests

A battle here lasts 45 minutes, an aircraft counts 700, luck goes from 80.0% to 120.0%, the loser's average from 90% to 50%. **Every number is invented.** Numbers such as 420 → 54 are hull points.

| Example | Input | Result |
| --- | --- | --- |
| B1 Two fleets | North: a heavy ship of 840 and an escort of 150. South: a cruiser of 420 and an escort of 150. Draws 450, 520, 300, 640, 820, 280 | Totals 4,660 and 3,207. South loses 63% on average, north 34%. The cruiser is sunk and south's escort leaves with 98. North keeps 669 and 85 |
| B2 An even fight | Two escorts of 150 a side. Draws 500, 500, 200, 700, 980, 400 | 1,608 each. Nobody leaves: `QUIET`. 120, 45, 3 and 90 are left |
| B3 No escort | A cruiser meets two cargo ships of 120 with cargo. Draws 500, 500, 350, 730, 310 | The cruiser is unhurt. One cargo ship is sunk with her cargo, the other leaves with 54 and hers |
| B4 Against the odds | A cruiser of 420 against escorts of 150, 150 and 100. Draws 40, 960, 610, 520, 150, 700 | 2,378 against 2,265 before luck, 1,940 against 2,681 after it. The cruiser leaves with 103 |
| B5 Under water | A submarine of 90 against a cruiser and an escort. Draws 300, 600, 500, 810, 450 | Only the escort can reach her: the cruiser counts 0 and fires nothing. The submarine leaves with 37 |
| B6 Aircraft | A carrier of 600 with 24 aircraft against a heavy ship of 840. Draws 500, 500, 900, 620 | 3,559 against 3,952. The carrier leaves with 17 and all 24 aircraft |

The results come from a calculator written apart from this code.

## Tests besides

- Every refusal, alone and together with others. A refused call changes neither the battles nor the draws.
- One call to the end, or one for each minute with the state taken apart and restored between, gives the same records, news and draws.
- Ships, sides, exits and weapons given in another order give the same result.
- In a few thousand random battles against the calculator, every ship ends in exactly one record, and none returns with more hull points, fuel or salvos than she brought.
- News names no enemy ship and none of the enemy's hull points, and does not say that he left.
- `FORCE_END` before, at and after the minute of the result. A battle cut short by its latest end. A change given twice.

## Decisions to confirm

- **The whole request from the start.** It carries sensors, armour, doctrine and more that this version checks or ignores. The later version needs them, and then the campaign does not have to change for it.
- **`IBattleDraws` in Contracts.** A module may not name another, so the campaign hands its random streams in behind an interface, as Operations is given `ISeaRoutes`.
- **A battle that has ended leaves the module.** Advancing it again is `UNKNOWN_BATTLE`. The campaign gives every battle a new identifier.
- **Which kind of ship may be in which layer is data** in `BattleRules`, so that the code names no kind.

## Left out

Who holds the water afterwards, landings, what a sinking means for an officer, applying the records to hulls, reinforcements and new orders during a battle (`RESERVED_CHANGE_KIND`), weather, range, detection, and everything outside the module.
