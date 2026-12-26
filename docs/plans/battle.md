# The inside of the Battle module

Status: built, 2026-12-25, and not yet called by the game. The names of types and calls were agreed with the owner of the campaign's core before any rule was written.

**Goal.** Two sides meet, fight for a set time, and one result comes out: who is driven off, what each ship lost, what each side learns. All of it is pure functions over one immutable state, tested alone. Nothing in the game calls it yet: wiring it into the campaign, saves and screens is a later change by another author.

This is the simple version. A battle that plays out minute by minute is meant to replace it later behind the same calls.

## Rules

Whole numbers only. Every division rounds down. The figures in *italics* are data, in `BattleRules`.

| Step | What happens |
| --- | --- |
| Start | The request is checked whole. Both sides see each other at once, by class |
| Ongoing | Until the *length* has passed, or the latest end if that is sooner, nothing changes |
| Fire of a ship | The sum of `damage × base ÷ reload` over her weapons that have salvos and can reach a layer the enemy has ships in, and a *figure* for each aircraft aboard, if the enemy has something in a *layer aircraft can reach*. A ship that sails as part of a convoy has none |
| Strength of a ship | The whole root of `hull points now × fire` |
| Total of a side | The sum of its strengths, times luck. Luck goes from *least* to *most* |
| Driven off | The side with the lower total. Its survivors leave by its exit. Equal totals: nobody leaves |
| Average loss | `ratio = 100 × lower ÷ higher`. The loser's goes from *most*, when hopeless, to *even*, when nearly equal. The winner's goes from 0 to *even*. If neither can fight, nobody loses anything |
| Loss of one ship | That percentage of her full hull points, times something between 0 and 2 by a draw, the one spread that is not data. At 0 hull points she sinks, and her sinking is credited to the enemy's strongest ship |
| Guns ashore | Anything whose two speeds are 0. It fights like a ship, but never leaves and never sinks. Beaten, it is *silenced*: released where it is with 0 hull points. That happens when its side has the lower total, whatever the draw, or when its own loss takes its last hull point |
| Used up | Fuel at cruise for the time, and one salvo for each reload time from every weapon that counted. Never below 0 |
| Ended from outside | `FORCE_END` releases everyone where they are, undamaged, with only the fuel used and no draw |

**Draws** come from the campaign's stream `battle.<id>.hit`, each from 0 to 999, all in the minute of the result: one for each side by identifier, then one for each ship, side by side, by identifier.

**Two outputs.** Records are the truth and are for the campaign only: every sinking, then every release, then the end, numbered from 1 without a gap. News is what one side learns. A side is not told that the enemy left or how badly he was hurt.

## Worked examples, which become the first tests

A battle here lasts 45 minutes, an aircraft counts 700, luck goes from 80.0% to 120.0%, the loser's average from 90% to 50%. **Every number is invented.** Numbers such as 420 → 54 are hull points.

| Example | Input | Result |
| --- | --- | --- |
| B1 Two fleets | North: a heavy ship of 840 and an escort of 150. South: a cruiser of 420 and an escort of 150. Draws 450, 520, 300, 640, 820, 280 | Totals 4,766 and 3,207. South loses 64% on average, north 33%. The cruiser is sunk and south's escort leaves with 97. North keeps 674 and 87 |
| B2 An even fight | Two escorts of 150 a side. Draws 500, 500, 200, 700, 980, 400 | 1,608 each. Nobody leaves: `QUIET`. 120, 45, 3 and 90 are left |
| B3 No escort | A cruiser meets two cargo ships of 120 with cargo. Draws 500, 500, 350, 730, 310 | The cruiser is unhurt. One cargo ship is sunk with her cargo, the other leaves with 54 and hers |
| B4 Against the odds | A cruiser of 420 against escorts of 150, 150 and 100. Draws 40, 960, 610, 520, 150, 700 | 2,378 against 2,265 before luck, 1,940 against 2,681 after it. The cruiser leaves with 103 |
| B5 Under water | A submarine of 90 against a cruiser and an escort. Draws 300, 600, 500, 810, 450 | Only the escort can reach her: the cruiser counts 0 and fires nothing. The submarine leaves with 37 |
| B6 Aircraft | A carrier of 600 with 24 aircraft against a heavy ship of 840. Draws 500, 500, 850, 620 | 3,559 against 4,060. The carrier leaves with 29 and all 24 aircraft |
| B7 Guns alone | A cruiser of 420 and an escort of 150 against three batteries of 200, and no ship. Draws 480, 510, 350, 420, 260, 610, 130 | 3,156 against 3,903. The ships are driven off with 250 and 77. The guns keep 159, 103 and 180 |
| B8 Guns beaten | A heavy ship of 840 and a cruiser of 420 against a battery and an escort. Draws 530, 470, 410, 290, 150, 380 | 6,515 against 2,074. The escort leaves with 62. The battery is silenced: 0, released where it is, not sunk |

The results come from a calculator written apart from this code.

## Tests besides

