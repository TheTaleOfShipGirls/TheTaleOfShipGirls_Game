# The inside of the Planning module

Status: built, 2026-12-26, and not yet called by the game. The names of types and calls were agreed with the owner of the campaign's core before any rule was written.

**Goal.** A government that no player runs decides once a day what to order: fuel for its stations, escorts for its convoys, and, when it is at war, one attack a day and a landing where it holds the waters. It reads only what it has been told. All of it is one pure function, tested alone. Nothing in the game calls it yet: wiring it into the campaign and a replay is a later change by another author.

This is the thinnest form: a short list of fixed rules, no strategy and no character.

## What goes in and what comes out

- **In:** a briefing, which is a plain record of what the government knows on one day. It has its own stations with their fuel and reserve, its own fleets and ships, foreign stations, enemy ships it has seen, each with the day it was learned, and the orders it has already given. Besides that, the rule's figures and the distances of the map, which are no secret.
- **Out:** proposals in the order in which they should be given. Each names the office that gives the order and has one line that says why. A replay can print a decision from that alone.
- The module keeps no state, draws no random number and sees nothing of the campaign.

## Rules

Whole numbers only. The figures in *italics* are data.

| Rule | What happens |
| --- | --- |
| Needs fuel | A station whose stock and fuel on the way together, less what it has promised to convoys that have not sailed, are below the *low mark*, a percentage of its reserve |
| Can give | What a station has above its own *full mark*, less what is already promised to convoys that have not sailed. If it could give down to its low mark, two stations would send each other the same fuel, day after day |
| Convoy | At most one a day for each station in need, the emptiest first in proportion to its reserve. It fills up to the *full mark*, but carries no more than the *most cargo* and no less than the *least cargo* |
| Source | The nearest own station that can give all of that cargo. If none can, the one that can give most, if it is the least cargo. Otherwise a near station with a small income would send a little every day and keep a full depot away |
| Escort | The weakest free ship at the source that may escort and can reach the destination. Her fleet's office orders the convoy. Without one it goes alone, the office of the source station orders it, and the reason says so |
| Below the reserve | A station below its reserve may also be helped in another way, if that brings it more: the giver keeps only its low mark, and the convoy fills the other up to its low mark |
| Return | A free ship that is not where the most of her fleet's free strength lies goes there, if she can reach it. A voyage leaves an escort where it ends, and a scattered fleet could never attack |
| Defence of a zone | The guns of every enemy station known there, and every enemy ship seen there in the last *few days*. Only governments at war with us count. Guns count however old the news of them is, because guns ashore stay where they are, and the reason names the day of the oldest news. If the guns of one enemy station there are unknown, the zone is not attacked |
| Free fleet | All its ships are free, at one station, and none was just taken as an escort |
| Attack | At war only, one a day. Fleets are tried from the strongest down. The target is the weakest zone in reach, if the fleet has a *percentage* of its defence, and if no fleet is already sent there or holds it. The fleet is ordered to stay for some *days* |
| Landing | In a zone that our side holds, so its guns are beaten, one landing at a time, at the first enemy station by identifier. The fleet that stays there longest orders it, and only if its stay is longer than a *landing takes*. It stays meanwhile, and a zone lost ends the landing by the campaign's rules. A stay has to be at least two days longer than a landing, because a fleet arrives between two decisions |
| Order | Convoys, the neediest station first, then returns by fleet and ship, then landings by the identifier of the zone, then the attack. A ship does one thing a day, and a fleet that attacks or holds a zone nothing else |
| Marks | Rounded up to whole tonnes, and the strength needed for an attack likewise |
| Ties | The nearer station, then the identifier by its characters |

## Worked examples, which become the first tests

The clock shows day 12 as the first minute of a day whose number is 11, because it counts from 1 and the briefing from 0. The low mark is 150% of the reserve and the full mark 300%. A cargo is 100 to 900 t. An attack needs 130% of the defence, a sighting counts for 4 days, a stay is 7 days, a landing takes 5. **Every number is invented.**

