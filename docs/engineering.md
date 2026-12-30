# Engineering record

A dated history of milestones, decisions and open risks. Significant decisions have an [ADR](adr/). Routine changes need no entry.

## Outstanding risks

- The macOS app is built and tested only by hand on Apple Silicon. It has no distribution signature, and its bundle identifier must be settled before a release.
- About a third of the hosted macOS jobs never got a runner on 2026-12-22 (20 of 65). Such a job is now run again, at most twice. Until that has worked once on `main`, run `tools/check.sh` on a Mac if a result is missing.
- Simulation cost, memory and save growth are measured only with synthetic shuttle loads.
- A campaign keeps up to 30,000 log entries and events, about 200 bytes each in a save. Somewhere between 10,000 and 20,000 of them, which 100 busy ships write in 17 to 33 days, redrawing the window may take a whole frame, because its parts each read the reports again. See the [figures](figures.md).
- Without a window, as in the hosted checks, the check of the world map says only what the code asked the engine to draw. Colours are compared with what a press says only in a window (`WINDOW=1`), and nobody compares lines, marks and names. The same goes for the shader that paints the land: without a window its rule for borders is not run at all.
- `Campaign.Reports` is limited to what an observer knows. `Campaign.View` and the log still show everything. Only tests, the harbour scene and one class of the desk read them.
- Trust numbers are provisional. Promising a new meeting pays more than an explanation when both people are already at the station.
- Loading trusts the reasons, facts and exact readers of saved events, trust values, and what a save says of projects and, without a news delay, of hulls. See ADR-0006.
- A save that was changed by hand can still load and play on although its next save is refused: with another order number in the log, or a huge count of readers. A review found it with random damage. No save of the game is affected.
- Speeds are whole knots, so close speeds can round apart.
- **Days that are cut are lost** until the archive exists (part 3 of the [plan](plans/bounded-history.md)). The game never misses them, but the screens do: the journal, the rows of the inbox about single ships, the count of orders in the top bar, and the last page of a run, which can even say something wrong about a cut day. **The archive must land before step 5 (war and battle), and before anyone is given a scenario to play that is longer than its period.** One exception: a scenario of one's own may be watched for longer, because that mode has no journal, no orders and no saves. The archive must land before that mode gives orders. The economy comes first, which departs from ADR-0010 for a time. The convoy sample ends before anything is cut.
- The world file and a scenario each name stations and holders. Only a test keeps the samples alike. See ADR-0009.
- **No scenario with a news delay above 0 may use the screens yet.** The answers of the core are ready for it since 2026-12-26, see the entry on station figures. The window still has to ask who may decide for a fleet that sails on its own, and to say in the leader's own port that a ship is gone. It refuses such a scenario with a sentence. See [ADR-0012](adr/0012-news-takes-time.md). The convoy sample has no delay.
- **Saves work in one direction across the parts of the [station orders](plans/yard-orders.md).** All three still load those of format 6. An older build refuses a save with something that it does not know. No release has been made yet.
- Nothing asks for the fuel back that ships took in a foreign port, and nobody can ask for an agreement yet. A ship can wait abroad for fuel that the port never has to spare: no rule helps her home. Nothing sinks cargo yet. No rule finds out who needs what: a scenario or an office has to set each [standing shipment](plans/cargo.md). A finished hull is a ship without a character, and nothing limits how many there are.

## 2026-12-29 · The map looks like a chart

The second part of the window's frame, by its own [plan](plans/window-look.md).

- **Signs and names have three steps,** counted from the scale of the whole world in this window. From afar only a few ports have names. `PortMap.Step` and `MapNames` hold the table.
- **The land is painted by a shader.** It cuts the corners of the one-degree cells, so a border has no stairs. `WorldHolders.CellAt` answers a press by the same rule. The rule stands twice, and only the check in a window compares them.
- **Magenta is the player's own.** No nation gets it, and a land that would hide it is made lighter.
- **The nearest scale goes by the window** and is 13.5 times the whole world, no longer 200 pixels for a degree.
- **The bar counts shipments, the reports count cargoes.** One cargo can carry several shipments, so both said "sailed" with different figures. The bar says "Shipments sent" now.

## 2026-12-29 · A port keeps fuel for its own fleets

Two gaps of the use of foreign ports, found when it was checked for merging. The [plan](plans/fleet-moves.md) has the examples.

- **A guest who sailed one minute earlier could take all the spare fuel of a port,** and several guests could empty it. A scenario can now give a class of station, or one station, `fuelForOwnFleets`. Guests take only what lies above it. Without the figure nothing changes, and no order changes it during a campaign.
- **The offer for a move says `IsReturnUnsure`** for a station of another government, because nobody knows what fuel the ships will find there. No page shows it yet.
- Nothing is added to a save. A save still belongs to a scenario with the same figures.

## 2026-12-29 · A fleet stays in some waters

Part C of the plan for [moves, agreements and stays](plans/fleet-moves.md), which ends step 4. Battles need it: only a ship that was ordered to stay somewhere will fight there.

- **`StayAt`** sends the ships of a fleet in one port to the waters of any station for whole days, and back. The waters can be those of the port itself, so that a fleet can defend it. **`RecallFleet`** calls them back.
- **It is one voyage that ends where it began.** So the clock, the save and the news keep one record for each ship. The voyage has two more times, and the same entry of the clock moves on from one to the next.
- **All fuel is paid at the start** and none comes back. Lying there costs as much as 8 knots, or `stayKnots` of the scenario.
- **Three kinds of news,** one more than planned: a recall is told at once to those who command the ship, because it changes when she is home.
- **Whether an order is possible is asked for the minute that is played.** The clock of the state stands still until a whole step is done, so a recall would else have depended on how far one step went.
- **Older saves load.** The new fields may be absent. A build from before refuses a save with a stay in it.
- **To look at with the battles:** a ship in the waters of her own port docks in the last minute of her last day, before that day closes.

## 2026-12-29 · The map lies under everything

The owner found the window not playable for somebody who tries it. The first of two parts of the [plan](plans/window-frame.md): the frame. The second gives the map and the panels one look.

- **The map fills the window and never changes its size.** Lists and pages lie on it. What they cover is known to the names, so no port counts as seen under a panel, and what is opened comes beside them.
- **The world goes round.** The map had been cut where no port is and darkened beyond. Now each place is drawn in every turn in sight, and the whole world always fills the window.
- **The bar has figures in place of keys.** They come from `Campaign.Overview`, asked once after a midnight or news. Keys stand in the tips of the buttons.
- **What is hers is one list,** open at the start. The stations of others are found through their nation.
- The convoy sample lies in no world. It keeps its drawing between the columns, which does change its size.

## 2026-12-29 · What needs a leader now

The new frame of the window asked for it. The [plan](plans/leader-alerts.md) has the rules. No page uses it yet.

- `Campaign.Alerts` lists what is short, what soon will be, what did not sail and which ships are new. `Campaign.Overview` gives a few figures on a whole nation.
- Both are gathered from what an office may read already, so they add no way to learn more, and nothing is saved.
- They read every station of a nation, so a window asks after a midnight, news or an order, and keeps the answer.