- Every refusal, and several at once. A refused call changes neither the battles nor the draws.
- One call to the end, or one for each minute with the state taken apart and restored between, gives the same records, news and draws.
- Ships, sides, exits and weapons given in another order give the same result.
- In 3,000 random battles every ship ends in exactly one record, and none returns with more hull points, fuel or salvos than she brought.
- News holds no identifier of an enemy ship, in a contact or anywhere else, and does not say that he left.
- Guns ashore on the weaker and the stronger side, after a tie and after a forced end. Only what has both speeds at 0 cannot sink.
- `FORCE_END` before, at and after the minute of the result. A battle cut short by its latest end. A change given twice.

## Decisions

- **The whole request from the start.** It carries sensors, armour, doctrine and more that this version checks or ignores. The later version needs them, and then the campaign does not have to change for it.
- **`IBattleDraws` in Contracts.** A module may not name another, so the campaign hands its random streams in behind an interface, as Operations is given `ISeaRoutes`.
- **A battle that has ended leaves the module.** Advancing it again is `UNKNOWN_BATTLE`. The campaign gives every battle a new identifier.
- **Which kind of ship may be in which layer is data** in `BattleRules`, and so are the layers aircraft can reach. The code names no kind and no layer. Three words are fixed, because the campaign and the battle have to mean the same by them: the role `convoy`, and `aircraft` and `bomb` as what sank a ship.
- **What cannot move is known by its speeds**, not by a kind or a new field, so the request did not change for guns ashore.
- **Guns of a beaten side are silenced whatever they lost.** Otherwise a battle against guns alone could end with both sides there, and the campaign could not tell that the attacker had won.

## For the wiring

- `Engagements.Open` and `Engagements.Restore` make the state. A save has to hold every `Engagement` in `Running`: the request, the minute and the number of the last change.
- Records that hold lists or dictionaries compare them by reference. Compare their parts, not a request, condition or result with `==`.
- Advance from wake to wake or straight to the latest end: the result is the same. The random streams that come back belong into the same change as the records.
- No stream of an ended battle is drawn from again, because its identifier is never used again. The campaign can forget the positions of `battle.<id>.hit`, so that a save does not grow with every battle.
- `Remaining` replaces a ship's condition. Nothing is to be subtracted.
- The time in news is when it happened. Who reads it, and when, is decided outside.
- A contact is a number for each side, from 1, by the order of the enemy's identifiers.
- A side whose enemy was driven off reads `NOT_KNOWN`, and `QUIET` only when both sides are still there. Whoever knows this rule can tell the two apart, so a screen should word both with care.
- An exit has to lie in the area, like a ship. An earlier contact has to name a ship of the battle.
- A request has at most 1,000 weapons a ship, and 100,000 for a ship's hull points, aircraft, salvos, burn a minute, and a weapon's damage and base. More is `FIGURE_RANGE`. A missing part is `REQUEST_INCOMPLETE`, another version of the rules `RULES_VERSION`.
- `Restore` throws for a battle that could not be running, and for one of another `RulesVersion`. The game keeps no old rules: a save with an older rules version is refused as a whole, before `Restore` is called. So whoever changes the battle's rules must also raise the save's rules number.
- `LastChange` is always 0 in this version, because the first change ends a battle.
- Weapons that share a group each use its salvos.
- Losses are drawn for a whole side. So in a mixed force a submarine can be lost to an enemy whose weapons or aircraft reach only the ships beside her.

## Guns ashore: what the campaign has to pass

One unit for each major station, on its holder's side.

| Field | Value |
| --- | --- |
| `Id` | Not the name of a ship. It can come back as the one credited with a sinking |
| `Kind`, `Layer` | A kind of their own, which `BattleRules.Layers` allows in that layer. Use the layer of surface ships. Torpedoes count against them there. A layer that nothing can reach does not protect them: they are silenced with their side if it is beaten because of a ship beside them |
| `Class` | What the enemy reads in his contact, so a word for guns and not for a ship |
| `Speed` | Both 0. **Every ship needs at least one above 0**, a crippled one too, or she cannot sink |
| `Burn`, `Fuel` | 0 |
| `HullPoints`, `Weapons`, `Salvos` | More than 0 hull points, with weapons and salvos, or they do not fight. Silenced guns are left out of the next battle until they are whole again: 0 is refused |
| `Behaviour.Role` | Anything but `convoy` |
| `Cargo` | None |
| The side | Its exit as always, even if it has only guns |

What comes back:

- Always `UnitReleased` with no exit, never `UnitSunk`. `Remaining.HullPoints` of 0 means silenced.
- Silenced guns do not count as still there. A side with nothing else left reads `OWN_FORCE_GONE`, and the battle ends as `SIDE_ABSENT`, or as `MAX_END` at the latest end.
- The enemy is not told that he silenced them. If a report should say so, the campaign has to word it from the record.
- Guns that are still firing count as there. Whether they alone hold the water, and when silenced ones are whole again, is the campaign's to decide.

## Left out

Who holds the water afterwards, landings, what a sinking means for an officer, applying the records to hulls, reinforcements and new orders during a battle (`RESERVED_CHANGE_KIND`), weather, range, detection, and everything outside the module.
