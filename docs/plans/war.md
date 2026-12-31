# War: battles for a sea zone, and the landing that takes a station

Status: planned 2026-12-30. **A is built,** see [what became different](#what-became-different-in-a). Nothing of B to E is. Step 5 of the plan for a thin and complete game.

**Goal.** Two governments go to war. A fleet that was ordered to stay in enemy waters fights whoever stays there. The one that is left holds the sea zone, stops the enemy's cargo in it, and can land and take a station. Every order is carried out or refused with its reason, everything survives a reload, and each office hears only what it can know.

The [battle](battle.md) itself is built. This is the wiring around it. A scenario without wars plays exactly as today, to the same checksums.

**In the simple version:** ships fight only where they were ordered to stay. Nobody meets at sea, convoys do not fight, ships in port are safe, and damage is not repaired.

## Five pull requests, each leaves a game that runs

| # | What | Done when |
| --- | --- | --- |
| A | **War by date.** `wars[]`, the zone of each station, the class of each ship, names for new ships. Between enemies no new cargo and no use of stations | W1, W2, W14. A war starts, cargo between the two stops, and nobody fights yet |
| B | **Battle.** Who meets, the request, the result: hull points, sinkings, officers lost, the beaten side sails home, guns ashore. Who holds a zone | W3 to W6. Zones change hands, and that has no effect yet |
| C | **A held zone closes its ports.** Lost cargo, shipments that wait, and who hears when | W7, W8 |
| D | **Who holds a station can change.** Only a move of the fact from the scenario into the state. No rule changes | All checksums of today, and a test world in which a station changes hands by hand |
| E | **The landing.** Its order, five days, and all that happens to a station that falls | W9, W10. A whole war can be played |

D is alone because many places ask who holds a station, and today the answer never changes. It can be built before C, beside B. **E is the large one.**

Before A, these land: the forecast of cargo and what a commander changes, which are in, then [orders by date](https://github.com/TheTaleOfShipGirls/TheTaleOfShipGirls_Game/pull/95) and [fast questions in a large world](https://github.com/TheTaleOfShipGirls/TheTaleOfShipGirls_Game/pull/98). Battles ask more questions about ships, not fewer.

## What a scenario says

All optional and only in version 3. What a war needs is checked at loading, in one sentence for each mistake.

| Field | Meaning |
| --- | --- |
| `wars[]`: `sides` (two governments), `day` | At the start of this day they are at war. There is no order for war or peace yet, and no end. A scenario with a war and a leader aboard a ship is refused with `LEADER_ABOARD` |
| `zone` on a station | The sea zone of its waters. Needed for every station as soon as there is a war. The rules cannot read the map file, so the scenario says it, and the check of a world with a map compares the two |
| `class` on a ship | A key of `battle.classes`. Needed for every ship of a scenario with a war |
| `battle` in a hull class of the economy | The same key, for ships that a yard finishes |
| `battle` | `rules` (the figures of the outcome), `classes`, `weapons`, `guns` (the station classes that have them, and their figures), `landingDays`, `latestEnd`. No figure is in the code |
| `shipNames[]` of a government | The names for ships its yards finish, in this order. When they run out, a ship is named as today |

A ship's speed and use of fuel stay her own. Everything else in a battle comes from her class.

## Rules

**Who meets.** A fleet is there from the minute it arrives in the waters until the minute it leaves. Two enemies there, or an enemy and guns ashore that still fire, begin a battle. That can be when one arrives, when a battle before it has ended, and when a war begins and both lie there already. All ships of the two governments that stay in the zone are in it, whatever fleet they belong to. One battle at a time in a zone: with more enemies the first pair by identifier fights, then the next. Whoever arrives during a battle waits for the next one.

**What comes out.** The records of the battle are applied and nothing is worked out twice.

| Record | What happens |
| --- | --- |
| A ship released by an exit | She sails to the port where her stay began, at the pace of the slowest of those who leave. The fuel was paid when she sailed |
| A ship released where she is | Stays on, with the hull points she has left |
| Both sides still there | The side that came last goes home, by identifier if they came in the same minute. So two enemies never lie side by side |
| A ship sunk | She is gone. Her officer dies, and her posts are vacant. A promise by her is missed with an outside cause, so nobody thinks less of her. One to her is closed and not judged. Her open letters close without a default. Her friends trust the leader who chose the sailing less by 6, or the commander of the fleet by 3 if she did, see [friends](#who-are-the-friends-of-a-lost-officer). If that commander is lost too, nothing moves |
| Guns with 0 hull points | Silent until no enemy warship stays in the zone. Then they are whole |

**Who holds a zone.** Nobody at the start. A government holds it if it has warships staying there, has an interest there (a station of its own, or one of an enemy), and no enemy has ships or firing guns there. If two could, the present holder keeps it, else the first to come. When the last of the ships of the holder leaves, nobody holds it, or whoever else could. During a battle nothing changes.

**A port is closed** while an enemy of its holder holds its zone. No cargo sails from it or to it: `ZONE_HELD_BY_ENEMY`. What arrives there is lost. **Warships may sail from it and to it,** or nobody could win the zone back. A shipment that is set waits and goes on by itself. A zone that a route only passes makes no difference.

**The waters of the own port** are 0 miles away, so there the rules above mean: whoever is released by an exit or goes home docks in the same minute, and is safe. A fleet defends its port by staying in these waters, also while the port is closed.

**Losing there still costs the defender,** and only the way home is spared:

- Ships are sunk in the battle itself, before anybody docks, and hull points are gone for good.
- The attacker holds the zone. The port is closed for cargo for as long as she does, and she can land.
- The rest of the stay is lost with the fuel that was taken for all of it. Going out again takes the fuel of a whole stay again, from a port that gets none.
- The guns stay silent while an enemy is there. Whoever goes out again fights alone and with the hull points she has left.

What costs nothing in ships is to stay in port. Its price is the zone, and then the station.

**A port that has become an enemy's.** Whoever docks in one leaves at once for her nearest own station, by miles and then by identifier. No fuel is charged, and nobody meets her on the way. It is one rule for all of these: a ship that lies there when the war begins or the station falls, one that is on her way there then, and a fleet that comes back from a stay that began there. If no way leads to an own station she stays, and an order to sail to any port that a route leads to is refused with `NO_STATION`.

**What a commander changes** has no part in a battle in this version: abilities count for cargo and fuel only. A war still moves it. When an officer dies, her port or fleet counts with a vacant post from the next minute on, and so does a station that fell. Fuel that a fleet took when it sailed is not counted again.

**Orders by date** are how the other side acts before anybody plans for it. Their table gains `stay` with B, and `land` with E: one line each. So a scenario can send an enemy fleet into a zone on a day, and a war can be played against somebody. Five rules follow:

- A war that starts on a day has started before the orders of the midnight at which that day begins are tried. No fleet sails to a port that became an enemy's in that minute.
- `fromDay` is the close of a day, and the `day` of a war is its start. So the first orders of a war that begins on day 30 have `fromDay` 29.
- An order is given once. An enemy that comes in three waves is three orders. `land` is tried at each close until the zone is held, and is due five days after that close. Stays end before landings in the same minute, so the stay needs six days at least.
- `admit` for an enemy is refused with `AT_WAR`, for a written order and for a player.
- An order for a station that has another holder now is not possible for the one who lost it. It leaves no trace, as on any other such day. The check at loading asks who holds the station at the start.

**The landing.** `LandAt(Fleet, Station)` and `CancelLanding(Fleet, Station)`, from the fleet's office or by the leader's instruction. Refused in this order: `UNKNOWN_FLEET`, `UNKNOWN_STATION`, `NOT_STAYING`, `NOT_AT_WAR`, `ZONE_NOT_HELD`, `LANDING_UNDER_WAY`. It ends without result the minute the zone is lost. If a battle runs when it is due, it waits for the result. A recall during a battle is refused: `IN_BATTLE`.

**When the station falls,** all in one minute:

- The station answers to the new holder. Its post is vacant.
- Its stocks change hands whole. The hull in its yard is lost.
- Its own shipments end. Those of others to it wait while the two are at war.
- Cargo that is on its way there is lost on arrival.
- Ships in its port leave, and so do those that dock there later, by the rule for a port that has become an enemy's.
- A leader who is there is at her nearest own station 3 days later, whatever the distance. Without one she stays.
- A research project that would pay out there goes on, and pays out at the nearest station of the same government. Without one it pays nothing.
- Its guns are whole at once and fight for the new holder.

## The order within one minute

| Phase today | What it gains |
| --- | --- |
| Completion | First battles end, then ships and cargo arrive and stays end, then enemies who meet begin a battle, then landings that are due |
| Day end, orders | The day closes, then orders act, as today |
| After the orders | Enemies meet once more, because a recall may have changed who is there |
| Shipments and later | As today |

Two consequences. Cargo that arrives in the minute a battle ends still goes by the old holder. And a ship that comes home in the last minute of a day is in port before that day closes.

## Chance

- Each battle draws from the campaign's own seeded source, from a stream of its own: `battle.<zone and minute>.hit`. The battle asks through `IBattleDraws`, and an adapter in the campaign answers. The positions that come back are part of the same change as the result.
- So the same save and the same orders give the same battle, and a battle in one zone cannot change the luck of another.
- Its position is forgotten when the battle ends, because its name is never used again.
- **A trial must not show the result beforehand.** The check of an order and the forecast play a copy of the campaign, with the same source. In a trial a battle therefore starts and never ends, and a forecast that depends on it says "not known". The campaign already knows that it is a trial, because a trial plays no order by date either. This is the rule most easily forgotten, so it gets a test that compares two seeds: every answer to a player has to be the same.

## Who hears what, and when

The delay is the scenario's one news delay. "At once" is the minute it happens.

| What happened | At once | After the delay |
| --- | --- | --- |
| War begins | Everyone. Both sides know the day | |
| A battle begins, with the classes of the enemy ships that are seen | The offices of the fleets in it. For guns, the office of their station | Their leader |
| Enemy warships come to a zone to stay, with their classes | Every office with a station there, with or without guns | Its leader |
| Its end, as this side saw it: own losses, own hull points, enemy ships seen to sink | The same | Their leader. The friends of an officer who died |
| Who holds a zone | The new holder's fleets, the one before, and every office with a station there | Their leaders. Nobody else is told |
| A port closes, opens or falls | Every office with a station in that zone | Every other office |
| Cargo is lost on arrival | The office of that port | Its leader, and the leader of the sender |
| A landing begins, ends or is lost | The fleet that lands, and the office of the station | Both leaders |

- **No side is told that the enemy left or how badly he was hurt.** The [battle](battle.md) gives each side its own news, and only these are passed on.
- **The sender decides by what it has heard.** An order to a port that closed an hour ago is accepted, and its cargo is lost. A refusal would tell what nobody has told. So a daily shipment loses what is at sea and at most one more.
- **What a shipment did not send is known already.** A closed port is one more reason beside too little stock and too little loading, with the same day, amount and alert.
- **The forecast of a cargo** counts a port as closed from the news of it on, and for as long as nothing else is heard.
- **What a page says about supply follows the same news.** Cargo counts as under way until its loss is heard, and a port that is heard to be closed sends and receives nothing in the days until a shortage.

## What a save gains

The number of the form stays 6 and the rules stay 7, as long as a world without war plays as before. Every field is optional and left out when empty, so older saves load. A build from before refuses a save that has one of them.

| PR | Fields |
| --- | --- |
| A | One field in the facts of an event: the other side of a war. Wars themselves come from the scenario and the clock |
| B | Hull points of a damaged ship. Battles that run: zone, start, sides and ships. For each zone its holder. Silenced guns. Since when a ship is there is in her stay already |
| C | For cargo at sea, which government held each of the two ports when it sailed |
| D | Who holds a station, only where it is not the one in the scenario |
| E | Landings that run: zone, station, government, due |

A sunk ship is taken out of the fleet, and a list of the names of sunk ships stays, so that no name is given twice. **All of this is in the state and not only in the record,** because old days are cut and go to the archive, and no rule reads them. That holds for the day a zone was won and for the names already given, too.

**D and E touch one more check:** a save says which office set a reserve or a shipment, and is refused if it is not that of the station's holder. After a station has fallen, what the one before set has to be ended or allowed. All new kinds of events come after the present ones.

## What the screens will need

Each comes with the PR that makes it true, as a question an office asks and is answered by what it has heard.

| Question | Answer | PR |
| --- | --- | --- |
| Our enemies | Governments, since which day | A |
| A ship | Her class, hull points now and undamaged | A, B |
| Battles of this office | Zone, begun, ended, own ships with hull points before and after, own losses with their officers, enemy ships seen and seen to sink, how it ended for us | B |
| A zone | Its holder, or "not known", with the day of that news. Its ports, and which are closed | B, C |
| The check before a stay | The guns in that zone that would fire, also those of another port than the one named, and the hull points of the ships that would go | B |
| The same | Whether the days are enough for a landing. Fewer are allowed | E |
| The check before a landing | The refusal, or the day it would be done | E |
| Landings | Our own, with their day. Those on our stations that we heard of | E |
| What needs the leader now | New lines: a battle was lost, a port is closed, a landing on our station, a station fell | B, C, E |

## What became different in B

B is three pull requests. The first has the battle and what comes out of it. The [second and the third](#what-the-second-and-the-third-pull-request-of-b-hold) have the rest.

| Planned | Built |
| --- | --- |
| Every world with a war has a `battle` block | One without it is allowed, and nobody fights in it. So worlds and saves of A stay as they are |
| `latestEnd`, `landingDays` | `latestEndMinutes`, and `area`, because a battle needs one. `landingDays` comes with E, which reads it |
| A save holds the whole request of a battle | It holds the zone, the start, both sides and the ships. The rest follows from the scenario and the state, because nothing in them changes while a battle lasts |
| A promise by a lost officer is missed with an outside cause | Only leaders and offices promise, and no leader is aboard in a war. What was promised to her lapses |
| Of two sides who hold out, the one that came last goes home | The same, and guns that still fire count as first. Otherwise a fleet would lie beside them and fight again in the same minute |
| Guns are whole when no enemy warship stays | The same, so guns that hold out are whole at once: whoever came has gone home |
| Home at the pace of the slowest of those who leave | Home takes as long as the way out did, as after a recall. So whoever sailed out with a slower ship that was sunk is no faster on the way back |

Six things the plan did not say:

- **A stay cannot end during a battle.** A ship whose days are over then leaves in the minute it ends. She is home later than she was to be, and nobody is blamed for what she misses.
- **A new battle needs no news.** If a third side lies there too, or one comes in the minute of the end, the next battle begins in that same minute, with the hull points that are left.
- **A leader without news counts on what was ordered.** For her, a ship in an unheard battle stays and sails home as planned, a sunk one is still there with her officer and her post, and one that docked early is still out. In the port where the leader is, she sees who lies there.
- **A leader who has heard only of the start** cannot call the fleet back, and knows no end.
- **A leader's picture of a ship begins with the last move she has heard of.** Some orders she hears of at once, such as her own and a recall. From that move on she counts on what was ordered, and whatever the ship did after it is news to come. A move that she has heard of says nothing of hull points or of a loss. Whoever is in the port where a ship lies sees what she has left. She does not remember it: after she has left, or the ship has, she reads what she had heard until the news come.
- **What a lost officer waited for is kept in the record** until everyone has heard of the loss, however few days are kept.

### What the second and the third pull request of B hold

The second lets the other side act and says who won. The third has what a loss costs among people, and what helps to decide.

| # | What | Done when |
| --- | --- | --- |
| Second | Who holds a zone, with the news of it. `stay` by date. Enemy warships that come to a zone are told to its stations. What a zone looks like, as an answer to an office | W11, and "East holds the sound" in W3 and W12. A holder has no effect yet |
| Third | Trust among friends. The check before a stay, with the guns that would fire. The list of an office's battles. "A battle was lost" among what needs the leader. Zones compared with a map. A pass with another implementation of the battle. A year of a large world with a war | The cases below, and the measurement |

**The second in detail**

- **A holder is worked out after enemies who meet have begun their battle,** so at the end of the Completion phase and once more after the orders. A zone in which a battle runs keeps the holder it had.
- **To hold needs three things in every minute:** warships that stay, an interest (a station of its own in the zone, or one of an enemy), and no enemy with ships or firing guns there. If two could, the present holder keeps it, else the first to come, and by identifier if they came in the same minute.
- **The holder loses the zone with the last of its ships,** also when their days are over. So a port is closed only as long as an enemy pays for the stay.
- **Which ships came first is in their stays,** so a save needs no more than the holder.
- **A save gains** the holder of each zone, left out while nobody holds any, and a new kind of event at the end of the list.
- **Whoever has not heard reads the holder she last heard of,** or "not known" if she never heard. That is asked by an office and answered from its news.
- **Built as planned, with three things to know.** All fleets of the new holder and of the one before, the stations in the zone and all their leaders are told. A fleet hears wherever it is: one that lost the zone can be in port again in that minute, or sunk. An enemy that lies in a zone when a war begins is told to its stations in that minute. A government at peace can hold a zone too, if it has a station there and its ships stay.
- **While a battle lasts the holder stays,** even if its own ships have left in the meantime.
- **`stay` by date** is one more line in the table of orders by date. Nobody has to admit the fleet to waters, and no page of the other side tells of it before the ships are seen.

### Who are the friends of a lost officer

The officers of the same government whose ships were in her fleet in the minute she was sunk, and who are not lost themselves. A scenario needs no list. Named pairs can come later and would be added to these.

- Each of them judges when the news reaches her. If she is lost before that, nothing moves.
- The leader chose the sailing, or was shown the plan and did not answer: 6 less towards the leader.
- The commander of the fleet sailed by her own order, and the leader was never shown it: 3 less towards the commander, and nothing towards the leader.
- An order to stay in the waters of the own port counts as a sailing, as in W12 and W13. Whoever gave it answers for the loss.
- Nobody judges herself, and nothing moves towards an officer who is lost.
- Each loss counts, within the limits of 0 and 100.

| A fleet of A, who commands it, B and C. All trust with 50 | After the news |
| --- | --- |
| B is sunk, by the leader's order or her silence | A and C trust the leader with 44 |
| B is sunk, A sailed by her own order | C trusts A with 47. Everybody trusts the leader with 50 |
| A is sunk on her own order | Nothing moves |
| B and C are sunk, by the leader's order | A trusts the leader with 38 |

## What became different in A

| Planned | Built |
| --- | --- |
| A save gains nothing | The event that tells of a war names two governments, and no event had room for the second. It has a field `against` now |
| Any day | From day 2. On day 1 there is no close of a day before it, and the record begins in minute 1 |
| The key of a ship's class is one of `battle.classes` | There is no `battle` block before B, so a class is any name until then. B will refuse names that the block does not have |
| The check of a world with a map compares the zones | Comes with B, the first PR that reads a zone |
| Everyone hears of a war | Every office of a station, a fleet and a leader, with whoever holds it. An officer without a post has no such report |

Four things the plan did not say:

- **A war to come is no secret of the rules, but no answer tells of it.** Forecasts and checks count a port as open until the war begins, also in the minute before.
- **A ship that leaves an enemy's port has an order,** of her fleet's own office and marked as decided by the computer. If the post is vacant it is the leader's instruction. So every rule about a voyage holds for her, and her fleet's office counts on with the next number.
- **A leader without news counts on what everyone knows.** A ship that lay in the enemy's port when she last heard is on her way home from the start of the war, and there once that time has passed. If the ship did anything else, the leader learns it by news only.
- **A name can tell of another ship before the news do.** Names go by the day on which a hull is finished. If two yards finish one on the same day, a leader who sees only the second reads the second name. That is accepted: a name that waited for news would have to change afterwards.

## Worked examples

All names and figures are invented. East and west are at war from day 2. News take 360 minutes. P and Q are ports of west in the zone "sound", P has guns, and R is a port of west in another zone. The battle figures are those of the tests of the battle, where a battle lasts 45 minutes.

| # | In | Out |
| --- | --- | --- |
| W1 War begins | Cargo from an eastern port to P sails in minute 1,400. The same order again in minute 1,500 | The first lands. The second: `FOREIGN_DESTINATION` |
| W2 No war | The same scenario without `wars[]` | Both land. The checksum of every day is that of today |
| W3 **A zone is won** | East's cruiser 420 and escort 150 arrive in the sound in minute 2,700. West's escort 150 stays there, and P has guns of 200. Draws 480, 530, 400, 620, 350, 560 | At 2,745 the cruiser has 310 and the escort 89. West's escort has 43 and sails home. The guns are silent. **East holds the sound** |
| W4 Saved in the middle | W3, saved and loaded in minute 2,720 | The same, to the same checksum |
| W5 An officer is lost | A ship is sunk whose officer holds a fleet's post | The post is vacant in that minute. The leader hears it 360 minutes later, and until then her page still names the officer |
| W11 **The other side comes** | An order by date sends east's fleet to stay in the sound from the close of day 3 on. Nobody has admitted it, and nobody has to | It sails at 4,320, and the battle begins when it arrives. Before that minute no page of west differs from one without the order |
| W12 In the waters of the own port | West's escort is ordered to stay at P, while she lies there, and is beaten | She docks at P in the minute the battle ends, with 43 of 150 hull points. East holds the sound, and P is closed for cargo |
| W13 **She goes out again** | After W12 she is ordered to stay at P for 3 more days | P gives the fuel for all of it once more. She fights with 43 hull points, and without the guns, which are still silent. Beaten again, she is sunk or has fewer still. P stays closed the whole time |
| W14 A port becomes an enemy's | A western ship is on her way to a port of east by agreement when the war begins | She docks there and leaves in the same minute for her nearest own station. No fuel is charged |
| W6 **No look ahead** | In minute 2,720 west's leader asks for a forecast, in two campaigns with different seeds | The same answer in both |
| W7 A port closes | R sends 50 t a day to P, a voyage of 1,637 minutes. The sound is lost at 2,745 | What sailed at 1,440 is lost at 3,077. R has not heard at 2,880 and sends once more, lost at 4,517. From 4,320 the shipment waits |
| W8 It opens again | West wins the sound back at 5,545 | R hears it at 5,905 and sends again at 7,200, one day's amount |
| W9 **A landing** | After W3 east orders a landing on P at 2,750 | At **9,950** P is east's, with its stocks. The hull in its yard is lost, and west's escort there leaves for R |
| W10 Lost with the zone | After W3 west wins the sound back at 5,545 | The landing ends in that minute, and P stays west's. A new order at 5,600: `ZONE_NOT_HELD` |

## Tests

- A war with a leader aboard is refused at loading, and one with every leader ashore is not. A leader aboard without a war still loads.
- W1 to W14 in the PR that builds each, and every refusal in its order.
- Random campaigns with a war: a reload at any minute changes nothing. Every ship is in exactly one place or sunk. Two enemies never lie in one zone after a battle. No zone has two holders. Goods are only made, used, lost or in one place.
- **Secrecy:** two campaigns that differ only in what an office has not heard give it the same pages, checks and forecasts.
- One pass with another implementation behind the same calls of the battle, without a change anywhere else.
- A year of a large world with a war, measured beside one without.

## Chosen, and what would change it

| Choice | Instead |
| --- | --- |
| **A war starts on a date and does not end** | An order for war and an offer of peace need somebody on the other side who decides. They come with the planner of the other governments |
| **At the start of a war agreements between the two end,** and warships in an enemy port leave as if the station had fallen | Let them be interned. That needs a rule for getting them back |
| **Ships in port do not fight** | A fleet defends its port by staying in its waters, which is an order that exists |
| **The winner gets all stocks of a station** | Part of them could be destroyed |
| **In a war no leader is aboard a ship,** so no leader is ever lost. Such a scenario is refused at loading. Decided 2026-12-30. Before, she could go down with her ship, and the campaign was over for her | Another leader takes over. That needs a rule for who follows |
| **No repair.** Each battle wears a fleet down for good | Repair is an order for a yard and comes later |

## Open

1. **Lost cargo costs no merchant ships.** A port has a capacity for each day and no single merchant ships, see the plan for [cargo](cargo.md). So a closed port costs goods and fuel only.
2. **How many places D touches.** 77 lines in 12 files ask for the government or the office of a station or a fleet today, and forecasts, loading and orders by date added to them. Which of them mean a station that can change hands is the first thing D finds out.

## Not here

Meeting at sea, convoys in battle, reinforcements, a blockade of a route, alliances, garrisons, repair, ammunition, submarines as a class, and what the people of a captured station think of it.