## 2026-12-29 · What the cargo pages may ask

B4 of the plan for [cargo](plans/cargo.md). Both answers were asked for by the author of the screens. No page uses them yet.

- **What a sailing would take:** for each port the way, the time, the fuel and the code that would refuse it, as for a fleet. A test compares the code with the check of the same order in random plays.
- **Why a standing shipment did not sail** at the last midnight. It is a field of the save and no event, because a large world would have many each day.
- **The reason tells what the sender has.** So only the sender's office and its leader read it, she when the news have arrived. The receiving port sees the shipment and no reason.
- **Older saves load** and have no reasons until the next midnight. One stored save ends with another checksum than before, because its shipments wait at the end. Without the new list the checksum is the old one.

## 2026-12-29 · Warships use the ports of other governments

Part B of the plan for [moving fleets](plans/fleet-moves.md), see [ADR-0015](adr/0015-warships-in-foreign-ports.md).

- **A leader admits the warships of another government to all her stations, or no longer.** A scenario can begin with such agreements. Fuel that guests take is counted as owed.
- **It is asked when a ship sails.** Whoever is under way when it ends still lands, and may always sail home.
- **It is news.** Until the word arrives, the offers and checks of the other government still count on it, and an order finds out.
- **A foreign port never says how much fuel it has,** also without a news delay. So a check can allow a sailing that the port then refuses for want of fuel.
- **Added to the plan:** who goes first when fuel is short. The port's own fleets do, and a draw decides among guests.
- **One source test** now holds that only the rules of supply write stocks.

## 2026-12-29 · One map with the land under the ports

The owner ran a scenario of their own and saw ports without a world, large signs, and nothing that moved. See the [plan](plans/one-map.md).

- **The land was on another map behind a key.** A run on the player's own world now has one map: land, coasts, holders, home waters, ports, routes and cargo. `M` opens the list of colours on it.
- **A cargo is shown where its plan has it,** between the minute it sailed and the minute it is due, both of which the leader was told. An earlier design gave cargo at sea no place.
- **The coast was drawn where no land is seen.** The file lays water over land, and each outline got its line, also under water. Now a line is drawn only where land meets water.
- **Names were laid out anew with every cargo.** They stay now until something that is written on the map changes. The land is drawn again only when the view changes.
- **Next:** this is the first part of a new window frame, in which the map lies under everything and lists and pages float on it.

## 2026-12-29 · A finished hull becomes a ship

Part C of the [station orders](plans/yard-orders.md), see the plan for [new ships](plans/new-ships.md) and [ADR-0014](adr/0014-ships-that-a-yard-builds.md).

- **She sails from the minute in which her yard finishes her,** by the order of the fleet that was named. Her class says how fast. A class that does not say it gives no ship, so older files play as before.
- **Changed from the plan:** the office of her fleet hears of her too. The plan told only the yard's office and the leader, and then the one office that may order her would not have known her.
- **The scenario is no longer the list of ships.** The core now says which ships an office knows, and the desk takes its list from there.
- **A planted fault found a real one.** An officer who sailed beside a new ship did not have her on the list of ships. Now those who sail together know each other, and whoever reads that a convoy has sailed knows each of its ships.
- **The review found two questions that stopped the program,** when the page for sending a new ship was opened, and when an office asked about an order while a ship it had not heard of was landing. A test now lets every office ask everything in random plays.
- **Two findings of the review of standing shipments are closed here.** No test noticed when each port got all that a yard can load in a day. One does now. And an order for a standing shipment has the same upper limit as a scenario.

## 2026-12-29 · A list of the cargo of each day

In a scenario of the player's own, `C` lists what merchant ships carried, see its [plan](plans/cargo-list.md). It is a row for each day with the routes inside. One row for each route and day, as first asked for, would be longer than the reports.

- **A day that is cut came back with too few cargoes.** The core keeps the report of a cargo that is still at sea when it cuts the rest of that day. The list now leaves out every day before the first that is kept. The review found it.
- **An open page vanished with its day** and left an empty strip beside the map. It now says that the day is no longer on record.

## 2026-12-29 · A check says which commit it checked

A folder that was used again still held an old commit, so its check passed for the wrong one. Nothing in the output said so.

- **The gate reads the commit from the folder after the check** and is off if it is not the head of the pull request, or if the check changed a file of it. The folder was new each time already.
- **The head has to be the same in two answers of GitHub,** the pull request and its branch. If they differ, the gate stops.
- **`tools/check.sh` names its commit first and last,** with the number of files that differ from it, for those who run it by hand. It fails if the folder went to another commit meanwhile.

## 2026-12-29 · Whole checks take turns

Several checks at once on one computer were the main reason why one took 10 to 15 minutes. Alone it takes two to three.

- **The turn is a lock of the system and not a file that has to be deleted.** The process of the check holds it, and what it starts does not. It is free as soon as that process has ended, also when it was killed. The file only says who has it.
- **Waiting ends when one check has had the turn for 30 minutes.** Then the next runs beside it and says so. The same happens if the file cannot be opened. A check is never refused because of the turn.
- **The order is not kept.** Those who wait look once a second, and whoever looks first is next.
- **The gate sees two more things.** A file of `main` that was emptied counts as a deleted one. The unit tests are listed for the head and for `main`, and fewer cases are off. Cases that a test makes only when it runs are not listed.

## 2026-12-29 · A gate before a merge

`python3 tools/gate.py <number>` says on one screen whether a pull request can be merged, and exits with 0 only if nothing is off. Until now whoever merged looked these things up by hand.

- **It holds for two commits.** The head and `main` are read at the start and again after the check. If one moved, the result does not count.
- **It says where, not what.** A leaked path, address or name is reported by its file and line, so that the report itself can be passed on. The names of private repositories are asked from GitHub when it runs and stand nowhere in this repository.
- **The code of a fork is not run** unless that is accepted by name, because the check runs on the computer of whoever merges.
- **It is a help and not a lock.** It never merges, and nothing forces anyone to run it. Pictures are not read, only named.

## 2026-12-29 · The parts of the check run at the same time

- **On the hosted Mac 255 of 512 seconds passed before the long convoy scene began.** Building took 22 seconds, formatting 13, the unit tests 132, the program checks 67 and the first scenes 20. The convoy check then took 257. On Linux it was 190 of 311 seconds. After the build and the first scenes, everything now runs side by side, so the convoy check sets the time.
- **Nothing is left out.** Each part shows its whole output, its time and its result. One that fails fails the check.
- **What is left is the convoy check itself.** It plays four branches twice, once with the mouse and once with the keys, in one engine. Those could be separate runs.

## 2026-12-28 · Cargo sails to other governments

B3 of the plan for [cargo](plans/cargo.md). One sailing or a standing shipment may go to a station of another government. It was planned for the step after this one and comes earlier, because a large world in which some governments cannot feed themselves needs trade to run at all.

