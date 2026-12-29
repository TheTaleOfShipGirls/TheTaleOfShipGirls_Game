# The cargo of each day

Status: proposed, 2026-12-28. Nothing is built.

**Goal.** A leader sees what her merchant ships carry, without a line for each sailing.

The core keeps an event for each cargo that sails or lands. In a world of about a hundred stations a leader gets well over a thousand such reports in 30 days, and next to them everything else is lost. Today no page shows any of them.

## What she sees

A fifth list beside the map, **Cargo** (`C`), in a scenario of the player's own whose file has an economy.

| Step | Shows |
| --- | --- |
| The list | One row for each day of which reports are kept, the newest first |
| **Open** on a day | Its page: one line for each route on which something sailed, then one for each on which something landed |

```
Cargo
  Day 12    3 cargoes sailed, 2 landed
  Day 11    3 cargoes sailed, 1 landed, 1 by order

Day 12
  Sailed    Amber Quay to Saltmere: Steel 5 t, Supplies 12 t. Due Day 14 · 00:00
            Saltmere to Amber Quay: Iron 8 t. Due Day 14 · 00:00
  Landed    Amber Quay at Saltmere: Steel 5 t, Supplies 12 t
```

- **A sailing that an office ordered has a line of its own** and says so. Only standing shipments are gathered.
- **Several cargoes of one route on one day** are one line with their number and the sum of each good.
- **Shortages stay where they are:** the line of news, the mark in **Stations** and the station's page.
- **What a foreign port has left is never written,** because the report does not say it.

## Choices

- **Days first, and routes in them.** The request was one line for each route and day. With 60 routes and 30 days that is 1,800 rows, more than the reports. A row for each day keeps the list as long as the days that are kept.
- **No line opens further.** All goods that a station sends to another on one day by standing shipment are one cargo. So the line of a route already is the single sailing, except where several were ordered, and those have lines of their own.
- **A list, not an inbox.** The scenario run has neither inbox nor journal, and nothing here waits for an answer. The convoy sample has no economy and does not get the list.
- **What she was told, on the day it happened.** A report that comes later is added to its own day.

## How it will be proven

| Criterion | Check |
| --- | --- |
| Each cargo she was told of is counted once | Unit test: sums of the pages against the reports, for all leaders of an invented scenario |
| A sailing by order is not gathered | Unit test with one |
| Foreign ports | Unit test with a shipment each way between two nations |
| The list stays short | Unit test: after 60 days with about a hundred ports there are no more rows than days |
| Mouse, keys, and every text fits | The window check |
| The clock keeps up while the list is open | Measured at the owner's size, written in the pull request |

## Not here

Cargo on its way on a station's page, orders for shipments, a graph, and the same list in a run with orders.
