# What a commander changes

Status: built, 2026-12-30, without a screen. The decision is [ADR-0016](../adr/0016-what-a-commander-changes.md). It follows the [forecast of cargo](cargo-forecast.md).

**Goal.** Who commands a port or a fleet has a result that a player can see. Today the leader acts for a vacant post, abilities are only shown, and no rule reads them.

## The rule

Each officer has a fitness for a post, from 1.0 to 20.0, worked out from her abilities. It is built. A scenario now names one fitness at which **nothing changes**, and how much each point away from it counts.

| Post | What it moves | Better than the reference | Worse |
| --- | --- | --- | --- |
| Station | Tonnes of cargo that may leave in a day | More | Fewer |
| Fleet | Fuel that each of its warships takes for a voyage | Less | More |

```json
"fitness": { "fleet": { "tactics": 6, "logistics": 4 }, "station": { "logistics": 8, "administration": 2 }, "effect": { "reference": 100, "station": 20, "fleet": 20, "most": 150 } }
```

- **`reference`** is a fitness in tenths: 100 is 10.0. **`station` and `fleet`** are thousandths for each whole point away from it. **`most`** is the limit in thousandths, up and down.
- **Change = (fitness − reference) × figure, kept within `most`.** A tenth of a point counts a tenth. Everything is counted in whole numbers.
- **Without `effect` nothing changes,** and so in every file of today.
- **A world in which every commander is at the reference is the same world as without the rule.** No loading and no fuel figure moves.
- **A vacant post counts as the reference** unless the scenario says otherwise. The leader acts for it, as today. So a poor commander is worse than none, and a good one better.
- **`vacant`, optional,** is the fitness that an empty post counts with, in tenths like the reference: 60 is 6.0. It goes through the same formula and the same limit. With a low one, almost any officer is better than none. That is a choice of the scenario and not of the rule.
- **Rounded against the player:** loading down, fuel up, for each ship as today. A voyage is whole tonnes before the commander counts, so fuel is rounded up twice: 3,561.16 t is 3,562, and 1.082 times that is 3,855. A port that can load something can always load at least 1.
- **It counts from the minute after the one in which she takes the post,** because posts change hands at the end of a minute. An officer who takes a post at midnight comes too late for the shipments of that midnight. What has sailed keeps its figures, because fuel is taken once, when a ship sails. A stay takes its whole fuel at that moment too, with the way home.
- **If a port has loaded more today than a new commander allows,** nothing more leaves that day. Nothing comes back.
- **Not moved:** the fuel and the speed of the merchant ships, the speed of warships, what a station makes.

## Who knows it

- **Whoever is asked before an order answers with the commander he has heard of.** A leader far away counts with the one of whom she was told. The order itself then finds the one who is there. This holds for offers, stays, previews, the days until a shortage and the forecast of cargo.
- **After the news delay everyone of that government has heard who commands,** also the office of another port, which gets no letter about it. The same holds already for what a station keeps back and what it sends each day. So its forecast is as right as without a delay, only later.
- **The check of a single command,** `Preview(command, office)`, reads the true state and so the real commander, as before this change. The leader's page checks a whole order, which answers with what she has heard.
- **The list of officers for a post** gains the change that each would bring. So the page can say "60 a day, and 2 more with her".
- **The page of a station** shows its loading for the day with the commander that the reader has heard of.
- **Of another government** nobody is told the abilities, so what is said of its ports stays the figure of the scenario. No offer shows a loading of theirs.

## Where it is built

- `Duty` works out a fitness and the change from it. `DutyRules` finds the commander of a station or a fleet, among those the asker has heard of.
- The Economy is told the loading of each station for the moment that is asked. It does not learn who commands. One function in front of it gives that figure to orders, shipments, readings and the look-ahead, so two of them cannot differ.
- `OrderRules.FuelFor` is the one place that asks the fuel of a warship. The change goes in there.

## Saves

**The form does not change.** Who holds a post is saved already, and the change is worked out from it.

Loading checks what the record says. The commander of an earlier day may have left since, so the check cannot always tell what she allowed.

- **Loading of a day:** at most what the best officer that is possible could allow, which is the band of the scenario. Accepted as a known limit: a save altered by hand within that band loads.
- **Fuel of a departure** is not compared with the ship when a save is loaded, today or with this rule. The plan said it was, and that was wrong. Such a check is a change of its own.
- **Without `effect`** the check of the loading is as strict as before.

## Worked examples

All figures are invented: reference 10.0, 20 thousandths for each point, at most 150. A port may load 60 a day. A ship takes 30 for a voyage.

| # | Commander | Port | Ship |
| --- | --- | --- | --- |
| K1 | Nobody, or fitness 10.0 | 60 | 30 |
| K2 | 12.0 | 60 × 1.04 = 62.4: **62** | 30 × 0.96 = 28.8: **29** |
| K3 | 8.0 | 60 × 0.96 = 57.6: **57** | 30 × 1.04 = 31.2: **32** |
| K4 | 20.0: 200 is above the limit | 60 × 1.15: **69** | 30 × 0.85 = 25.5: **26** |
| K5 | 1.0: 180 is above the limit | 60 × 0.85: **51** | 30 × 1.15 = 34.5: **35** |

| # | What happens | Result |
| --- | --- | --- |
| K6 She takes the post at noon | 60 have left in the morning, and she allows 62 | 2 more may leave today |
| K7 She is relieved at noon | 62 have left, and nobody follows her | Nothing more leaves today, `SHIPPING_CAPACITY`. Tomorrow 60 |
| K8 A shipment is held back | 62 a day are due, and she goes | `SailedShort`: 62 set, 60 sent |
| K9 The leader is far away | The port got a new commander an hour ago, the news take six | The offer still counts with the old one. The order counts with the new one |
| K10 She takes a fleet at sea | The ships are under way | They have taken their fuel. The next voyage counts with her |
| K12 An empty post costs something | `vacant` is 60, and nobody is there | 60 × 0.92 = 55.2: **55**, and 30 × 1.08 = 32.4: **33**. An officer of 8.0 is then better than none |
| K11 The world without the block | Any sample | The same campaign to the last byte |

## Tests

- K1 to K10 and K12 one by one, through the public answers and not through the function alone.
- K11, and the neutral point: random campaigns with every officer at the reference are the same as without the block, except for the scenario's own checksum.
- What is asked before an order is what the order finds, in random worlds without a delay. The forecast of cargo is compared the same way as in its own tests, now with commanders that differ.
- With a delay: the office of another port forecasts as without one, once the news are there.
- With a delay: two campaigns that differ only in a change of post that she has not heard of give her the same answers.
- Saves: a campaign with changes of post is saved and loaded at every step. A day above the band is refused.
- The figures at the limits: abilities of 1 and 20, a loading of 1, the greatest amounts, `most` of 0 and of 500.
- A file with a bad block is refused with `FITNESS`: a reference or a `vacant` outside 10 to 200, a figure below 0, `most` below 0 or above 500.

## For whoever writes a scenario

Choose the reference near the average of the officers who hold posts at the start. Then the figures of the world stay about where they are. Leave `vacant` out at first: with it, every empty post moves its port's loading, so measure a year before it is used. A fixed 10.0 in a world whose commanders are all better would give everyone more loading and cheaper voyages at once.

## Not here

Abilities that grow, what a station makes, battles, and any screen.