- **Every government admits the cargo of every other one.** War, a closed border, prices and debts do not exist yet. An agreement that forbids it comes with the plan for moving fleets.
- **A report told the stocks of the other side.** It says what was left in a port. That is now shown to the leader of that port only, see [ADR-0012](adr/0012-news-takes-time.md).
- **The receiver counts on the whole amount.** Anything less would tell it what the sender has or whom else it serves. The first version still limited it to what the sender can load in a day, which told that figure. The review found it.
- **Four of eleven planted faults went unnoticed at first.** Each has a test now. One condition had no effect and was removed.

## 2026-12-28 · Ships sail over several routes

The first part of the plan for [moving fleets](plans/fleet-moves.md), see [ADR-0013](adr/0013-ways-over-several-routes.md).

- **Every voyage takes the shortest way over the routes:** ships, convoys and cargo. So an officer can sail to a vacant post that no direct route reaches.
- **One order moves all ships of a fleet that lie in a station,** as fast as the slowest. The core also says what a move to each station would take and what would refuse it.
- **Changed from the plan:** older saves still load, because the ways of the published samples stay as they are.
- **The tests found that the pace of a ship was not saved.** Every save with a slowed ship at sea was refused when loaded.
- **The review found that the check of an order told of an unheard delay.** That was so for every order, not only for a move. It now answers from what the leader has heard, like the offers and the forecast. It also found that a ship with an order of its own could hide that fuel is scarce, so that no draw was held.

## 2026-12-28 · A station sends goods every day

B2 of the plan for [cargo](plans/cargo.md): standing shipments, set by an order or listed in the scenario. A world can now keep itself supplied without an order. A test plays a year of it.

- **They are a state and not repeated orders.** The log stays free of them, and each sailing is an event like any other.
- **Who gets less is decided by the order in the file or of the orders.** A share for each would need fractions and a rule for what is left over.
- **Who may know what a sender has** was open in the plan. The leader counts through all her stations. An office of a station counts on whole amounts, because a shorter count would tell it the stocks of others.
- **A review found wrong numbers where a cargo lands before its sailing is told.** The sender was still thought to have the goods. Now the word of a landing counts for both ends. It also found that a port expected sailings of days long past if there is no news delay, and that a leader who arrives at a sender lost the cargo of the day. A test now compares the check of an order with the order itself, on short and long ways.
- **Reading all 96 stations of one government takes less than half the time.** Before, each page built the changes of every station. In one program on a busy computer on battery it was about 34 ms, and now 14 ms, with the same answers. Only the ratio says something.
- **They are kept beside the news.** As for what a station keeps back, a save holds the changes that can still be on their way.

**The second review found two errors, both new with the count for all stations at once.** When a port counted its days until a shortage, the ports that share its senders kept their own real shipments in the count. A chain of three stations stopped it with an error, and a port could notice a shipment before the news of it. These ports now only receive in the count. Two tests hold it. The question of a leader was never wrong.

**The leader acts for a vacant post.** A world can have fewer officers than posts, and an instruction to a vacant post was refused, so its station could send nothing. Now the instruction is carried out, for stations and fleets alike. A standing shipment never needed a holder, and a test now holds that. The reasons are in [ADR-0006](adr/0006-people-and-promises.md).

## 2026-12-28 · The window opens a scenario of the player's own

Pull request 67. Plans: [the run](plans/scenario-window.md) and [the stores](plans/economy-panel.md).

- **A second kind of run that only looks on.** The convoy's pages tell one scripted story, so they stay out of it. `IRun` is what both kinds share: the map, the lists and the panels.
- **A station's page says what will run out and when.** The day comes from the core, which plays the days on. The page adds up nothing.
- **Unchanged parts of the screen cost the most.** With 100 ports, looking up each ship's port again for each station and drawing an unchanged map again took most of a step. Both are now done once.
- **A fourth speed for it,** two days a second, so that a year can be watched in three minutes.
- **A fleet whose post is vacant can be instructed from its row and from those of its ships,** in the convoy sample too, as the core allows since standing shipments.
- **Not in it yet:** orders, saves, an inbox, cargo that is on its way, and scenarios with a news delay.

## 2026-12-27 · A station sends goods to another

B1 of the plan for [cargo](plans/cargo.md): one sailing, ordered by the office of the station that sends.

- **The merchant ships are a capacity.** A scenario gives them one speed and one use of fuel, and each station an amount for a day that all its sailings share. No ship of them has a name, and no warship goes along.
- **A cargo changes two stocks during a day.** Before, only a sailing warship did. The record of a sailing and of a landing says what the station then holds of each good, and whoever counts a stock from the news goes on from there. Cargo that a reader knows to have sailed counts on the day it is due, also while the news of its landing are on their way.
- **The name of a sailing is made of the stations and the day.** A running number, as planned first, would have had gaps that tell of sailings nobody has reported.
- **An older save of format 6 still loads.** A scenario without shipping sends nothing.

## 2026-12-27 · A station keeps back, builds and researches

Part A of the [station orders](plans/yard-orders.md).

- **Three orders:** keep back any good, lay down a hull for a fleet, and begin the government's one project. The station's office gives the first two, on its own or on the leader's word, and the leader the third.
- **What a yard builds travels like news.** Each closed day that is remembered holds the yards too, so the leader reads a hull with the days of the last close she has heard of. A check before an order and the days until a shortage count the same hull, and no other.
- **Two orders of one minute for different goods both act.** Fuel can be kept back with two orders, and of those the newer counts.
- **The random plays found a save that could not be loaded:** the check of a save still knew fuel as the only good that can be kept back.
- **An officer aboard a convoy knows that each of its ships was in port.** Before, the check of an order could stop with an error if one of them had sailed alone unheard. The leader was never affected.

## 2026-12-26 · The map of a run can be read with 100 ports

Pull request 62.

- **The player comes nearer and moves the map.** The signs keep their size, so names find room. `PortMap` works out the view and `MapNames` the names. Neither has an engine in it, so unit tests run them with 100 invented ports: each one can be brought to a view that shows its name.
- **A press opens the sign that is seen.** Signs lie on each other in a crowd, so the map itself decides by what it draws on top. Under the tools, the line of news and the notes a port has no sign, and the note counts it as outside the view.
- **The whole map is still crowded.** With the check's 100 ports 77 have no name there, signs lie on each other, and the convoy may cover some. That is what coming nearer is for.
- A step of a drag builds the screen anew. With 100 ports that took 1 to 3 milliseconds without the drawing itself, so nothing is kept between steps.
- Left as it is: a drag that begins on a name does not move the map, a port near the western edge can stay under an open list, and the miles of a route are written only if the middle of its middle leg is in sight.
- The check adds 100 ports to the map alone, because no scenario that comes with the program has so many. Their pages were not opened.

## 2026-12-26 · When a good runs short, and what is kept back

The core's half of the [station's page](plans/station-figures.md).

- **`Campaign.ShortDays` tells the first day on which a station will lack a good,** for all that the asking office has heard. It plays the days on with the rules of the game, because a sum beside them went wrong with full marks and works.
- **What a station keeps back travels like news.** The state holds the last changes, and each new one drops those whose news have arrived, so it also works without an economy. The first thought was to keep it with each closed day, but without an economy no day closes. Older saves of format 6 still load.
- A reading also says what the works take and put out, how old each stock is, which good ships burn and whether there is a yard.
- A scenario can give a station its own opening stock, and a good a name and a unit.

