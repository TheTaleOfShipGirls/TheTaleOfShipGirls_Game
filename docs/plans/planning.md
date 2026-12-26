# The inside of the Planning module

Status: a plan, 2026-12-26. The names of types and calls are proposed to the owner of the campaign's core and not agreed yet. No rule is written before that.

**Goal.** A government that no player runs decides once a day what to order: fuel for its stations, escorts for its convoys, and one attack when it is at war. It reads only what it has been told. All of it is one pure function, tested alone. Nothing in the game calls it yet: wiring it into the campaign and a replay is a later change by another author.

This is the thinnest form: a short list of fixed rules, no strategy and no character.

## What goes in and what comes out

- **In:** a briefing, which is a plain record of what the government knows on one day. It has its own stations with their fuel and reserve, its own fleets and ships, foreign stations, enemy ships it has seen, each with the day it was learned, and the orders it has already given. Besides that, the rule's figures and the distances of the map, which are no secret.
- **Out:** proposals in the order in which they should be given. Each names the office that gives the order and has one line that says why. A replay can print a decision from that alone.
- The module keeps no state, draws no random number and sees nothing of the campaign.

## Rules

Whole numbers only. The figures in *italics* are data.

| Rule | What happens |
| --- | --- |
| Needs fuel | A station whose stock and fuel on the way together are below the *low mark*, a percentage of its reserve |
| Can give | What a station has above its own low mark, less what is already promised to convoys that have not sailed |
| Convoy | At most one a day for each station in need, the emptiest first in proportion to its reserve. It comes from the nearest own station that can give the *least cargo*, and fills up to the *full mark*, but carries no more than the *most cargo* |
| Escort | The weakest free ship at the source that may escort and can reach the destination. Without one the convoy goes alone, and the reason says so |
| Defence of a zone | The guns of every enemy station known there, and every enemy ship seen there in the last *few days*. Only governments at war count |
| Free fleet | All its ships are free, at one station, and none was just taken as an escort |
| Attack | At war only, one a day. Fleets are tried from the strongest down. The target is the weakest zone in reach, if the fleet has a *percentage* of its defence, and if no fleet is already sent there. The fleet is ordered to stay for some *days* |
| Ties | The nearer station, then the identifier by its characters |

## Worked examples, which become the first tests

The low mark is 150% of the reserve and the full mark 300%. A cargo is 100 to 900 t. An attack needs 130% of the defence, a sighting counts for 4 days, a stay is 7 days. **Every number is invented.**

| Example | Input, on day 12 | Result |
| --- | --- | --- |
| P1 A base runs low | A base has 300 t and a reserve of 400. One port 40 miles away has 500 t and a reserve of 300, another at 60 miles has 2,000 and 300. Two free ships of 40 and 70 lie at the second | The nearer port could give only 50 t. 900 t come from the other, with the ship of 40 |
| P2 Help is on the way | The same, and 400 t are already at sea for the base | Nothing: 700 t is above its low mark of 600 |
| P3 Two need the same source | Bases with 300 and 100 t, both with a reserve of 400. One port can give 1,000 t. No ship is free | First 900 t to the base with 100, then 100 t to the other. Both go alone |
| P4 An attack | At war. A fleet of 500 reaches one enemy station, with guns of 200 and a ship of 150 seen on day 10 | It is sent there for 7 days: 455 are needed |
| P5 Too strong | The ship seen has 250. A second fleet of 300 reaches another station, with guns of 100 | The first zone needs 585. The second fleet goes to the other station, which needs 130 |
| P6 An old sighting | As P5, but the ship was seen on day 7 | It no longer counts. The first fleet goes to the first station |

## Tests besides

- **Blindness.** In a small invented world, an enemy ship that nobody has seen is moved or made stronger, and the choice stays the same. One that was seen does change it.
- The same knowledge in another order, or under another language of the computer, gives the same proposals and the same text.
- Every refusal of a briefing that makes no sense, and several at once. Impossible figures of the rule throw.
- In random briefings no station gives below its low mark, no ship or fleet is used twice, and no proposal names something that is not in the briefing.

## Left out

Landings after a won battle, defence against an attack, other goods than fuel, a convoy to or from another government, diplomacy, building, an escort for a convoy that already waits, and everything outside the module.