| Example | Input, on day 12 | Result |
| --- | --- | --- |
| P1 A base runs low | A base has 300 t on the clock's day 12 and a reserve of 400. One port 40 miles away has 950 t and a reserve of 300, another at 60 miles has 2,000 and 300. Two free ships of 40 and 70 lie at the second | The nearer port could give only 50 t. 900 t come from the other, with the ship of 40 |
| P2 Help is on the way | The same, and 400 t are already at sea for the base | Nothing: 700 t is above its low mark of 600 |
| P3 Two need the same source | Bases with 300 and 100 t, both with a reserve of 400. One port can give 1,000 t. No ship is free | First 900 t to the base with 100, then 300 t to the other, up to its low mark of 600, because it is below its reserve. Both go alone |
| P4 An attack | At war. A fleet of 500 reaches one enemy station, with guns of 200 and a ship of 150 seen on day 10 | It is sent there for 7 days: 455 are needed |
| P5 Too strong | The ship seen has 250. A second fleet of 300 reaches another station, with guns of 100 | The first zone needs 585. The second fleet goes to the other station, which needs 130 |
| P6 An old sighting | As P5, but the ship was seen on day 7 | It no longer counts. The first fleet goes to the first station |
| P7 A landing | The first fleet holds the waters of an enemy station and stays 6 more days | It orders a landing there |
| P8 Too late | The same with 5 more days | Nothing. The zone is not attacked again either |

## Tests besides

- **Blindness.** In a small invented world, an enemy ship that nobody has seen is moved or made stronger, and the choice stays the same. One that was seen does change it.
- The same knowledge in another order, or under another language of the computer, gives the same proposals and the same text.
- Every refusal of a briefing that makes no sense, and several at once. Impossible figures of the rule throw.
- Sixty days in a row in a small world: two stations never send each other the same fuel, a base with voyages of two days does not run dry beside a full depot, not even if a nearer station has a small income, a station below its reserve gets what others can give above their low mark, and a fleet that escorts comes together again and attacks.
- In random briefings no station gives below its full mark, or below its low mark to one under its reserve, no ship or fleet is used twice, and no proposal names something that is not in the briefing.

## For the wiring

- `Planner.Decide` is the one call. Once a day for each government or office is meant, but the module does not check that.
- A day in a briefing is the minute divided by 1,440, rounded down. The reasons show days as the clock does, one higher.
- To play one office, fill the briefing with what that office was told, and keep only the proposals that carry its name. The others still take their share, so what the office does then depends on the same knowledge alone.
- Leave out what is not known: a station without a known stock, or a ship nobody has told of. Only unknown guns are written down, as null.
- A station in an order that is on the map and not in the briefing is not counted. One that is not on the map is `UNKNOWN_STATION`.
- A fleet that attacks or holds a zone has to be among the fleets, and one that holds has to have a ship. One that lost all of its ships is left out of `Holding`. Every name follows the rule for all names of the game, `PlainText.IsName`, or the briefing is refused, mostly with `UNREADABLE_NAME`. A station or fleet in an order only has to match a known one, so there it is `UNKNOWN_STATION` or `UNKNOWN_FLEET`. A second attack by one fleet and a convoy from a station to itself are refused too.
- `EscortReach` is for one voyage, `AttackReach` for the way out, the stay and the way back. The campaign works out both, with the fuel a ship can get.
- A pair of stations without a distance counts as out of reach.
- A proposal can still be refused when it is given, for example because two take fuel from one station. Nothing has to be told to the module: the next day's briefing shows it.
- Compare two proposals with `==`. A briefing or a result holds lists, which compare by reference.
- `Holding` lists our fleets that stay in waters our side holds, with the whole days left. A landing ends before its fleet goes home, so staying needs no further order. For a second station there, the fleet usually has to come again.

## Known limits

- **A small fleet can settle where it last escorted.** The place with the most of her fleet's free strength counts as its home. With two equal ships, the second can follow the first. Then most convoys go alone. They can still attack from there. A home for each fleet, given by the campaign, would end this.
- **Steady escort duty can keep a fleet from attacking.** If a base needs a convoy nearly every day, there is always a ship of the fleet away, and only a whole fleet attacks. A fleet that never escorts, because its ships may not, does not have this problem.
- A station whose use is higher than one *most cargo* a day still runs dry, because it gets one convoy a day.
- **Long voyages.** The rules know miles, not days. A station runs dry if its low mark is less than it uses during one voyage, even beside a full depot, so reserves have to be set with the voyage in mind. And a far source that can give all goes before a near one that can give almost all. With voyages of one or two days neither matters much. With ten days it means about ten dry days for a station that starts empty.
- A ship without a way to her fleet does not go back. Since ships sail over several routes (ADR-0013), a way can pass a third station.

## Left out

Defence against an attack, other goods than fuel, a convoy to or from another government, diplomacy, building, an escort for a convoy that already waits, and everything outside the module.