## 2026-12-26 · A ship that is gone from the leader's own port

- Where the leader is herself, she sees who lies in port. A ship can be gone before any report says so, and the pages of the ship still said that it lay there. They now say "Gone from Saltmere. No report says yet where she went", and for a ship that came in unreported "Saltmere, as you can see". The journal and older reports stay with what was told.
- **Two runs in which she was told the same must show the same.** A test compares every screen of five such pairs until the news reach her, with a delay of a day and the leader ashore: an interruption, and ships that the fleet sends away without her. It also covers ships that have arrived elsewhere unheard. A port or a stock read from the present state fails it. It does not cover a reserve that changes, a scenario with an economy, or a leader who sails.
- **Still open, before a scenario with a delay may use the screens.** The status of the convoy, on its page, the map, the list of fleets and the decision, goes by reports alone. When the leader lands where it has just left, those say "In port" while each ship is said to be gone. And she does not remember what she saw: once she sails on, a ship that she saw was gone is again said to lie there, and can be chosen for an order, until the report comes.

## 2026-12-26 · What the leader has heard, and no more

Several things on the screens ran ahead of the news if news take time. A comparison of campaigns that differ only in what she has not heard found three of them, and a review two more. A second round of the review found that the repair itself had made the check slow in a large world with a delay of a day: it copied the whole record for each unheard sailing. Now it walks the record once.

- **The check before an order** called it refused because the ship had sailed unheard. It now answers for all that the person who decides has heard, vacant posts included. The order itself is still refused.
- **A forecast** said that a promise would be missed because a ship it needed had left unheard. The check and the forecast now try an order from the same state: without anything that is still news.
- The first version took back only the oldest unheard sailing of a ship. An independent review sent a ship out twice within one delay, and the check stopped with an error. Now all of them are taken back. A random test compares pairs of plays that differ in one unheard order.
- **Who holds a post, and how someone stands with the leader,** came from the present state. Both are now worked out from the events she was told of. The save did not change.
- **In the port where she is, she sees which ships are gone.** Before, the fuel was that of the minute and the list of ships was not.
- **Left from the review of the economy:** a save with a departure that does not say what fuel it left is refused, where before a reading stopped with an error. The check of a single command in the last minute of a day counts the close of that day.

## 2026-12-26 · A busy machine does not fail the window checks

- **The limit of a scene is 900 seconds and no longer 450.** Beside other heavy work the convoy check had once run into the limit. It had not become slower: side by side on one Mac, without a window, the versions before and after pull request 58 took 115.7 seconds each. A scene that really hangs is now found up to 7.5 minutes later. A hosted job ends its step after 15 minutes in any case, and then without the script's own message.

## 2026-12-26 · Stations make, use and lack goods

Pull request 47, the first part of the [economy](plans/economy-wiring.md).

- **A scenario may have an economy.** Its days close at midnight, after arrivals and before orders. The goods and the classes of stations are data of the file, and no rule names one. [An invented sample](../samples/supply.json) shows works that wait for iron and a port that runs out of supplies.
- **One owner of stocks.** The Economy module took the place of the fuel store, and the folder `Supply` is gone. Without an economy a station has only fuel and no day closes.
- **A shortage is told on its first and its last day**, to the station's office and to the leader's. The days between leave no record. Written each day, one shortage in each of 96 stations would be 35,000 records a year.
- **The leader reads a closed day and not the present.** `Campaign.Read` gives the stocks with the day they are from. The station's own office, and a leader who is in the port, read the present.
- **A forecast no longer tells of a sailing that the person has not heard of.** It counted the fuel of such ships. That fault was older, see [ADR-0012](adr/0012-news-takes-time.md). The first mend made every officer count what the leader had read. The review found that an officer then forgot her own ships, and that a day was lost between a close and its news. Both have tests.
- **Saves have format 6 and rules 7, and older ones are refused.** All ten stored saves, and 31 more from the runs of the samples, are the same as before if a script outside the game renames the fuel and the phases in them.
- The phases of a minute have new numbers with room between them, so the next one does not break saves by its number.

## 2026-12-26 · A hand test for a player's own world

- The [checklist](hand-test.md) now goes on with the world map, its colours and list, pictures of officers, and a file that does not say whose the land is. A script tried the main steps in a window with a world of 96 stations. The review found that the map does not take keys after a button was pressed, so the step says how to reach it.
- **A check in a window can wait for ever for a drawn picture.** It happened three times during this walk, not always at the same place, with the program idle. When the script asked for the drawing itself, it ran through. The likely cause is that macOS draws nothing for a window that is covered, but nobody saw that. The checks are unchanged.

## 2026-12-26 · The map of a run takes its ports from the player's world

- A scenario holds no positions, and the window knew only the six ports of the sample. It now matches the identifiers of stations with the loaded world file. `PortMap` decides where everything lies and has no engine in it, so unit tests reach it.
- **True and made-up places are never mixed.** As soon as the world names one port of the run, those that it does not name are said to be missing.
- **The program's own sample world is left out.** It names the sample's six ports as well, and following it would have changed how the sample looks.
- **A run with ports all over the world is crowded.** With 96 ports, 86 had no room for a name. Each sign can still be pressed, but this map needs a zoom before such a run is played. It has one now, see above.
- The window still opens only the convoy sample. A run of another scenario needs a way to open one.

## 2026-12-26 · Leftovers on the screens

- `Esc` goes back to **Send one ship** where that was open. The choice was kept beside the view and was reset on the way back. It is now part of the view.
- The four faults that [ADR-0012](adr/0012-news-takes-time.md) listed for a news delay above 0 are closed in the window. A delay is still not ready to be played: the standing, the holders of posts and the forecast read the present state. The entry on what the leader has heard closes these three.
- After old days are cut, the end of a run no longer says whose doing a broken promise was. The order that broke it may be gone. The harbour's log and an officer's page say that older days are not kept.
- The orders list shows every command. Before, an appointment by the leader's office ended the window with an error. A second convoy of hers is no longer taken for the first.

## 2026-12-26 · Colours on the world map

- Land is tinted by the holder of the station it goes with (`holdings` in the world file), and a sea is tinted where one nation alone has two stations or more. Nations' names stand on their land, because many colours look alike.
- **The land is painted from one small picture of its holders,** made at loading in the projection of the map. The coast stays sharp and nothing is cut along borders, so colours cost a redraw nothing that could be measured.
- **Zone borders and routes that are out of sight are no longer drawn,** and land and sea are one drawing each. With a world of 8,691 land points a frame with a redraw took 25 ms before and takes 17, and near a coast 27 and 17 (median of 200, on a Mac that did other work too). Loading that world takes 0.46 s and took 0.07.
- A holder reaches one cell past the file's cells, so that no coast is left bare, but never into a cell with land in its middle. The file left that to nobody on purpose.
- **The review found land that vanished at the date line,** because each turn of the globe was painted over the one before, and borders in the wrong place where land runs past the edges of the view. All turns are one drawing now. In a window the check compares what is seen with what a press says, about 7 pixels apart, in a world made to be hard to paint.
- **Left out: control of the sea and the colours by side.** Nobody can report control yet, and no file says who is at war with whom. A zone says that nobody has reported who controls it.
- A lone station colours no sea, although a main yard should. The world file does not say which stations are yards.

