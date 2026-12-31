# An order by date

Status: built, 2026-12-30. The decision is [ADR-0017](../adr/0017-orders-that-are-written.md). It follows [what a commander changes](https://github.com/TheTaleOfShipGirls/TheTaleOfShipGirls_Game/pull/91).

**Goal.** Until governments plan for themselves, a scenario can let one of them do one thing on its own: from a day on, as soon as it is allowed. The player opens a port to a friend, and the friend's fleet comes.

## What a scenario says

```json
"orders": [
  { "id": "or-visit", "office": "leader:gov-b", "fromDay": 10, "untilDay": 40,
    "effect": { "module": "Operations", "command": "move-fleet", "values": { "fleet": "fl-b", "from": "st-b1", "to": "st-a2" } } }
]
```

- **`office`** is a leader's. She orders the post that the command belongs to, as in play, so a vacant post does not stop it.
- **`effect`** has the form that the [written events](narrative.md) use for what a choice does.
- **It is tried once after each day closes,** from the close of `fromDay` on. It is **given once:** after it was carried out it is never tried again.
- **`untilDay`, optional,** is the last day on whose close it is tried. After that it has lapsed, and nothing says so. Without it there is no end. A visit meant for the first weeks should not sail in the second year, when a war has begun or the port was opened for another reason.
- **A day on which it is not possible leaves no trace.** No refusal is written, or a year of waiting would fill the record. Nobody is told that it waits.
- **It is carried out in the minute of the close,** after the ships of that minute have landed and before any other order of that minute. From then on it is an order like any other: with a number of its office, in the record, and with news that take their time.
- **Several on one day** are tried in the order of their identifiers, each on what the one before it left. The place in the file means nothing.
- **The rules are asked, and not what the leader has heard.** If a port is opened less than a news delay before midnight, her fleet sails before the word of it can have reached her. That is accepted: a player's order finds the present in the same way.
- **An order that could never be carried out is refused with the file:** no way, no yard, more cargo than the best commander could load in a day, a government without a leader, or a fleet of someone else.
- **All values are texts,** amounts too, as in a written event.
- **Without `orders`** nothing changes. A scenario in which no days close cannot have any.

| `module` | `command` | Values |
| --- | --- | --- |
| Operations | `move-fleet` | `fleet`, `from`, `to` |
| Operations | `stay` | `fleet`, `from`, `waters`, `days` |
| Government | `admit` | `guest` |
| Economy | `send-cargo` | `from`, `to`, `good`, `amount` |
| Economy | `set-shipment` | `from`, `to`, `good`, `amount` |
| Economy | `lay-down` | `station`, `hull`, `fleet` |

## One mechanism for this and for written events

A written event asks for commands too: all effects of a choice are carried out, or none. So there is one part, `WrittenOrders`, with two answers:

1. **`CommandOf(effect)`** turns the plain words into a command, or says that it cannot. This table is its whole content. It is asked when a scenario is loaded, for orders now and for events later.
2. **`TryAll(state, minute, office, effects)`** asks the rules for orders about each effect in turn, on what the ones before it left. If all are allowed it returns the state after them. Otherwise it returns the first code and the state as it was. It works in any minute. That a shipment set at a close sails in the same minute is the business of the orders by date alone. The events have to check the names in their effects when they are loaded, as it is done for orders here.

An order by date is one effect, tried again each day. The default of an event is a list of effects, tried once, and its code is what the event keeps as the reason. An answer of the player is the same with the code shown. **So the events bring their inbox and their conditions, and no second way to carry something out.**

They differ in who is told: an order by date that waits is told to nobody, and a default that failed is told to the office that was asked. That stays with the events.

## What a player may not see

- **A preview never plays a written order,** not of her own government either. A preview plays the next minute, so just before midnight it would show another government's ships leaving.
- No page lists them, and an unanswered offer does not say that somebody waits for it.

## Saves

**One new field, optional:** the identifiers of the orders that were given. It is left out while it is empty, so today's saves stay as they are. The orders themselves belong to what identifies the scenario. A save that names an unknown one, one of a later day, or one twice is refused.

## Worked examples

The order is the one above. News take six hours, and the way takes 30 hours.

| # | What happens | Result |
| --- | --- | --- |
| D1 | `gov-a` has admitted `gov-b` before day 10 | The fleet sails at the close of day 10, once |
| D2 | `gov-a` admits on day 14 at noon | It sails at the close of day 14. No refusal is in the record before |
| D12 | `gov-a` admits on day 41, one day after the last | Nothing sails, then or later, and nothing is written. If she admits on day 40, it still sails at the close of day 40 |
| D3 | `gov-a` admits and ends it again before midnight | Nothing sails, and nothing is written |
| D4 | The port has too little fuel on day 10 and enough on day 12 | It sails at the close of day 12 |
| D5 | The fleet is at sea on day 10 and lands on day 11 | It sails at the close of day 11 |
| D6 | It has sailed and come home | It does not sail again |
| D7 | The other leader looks at the port on day 10 | She hears of the visit as of any other: when it lands, or by news |
| D8 | An order of `gov-a` is previewed in the last minute of day 10 | The answer is the same as without the written order |
| D9 | Saved and loaded in any minute around the close of day 10 | The same campaign to the end |
| D10 | Two effects of which the second is refused | Neither is carried out, and the code is that of the second |
| D11 | A player gives an order for the same fleet in the same minute | The written one goes first, and the player's is refused as `SHIP_COMMITTED`, as for any two orders of one minute |

## Tests

- D1 to D12 one by one. D10 asks `TryAll` itself, because no scenario of today has two effects.
- Each command of the table, from a file to its result. A wrong word, a missing value, an extra value, an amount of 0, an office that is no leader's a day below 1 and a last day before the first are refused with `ORDERS` when the scenario is loaded.
- A world without `orders` gives the same bytes as before.
- Random campaigns with several written orders: each is given at most once, on the first close on which the rules allow it.

## Not here

Orders that repeat, conditions other than what the rules for orders ask, and governments that decide. The first pull request of the war step and the planner of later steps make written orders rarer, but a scenario may keep them.
