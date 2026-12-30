# What needs a leader now

Status: built, 2026-12-29. Two questions that a window may ask the campaign. Nothing new is saved and no rule changes.

**Goal.** A page can show in one row what is wrong and can be acted on, and a few numbers that say how a nation stands, without reading every station itself.

## Alerts

`Campaign.Alerts(office, days)` gives one list, in this order:

| Kind | Means | Within the kind |
| --- | --- | --- |
| `ShortNow` | A station lacks a good, as far as the office has heard | The longest shortage first |
| `ShortSoon` | It will lack one within so many days | The nearest day first |
| `NotSailed` | A standing shipment from there sent nothing at the last midnight, with the code of the reason | By station |
| `SailedShort` | One sent less than it was set to: both amounts, and the reason for the rest. See [the forecast](cargo-forecast.md) | By station |
| `ShipFinished` | A yard has finished a hull, and the office heard of it in the last 1,440 minutes | The newest first |

- **Each has its station.** A good, a day, a receiver, a code, and the ship and her class follow where they fit.
- **It says only what the office may read already:** the troubles and the reasons of `Read`, the days of `ShortDays`, and its own reports. So it can never tell more than the pages do.
- **A good is named once for a station.** What is short now is not said to be short soon.
- **A day that is past can be `ShortSoon`.** Where news take time, a leader can count that a station has run short before she hears it. It becomes `ShortNow` with the news.
- **A works or a yard that waits is no alert.** It stands on the station's page.
- **The office of a station may ask too,** for its own station. Anyone else gets an empty list.
- **Nothing remembers what was seen.** A window that lets a player put an alert away keeps that itself.

## Overview

`Campaign.Overview(office)` gives, for all stations of a leader's government and as far as her office has heard:

- how many stations there are, and in how many of them something is short,
- how many standing shipments were due at the last midnight she has heard of, and how many of them sailed,
- her ships, and how many are at sea,
- for each good: the stock, what is made and used a day, what the works take and put out a day, and the oldest day that one of these stocks is from.

Null for anyone but a leader's office.

- **In the port where she is, the leader reads the present,** as on its page. So two stations can count for different midnights.
- **A shipment that sent a part has sailed.** One that was set after that midnight was not due yet. Cargo sent by an order is not counted. One that did not sail and has been ended since is not counted any more, as its alert is gone too.
- **If a day writes so many records that the limit of 30,000 cuts the last midnight away,** the shipments that sailed then are not counted, and the alert of a new ship can end early. The densest world measured so far writes 30,000 in about two weeks.
- **A ship is at sea until the office hears that she arrived,** and in port until it hears that she sailed. If the leader is in a port, she sees who is there.

## When to ask

After a midnight, after news, and after an order of hers. In between only the last hours of a finished ship run out. A window should keep the answer and not ask for each picture. `figures leader` of the command line lets each leader ask for both, together and once, at each midnight: at 96 stations with 290 standing shipments, for seven governments and for one that holds everything. With a scenario file in place of the checkout it does the same there, and nobody gives an order. Both take milliseconds for one of seven and tens of them for the one, too much for each picture.

## Worked examples

With `samples/supply.json`, whose figures are invented.

| Example | Input | Result |
| --- | --- | --- |
| A1 Short now | A port closed a day without enough supplies | `ShortNow`, the port, supplies, since that day. It is gone after the close of a day with enough |
| A2 Short soon | A port uses 7 supplies a day, gets none and begins with 80 | 11 days take 77, so the 12th closes short. Asked at the start with 12 days it is in the list, with 11 it is not |
| A3 Did not sail | A shipment of supplies whose sender keeps all back | `NotSailed` after the first midnight, with `CARGO_RESERVE` and the receiver. It is gone when the shipment is ended |
| A4 A new ship | A hull is finished in the close of day 9, minute 12,960. News take 360 minutes | In the leader's list from minute 13,320 to 14,759, with the ship's name |
| A5 News take time | A1 with news of 360 minutes | The leader's list changes 360 minutes after the port's own |
| A6 Not for others | A fleet's post, a person, an unknown name | An empty list, and no overview |
| A7 The overview | Two stations, one short, two shipments of which one kept its goods back, five ships of which one sails | 2 stations, 1 in need, 1 of 2 sailed, 1 of 5 ships at sea |
| A8 A part sailed | A shipment of 5 of which 3 were there | Counts as sailed, and no alert |

## Tests besides

- In random plays, with and without a delay, every alert is compared with the readings, the days and the reports it comes from, and the ships at sea with the last move that the leader has read of.
- Asking changes nothing: the checksum before and after is the same.