## 2026-12-26 · An officer's page

- Pressing an officer opens a page with a picture or initials, post, whereabouts, standing, what the leader's office told her, promises and abilities. Whoever is named as commander can be opened there, also while she is away. [Plan](plans/screens.md).
- **What she was told is only what the leader's own office sent.** Reports that others sent her are not the leader's to know, so the page does not list them. Orders in days that were cut are gone from it too.
- Pictures come from a folder of the player's, by name, and none is in the repository. The window check draws its own and looks at pixels when it has a window, so a stretched picture fails there.
- The standing is still read from the present state. That is right with a news delay of 0 only, see [ADR-0012](adr/0012-news-takes-time.md).

## 2026-12-26 · Midnight costs less

- **The first version of the cut made a busy year of 300 ships four to five times as slow**, and the figures here did not say so clearly. Every midnight went through all kept events and everything that every leader had heard. It looks at the oldest days only now, which is enough because news take a day at most. A year takes one and a half to two times as long as without a cut.
- **95 of 100 midnights may take 50 ms at most**, and the [figures](figures.md) say why it is not spread out.
- **The steps of the clock have a test of their own.** The review planted a cut that came only at the end of a step, and nothing noticed. Random campaigns are now played in five kinds of steps side by side and compared after every round.

## 2026-12-26 · Old days are cut

Pull request 43. The [plan](plans/bounded-history.md) has the examples, and [ADR-0010](adr/0010-how-history-stays-bounded.md) the reasons.

- At each midnight whole days leave the state, the oldest first, until the scenario's period (30 days if it names none) and 30,000 records both hold. An event that something still refers to is held with its number.
- **Nothing in the game changes.** Random campaigns, each played with and without a cut, agree at every step in positions, promises, trust, forecasts, refusals and in what the desk reads of ships, convoys, promises and letters. The lists of single orders and the last page of a run show only what is kept. With the cut switched off, all stored saves and their ends were the same byte for byte as before.
- **A busy year of 300 ships is a save of 5.5 MB and no longer 64.** Playing that year took four to five times as long in this version. The entry above has what became of it.
- **Saves have format 5 and rules 6, and older ones are refused.** In the stored saves only these two numbers changed. One more holds days that were cut.
- **The review found a save that could not be loaded:** a version 1 world has no offices, and a refused order that was cut asked for one.
- `stateVersion` of the printed state is 2: its dated lists hold the kept days, and `history` says from which day on.

## 2026-12-26 · The inside of written events

- The Narrative module exists as pure functions. After each day it opens and lapses written events by fixed rules, and an answer or a default closes one and asks other modules for the effects. [Plan](plans/narrative.md).
- **An event happens once because of what is kept, not because of care by the caller.** Each event has at most one record, a day can only follow the day before it, and a record that the rules could not have left is refused when it is loaded.
- **One call a day became two.** The first form took all answers at the end of a day. The owner of the campaign's core found that an answer then took effect a day late, and that two choices competing for the same thing could both be recorded as done.
- An effect is plain text: a module, a command and its values. Most of those commands do not exist yet, and the module does not need to know.
- **A name could have made a save that nobody can load.** The module had its own test for names, and half of a character pair passed it. It uses the shared rule now, and so does Planning.
- Events and what was kept are checked once, when they are loaded. With 500 events over ten years, checking them in every call took nearly all of the 1.5 ms and 1.9 MB a day. Now it is 0.03 ms and 13 KB, all in a debug build.
- Nothing calls it yet.

## 2026-12-26 · A world of your own

- A player with a world file of their own had to name it at every start. The program now also looks for `world.json` beside the saves, outside of any checkout.
- **A damaged file there does not stop the map:** the sample opens, and the first page names the file and says what is wrong. A file named by the option or the variable is still never replaced.
- The checks never read the developer's own world. The review found two starts that did.

## 2026-12-26 · The world map comes first

- A player could not find the world map, because the program opens on the convoy sample. The map is the first button now.
- The reviews of the two pull requests before this one left small faults, fixed here. The instruction window kept a ship chosen for another window, and a finished run still opened it. With a news delay above 0 a station's report crashed, a letter gave the wrong reason, and the desk could show the fuel before the last of two departures.
- **A check in CI failed once on the engine's shader cache.** Several scenes run at once, and on Linux they shared one folder. Each run has its own now. That one scene read what another was writing is our reading of the error and not proven.

## 2026-12-25 · Who am I, and where

The first part of the fourth pull request of step 2.

- A player who tried the sample could not tell which nation was theirs or where the leader was. The bar says both now, and the leader's station says who is there too.
- Four lists at the left hold the nations, the player's fleets and ships, and the stations. Each row opens in its place and shows what can be done. **An action that cannot be done stays and says why.**
- No rule and no save changed. The lists read the same class as every other screen, so they show only what the leader was told. The window knows which list and row are open, and the campaign does not.
- **The review tried a news delay above 0 and the bar crashed.** The outcome of the fleet's promise was read before the leader had heard of it. Letters and outcomes are read from her reports now, and a test compares two runs with a delay of six hours.
- An order to move a fleet is not here. It needs a command of its own and comes with step 4. A ship can be sent alone, as before.

## 2026-12-25 · News takes time

The second half of the third pull request of step 2.

- Whoever is at the place or aboard hears of an event at once. Everyone else hears after one delay that the scenario names. [ADR-0012](adr/0012-news-takes-time.md)
- Every report has the time it was told beside the time it happened. A letter cannot be answered before it arrives.
- **A forecast could have given a delay away.** It now takes the world as the person who decides knows it. Random campaigns played in pairs, equal but for one interruption, found a second leak: whoever knew of a delay saw in a forecast that the convoy had arrived. That is closed and has a test.
- **A reason once depended on how far the clock was moved at once.** A rule asked the state for the time, and that stands still during a step. The reviewer found it before the merge. A test and 3,000 random campaigns compare long jumps with steps of 7 minutes now.
- What happens is the same with any delay. The convoy sample has 0, and in the 32 comparison runs only checksums changed.
- **Saves have format 4 and rules 5, and older ones are refused.** The stored saves were made again, with one more in which news are on the way.
- The window shows ports and fuel as the leader last heard of them. It still reads letters, standings and reserves from the present state, so it is not ready for a delay above 0.

## 2026-12-25 · The end of a run says why

The first person who played the convoy sample by hand could not say at its end who had decided what, or why the meeting was missed. The facts were there, spread over reports and a table of 14 rows.

- The last page now begins with sentences: who decided, what that kept and broke, why one ship could not do both, and what the other choice was.
- The other choice is the forecast that the leader could read when she decided. It is not a claim about what would really have happened.

## 2026-12-25 · Abilities and delegation

The first half of the third pull request of step 2. News that takes time are the second half: together they were too much for one review.

- Officers have three abilities, and a leader sees who suits a post. Fitness changes no result. The weights are data of the scenario. [ADR-0011](adr/0011-abilities-and-delegation.md)
- A leader can delegate a fleet. Its plan is then its own order, and what follows from it costs the leader nothing.
- An officer who waits for a post is told when another is appointed to it, and so is the leader. Before, she would have waited without a word.
- The scenario has a version 3. Version 2 is still read.
- **Saves have format 3 and rules 4, and older ones are refused**, as planned. The stored saves were made again.
- 3,000 random campaigns gave the same results in the program before and after, apart from the new notice, which 2,128 of them contain. In the 32 comparison runs no expected value changed, only checksums.
- One example in the plan was impossible: with weights of 6 and 4, fitness is an even number of tenths, so 9.9 cannot occur. It says 10.0 now.

## 2026-12-26 · The inside of planning

Pull request 41. The [plan](plans/planning.md) has the rules, what the wiring needs and what is left out.

- A government that no player runs orders fuel, escorts, one attack a day and landings by fixed rules. It keeps nothing: each decision follows from one briefing.
- The briefing holds only what the government was told, so the module cannot know more. Unknown guns are said to be unknown, because a zone that nobody has looked at would otherwise seem the weakest.
- It proposes, and the campaign may refuse. Each proposal has a line that says why, for a replay.
- The review played many days in a row, where two rules went wrong that were right on each single day: fuel went back and forth between two stations, and escorts never came back to their fleet. A station now gives only what lies above its full mark, and a ship that is alone goes back.
- A second review gave the stations an income. A near one that gained a little each day then sent that little, and a full depot behind it sent nothing. The source is now chosen by what it can give before its distance.
- Nothing calls it yet.

## 2026-12-25 · The inside of a battle

Pull request 36. The [plan](plans/battle.md) has the rule, what the wiring needs and what is left out.

- Two sides meet, and one result comes after a set time. The request already carries what a battle played out minute by minute will need, so that it can replace this one behind the same calls.
- The truth and what each side learns come back apart. Only the campaign may read the first.
- Every figure of the rule is data. Random numbers come in through an interface in Contracts, because a module may not name another.
- Guns ashore, which the owner chose for waters crowded with major stations, are a unit that cannot move. They can be silenced, not sunk, and the request did not change for them.
- Nothing calls it yet.

## 2026-12-25 · The inside of the economy

Pull request 32. The [plan](plans/economy.md) has the rules, what the wiring needs and what is left out.

- Stations use, make and build by data: goods, classes of stations and hulls are lists, and a second set with other names runs through the same code.
- Nothing calls it yet. `Supply` still owns fuel until the wiring puts this module in its place.
- It keeps no history and returns its entries. A year in which most stations run short gives about 37,000, more than a campaign may keep, so the caller has to choose.

## 2026-12-25 · What each reader knows

The second pull request of step 2. No result, report or forecast changed. Only the form of a save did.

- **Intelligence** keeps for each post, office and person which events they know, and why. Before, each event held the list of who knew of it, and every report was found by looking through all events. A computer player will later read from the same place.
- **Government** took over who holds a post and who is appointed to one.
- **No rule searches the past.** What an arrival, a delay or a judgement needs is carried forward: the last sailing of each ship and convoy, what broke a meeting, and the numbers of the events that later ones name as their cause. That has to stand before the history can be cut.
- **Saves have format 2, and older ones are refused** with a sentence. The stored saves were made again, and one old one stays to prove the refusal. The next pull request of this step breaks saves once more.
- 3,000 random campaigns gave the same reports, forecasts, refusals and log in the program before and after. The 32 comparison runs differ in the checksums of the save only.
- The price: a busy year of 300 ships takes about 2.2 s instead of 1.2, and loading its save about 1.5 s instead of 1.0. Reports read several times faster, and a save is 14% smaller. See the [figures](figures.md).
- `PeopleRules.cs` went from 566 to 415 lines. 116 of them, changed, are the check at loading, now in `PeopleCheck.cs`. It is no rule, but it still sits above the modules.

## 2026-12-25 · Before the save changes its form

Pull request 29, the first of step 2. [The plan](plans/step-two.md) has the others.

- A test compares every value in memory with the state after loading, private ones too. The checksum could not notice something that a save leaves out, because it is made from the save. Nothing was missing.
- `resume` takes the rest of a script, so another process can go on from a save.
- Two interruptions that differ only in their cause give everyone the same reports. That was so, and is a test now.

## 2026-12-25 · What the review of the world map found

- The window check looked at the state behind the map and would have passed an empty one. It now looks at the last drawing: that all land, zones, routes and stations are in it, that some land differs from water, that stations have the colours of the legend, some names, and where the convoy's mark is.
- A project file or another name for a namespace could hide a forbidden use between modules. Both fail the build now.
- How much fuel a voyage burns belongs to Operations, and whether a station can release it to Economy. ADR-0009 said otherwise and the code did not.
- A world set for playing no longer reaches the checks that expect the sample.

## 2026-12-24 · A world map, and modules with owners

Pull request 26.

From here the game grows by small playable steps, each with every part it needs in a simple form. This is the first: a map to look at. It is loaded from a [file](../contracts/README.md#world-file-v1), so another world needs no change to the code. The repository holds only an invented one. [ADR-0009](adr/0009-modules-and-who-owns-what.md) names the modules to come and who owns what, and tests keep them apart.

- The convoy moves by its planned times and by reports, not by its true voyage. The delay test runs both ways.
- An outline drawn by hand can cross itself, and the engine then draws nothing. Such an outline is cut into parts.
- With a world of 96 stations and 52 zones the map drew 240 frames in about 4.1 s while it was dragged, on an Apple M5. That is 60 a second, probably the limit of the display and not of the map.
- Left out: fixed zoom steps, land coloured by holder, a list of places, orders on the map, and control that changes.

## 2026-12-24 · Figures, stored saves and a test by hand

Pull request 25.

- `tools/figures.sh` measures the convoy sample and a growing history. [Figures](figures.md) has the method, the results and the point at which the history needs summarizing.
- Seven saves of four plays hold every field, every kind of log entry and every named value that a save can hold, and two files hold what the window writes. They must keep loading. Whoever changes the format or the rules has to decide about them openly. ADR-0003 still allows refusing older saves until a release promises otherwise.
- Every changed byte and every cut of a stored save is refused with a code. That already worked. What the window said was the same sentence for every reason. It now tells another version, another scenario and damage apart. A file of the window has no version of its own, so one of a later form still counts as damaged.
- A world of 96 stations, 7 nations and 300 ships plays a busy year in about two seconds, and its save has 75 MB. The size of the world costs little and its history costs much. Pull request 28.
- [Ten minutes by hand](hand-test.md) is a checklist, because no person has used the window yet.

## 2026-12-24 · The state output has a contract

Pull request 24.

`replay ... --state` was an internal check, and others now compare their own rules with it. The table in `contracts/README.md` says which fields they may rely on, and the output carries a version. `tests/check.py` compares real output with that table, so a field cannot change without it. No result and no checksum changed.

- Not in the contract: trust, the journal, the report lines and the words of an order. Their numbers and texts are provisional.
- A v1 world lists arrivals but no departures. That is stated, not changed.

## 2026-12-24 · Desktop checks in a window on Linux

Pull request 23.

The Linux job runs the desktop checks a second time, in windows on a virtual display. It needed no permission, secret or action. The step takes about 1 min 45 s. In one trial run, pictures of two screens (the decision and the convoy at sea) were looked at. They show the same as on macOS.

It cannot show how the game looks or feels on a real Linux computer: there is no graphics card, window manager, sound, high-density display or vertical sync, and the keys and clicks come from the check itself. It says nothing about a packaged Linux build, because none is made. No picture is compared by a machine.

## 2026-12-24 · Known gaps of the convoy sample

Pull request 22.

- Enter pressed twice on "Leave without saving" started a run, because the start page opened with the focus on a button. Its title has the first focus now.
- The scenes no longer end themselves after a time of their own. `LIMIT` in `tools/scene.sh` is the one limit, so a slow machine needs one number changed. The window check draws about 8,100 frames and passes at 10 frames a second if it is given the time.
- The wait before a second close counts, and a scene that prints its line and then hangs, had no test that would notice a fault.

## 2026-12-23 · A sample that anyone can open

Pull request 20.

[How to play the convoy sample](play.md) is written for someone who has never seen this repository. `tools/play.sh` and `tools/package.sh` find Godot in its usual place on a Mac. The app already opened the convoy window. It was opened through macOS once with a real window, and passed the convoy check there. Its name, "Harbor Check", is still that of the first sample. A new name would move the folder with the saves, so it waits for the decision on a release name and bundle identifier.

## 2026-12-23 · Points left open by the convoy reviews

Pull request 19.

- One person could read two reasons for one order: the leader's silence at the sailing, and an instruction at the judgement, after giving up the post in between. A leader who also held a post could miss the silence altogether. ADR-0006 now has one rule for both. The stored events did not change.
- An edited save whose event named another office than its order loaded and later crashed. It is refused now.
- A rebuilt inbox showed its top although the focus was on an item further down. The list scrolls to it once the layout is done.
- A double click on the window's close button closed the window before its question could be read. A second request now counts only after 0.6 seconds.
- The window check failed at random on slow machines: the clock ran past a minute that the check then wanted to reach. It accepts a later minute there now.
- `tools/scene.sh` ends a scene that hangs. Before, only a timer inside the scene did.
- A fault that stopped the clock made one random test draw every screen 5,000 times. Its longest real run takes 98 steps, so it now stops at 200.

## 2026-12-23 · A window for the convoy sample

Merged at 21:41 UTC, pull request 17.

`Convoy.tscn` draws the desk's screens and is the scene that starts. A person can play the sample from its stored save to the comparison of finished runs. See [ADR-0008](adr/0008-how-the-convoy-window-is-built.md).

- The check plays all four endings twice, with clicks and with keys, to their pinned checksums. It measures every control of every screen at 1280×720.
- A layout that shows its scroll bar only when needed never settled: with the bar the text wrapped anew and needed another height. The engine then ran out of memory. The bar's room is now always kept.
- Pictures showed what measuring did not: a chosen speed that looked like the focus, a time broken across two lines, and an area that nothing painted.
- Independent review found that a failed save could hide behind an older notice, that a Close button closed another sheet, and that a button could change its meaning while it was held down. The check had noticed 6 of the 18 faults planted in the review. It now also computes contrast from the theme, lets a save fail, scrolls by key and resizes the window.
- The second review round found that `Enter` meant for a notice that had just gone could answer a letter. When a control goes away by itself, the focus now goes to something that decides nothing, and a letter opens with the focus on Close. Close removes one sheet, and only `Esc` goes back.
- A later review found two more buttons of the first kind: all Close buttons shared one key, so the focus could return to the wrong one, and the button for the next deadline kept its key when the deadline changed. The rule that a button names its target now covers both. Four more planted faults had gone unnoticed, among them a clock that ran behind a dialog. All four are noticed now.
- The review of those fixes found that "Play again" threw away a finished run that could not be stored, and that the check did not try closing the window to the end. Both are covered now.
- The harbour scene stays for its replay checks and starts with an argument, because an exported app takes no scene on its command line.
- Station positions are written into the drawing, because scenarios have none. A second scenario needs them from somewhere else.

## 2026-12-23 · A desk for the leader

Merged at 21:21 UTC, pull request 16.

`src/Hosts/Desk` turns a campaign into what one leader sees, without engine code. It plays the convoy sample from the stored save, and every branch ends with the pinned checksum of the comparison runs. See [ADR-0007](adr/0007-what-the-screens-may-read.md).

- Runs that differ only in something the leader was not told give equal screens: a coming interruption, the length of a delay, another government's order.
- Each choice shows its forecast. `Campaign.Forecast` and a new `Campaign.Preview` can take the leader's waiting orders into account. A test gives every order after eight different first situations and finds what the desk said.
- Independent review played runs beside the four expected ones and found a crash and a dozen false sentences, such as a delay told to someone who was not delayed. The pinned texts had not shown them. Random runs now draw every screen.
- A second review found four more. The question could be accepted without reading it. An old report named a port that a ship reached later. A save made before the interruption could resume as the other kind of run, because both kinds are equal until then. An order for a ship at sea was called useless in the one minute in which it acts. The run and its save are now one file, reports never change, and a test in random runs holds them to it.
- The minute in which a ship arrives is never shown, so an order for a ship at sea carries the same warning in every minute: it is refused unless she is in port when it acts. A test gives every offered order in random situations, half of them one minute before an arrival, and compares what happens with what the desk said.
- The ban on wall clock, unnumbered chance and file access covers the desk too.
- `tests/fixtures/desk-texts.txt` holds every text of four endings. Read the difference before accepting a new version.
- The desk is made for this one sample. It knows its deadline, its disruption and its end. A second scenario needs that data from somewhere else.

## 2026-12-22 · A leader who does not answer

Pull request 15.

If a leader was asked and let the default order stand, that order counts as the leader's own choice and a promise it breaks costs the same as on instruction. Before, silence was the cheaper way to break one. A leader who was never asked still pays nothing. [ADR-0006](adr/0006-people-and-promises.md) is amended.

- An order can name the leader who was asked. Orders without it are saved as before.
- Two things change for other orders too. A fleet whose order is refused anyway no longer draws lots, so a draw beside such a fleet can end differently. And a missing leader is always the reason given, whether or not fuel is short. `RulesVersion` stays 3 only because it has never been released.
- The simulation takes the caller's word that the question was shown.
- Only the leader and the office that asked learn that the leader was silent. To everyone else it reads like an instruction.
- The comparison has a fourth branch, the default after silence, and plays 32 runs. Before, none of its runs used the new field, and it noticed none of 14 planted faults. It now also pins the reports of every observer.

## 2026-12-22 · Comparison runs

Pull request 14.

`tools/compare.sh <folder>` plays three branches of the convoy sample from one stored save, each for two deciders, two time steps and with or without a reload. All 24 runs give the values expected for their branch. `tools/check.sh` plays them too.

- The expected values are in `tests/fixtures/convoy-expected.json`, outside the simulation, so a wrong rule cannot agree with itself. The checksums, one of them over every day of a run, and the 15 texts beside them are pinned from a run that met the values.
- "AI" is the same scripted orders with another mark. It says nothing yet about how an AI decides.
- A second checksum leaves out who decided. Without it, equal effects of a player and an AI could not be shown.
- Every run stops at midnight to be compared, so the runs cover steps up to one day. A unit test covers one step across all midnights.
- If two runs differ, both are repeated in steps of one minute from their last equal day, and the first differing value is named.
- Independent review found that a second run into the same folder judged the old results, and that nothing proved a run used its time step or the save it had stored. Both are measured and checked now.
- Review of pull request 13 led to three fixes here. A scenario is refused if a leader without a ship promised to meet elsewhere, or if a promise joins posts of another government than the convoy. An order instructed by a missing leader no longer causes a draw for fuel. Pull request 15 completes this: only fleets whose orders can be carried out draw lots.
- `samples/convoy-default.json` shows the fleet sailing on its own order after the leader did not answer.

## 2026-12-22 · People, promises and reports

Merged at 20:56 UTC, pull request 13.

Posts have holders, a leader's commitments and convoy promises are judged once, trust follows from who caused a miss, and an officer writes one letter with a deadline. Every event states who learns of it and why. See [ADR-0006](adr/0006-people-and-promises.md).

- `RulesVersion` is 3, so older saves are refused. v1 results are unchanged.
- Review of the previous step found that a ship sent to another government's port could never leave. Such orders and such scenarios are now refused.
- A saved waiting order could disappear unnoticed. The numbers must now reach the last order of the office.
- The first version always blamed an absent leader for a missed meeting. Both people are now judged alike, by planned times.
- Events with their observers cost time and space. With 1,000 ships that each sail daily for 30 days, a v2 campaign takes 0.89 s instead of 0.29 s, a save 28.8 MB instead of 6.9 MB, and a load 0.93 s instead of 0.31 s (one run each, one machine).
- The first run of removing 106 rules one at a time found 35 that no test noticed, and a save with the same deadline twice that loaded and would have crashed. 99 are noticed now. The last changes no result.
- Independent review found three ways to learn something hidden: a forecast, the reason of a missed meeting, and the code that refused a stranger's answer to a letter. A forecast now goes only to those who answer for the item. Two kinds of edited save loaded and then crashed a forecast. Loading now compares events with the log, the judgements and the letters.
- The convoy samples now include the answer to the letter. The command-line check also pins two observers' reports.

## 2026-12-22 · Offices, fuel and convoys

Merged at 15:48 UTC, pull request 12.

v2 worlds are playable for voyages. Offices give orders, a convoy sails with named escorts, fuel is taken once and an interruption delays a convoy at sea. See [ADR-0005](adr/0005-offices-and-voyages.md).

- `RulesVersion` is 2, so older saves are refused. The stored v1 save differs only in that number, and its replay still ends at the same checksum.
- `samples/names-voyage.json` has a new checksum with an unchanged log. Orders of one minute now share one event, so fewer sequence numbers are used.
- With 2,000 escorts for 365 days, a save takes about 1.9 s instead of 1.4 s and a load 4.8 s instead of 3.8 s (three paired runs against the previous step). Simulation speed is unchanged. The cause is not measured. Wider log records are likely.
- Review found edited saves that loaded and then crashed or delayed a convoy twice. Loading now accepts only orders that could have been given, and each disruption once.
- The three convoy samples pin on time, one escort at home and interrupted.

## 2026-12-22 · Scenario v2

Merged at 05:41 UTC, pull request 11. Pull request 10 closed small gaps before it.

Voyages that cost fuel and orders that come from an office need facts v1 does not have. v2 adds them beside v1, which keeps its results. See [ADR-0004](adr/0004-scenario-v2.md). The reader and checks came first.

## 2026-12-22 · First playable version started

Goal: a deterministic simulation kernel proven by one escort sailing one route, playable on the desktop and identical in the headless host. It uses scenario v1 without new fields. Delivered in four reviewable steps.

1. Guardrails: unit test project, enforced boundaries, macOS CI and reader fixes.
2. Kernel: clock, event order, orders, random streams, one voyage.
3. Saves: encode, restore, replay and recovery from damaged files.
4. Desktop: pause, speeds, dispatch, status, save and load.

Decisions: [state and determinism](adr/0001-immutable-state-and-determinism.md), [time and event order](adr/0002-time-and-event-order.md), [save format](adr/0003-save-format.md).

### Desktop

Review found that the first control check missed 8 of 9 deliberate breakages. It now catches 14 of 14. A check that has never failed proves little.

The desktop host turns real time into whole minutes and holds no rules. The check runs the sample script through the scene at two speeds and compares both with the pinned command-line checksum. A second scripted run presses the real buttons, saves, loads and compares. Neither replaces a person trying the window.

### After the first trial

- After a pull, the engine started an outdated build and failed with "Script inherits from native type". `tools/play.sh` builds first, and the check proves that it replaces an outdated build.
- Every pinned checksum used plain ASCII names, so a change in text escaping would have gone unnoticed. `samples/names.json` pins unusual names in the command-line host, the scene and the app. The encoder is now set explicitly and writes the same bytes as before.

### macOS app

`tools/package.sh` exports the app and keeps it only if the app itself passes the desktop checks, started from an empty environment. The export brings its own .NET 10 runtime, while the editor here runs on .NET 11. Both reach the pinned checksum.

- Without `Desktop.sln` the engine logs errors, exits 0 and writes an app with no game code.
- The engine rewrites a project file that inherits its target framework, so `Desktop.csproj` repeats it. The script fails if the export changes a source file.
- CI does not run this. The templates are a 1.2 GB download, and macOS runners have been scarce.

### Kernel measurements

Release build, Apple M5, 24 GB, .NET 11.0.1. One run per row of `bench`, a synthetic shuttle load with one order per departure.

| Escorts | Days | Events | Days per second | Live memory | Save size | Save | Load |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 100 | 365 | 126,410 | 1,184 | 18 MiB | 11 MiB | 0.09 s | 0.32 s |
| 2,000 | 365 | 2,528,222 | 70 | 348 MiB | 211 MiB | 1.4 s | 3.6 s |
| 20,000 | 30 | 2,074,534 | 4.8 | 297 MiB | 174 MiB | 1.1 s | 3.1 s |

Most memory and save size is the log. Run this after touching the order path: it exposed a preview that replayed every waiting order, which the tests did not notice. The load has no economy, planning or combat, so it is not a forecast.

### Baseline findings

- The reader accepted duplicate property names although the contract forbids them.
- A newer schema version with an unfamiliar field was reported as `INVALID_JSON`, hiding the version mismatch.
- Identifiers padded with spaces counted as distinct.
- The scene check cannot see an exception lost in an unobserved background task, because the engine does not log it.
- Godot exits 0 after an unhandled exception in a scene, so an exit code alone proves nothing.
- Code targets .NET 10 but the Godot editor can run it on .NET 11. Results must not depend on the runtime version.
