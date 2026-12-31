# Play the convoy sample

You lead the Amber League, an invented state. You make one decision, see what it does and compare it with the other choice. At the fastest speed a run takes four minutes, plus the time you pause to read. Once the convoy is in and the letter is closed nothing more happens, so the last three minutes only wait for the end.

## Start it

**From a checkout.** Install the .NET SDK and Godot named in the [README](../README.md), then run this. On Linux, set `GODOT` as the README says.

```bash
bash tools/play.sh
```

**As a Mac app**, on Apple Silicon. In Godot, first install the export templates: Editor > Manage Export Templates. Then build the app once and open it like any other.

```bash
bash tools/package.sh
```

```bash
open "build/Harbor Check.app"
```

The app still has the name of an older sample. It opens the convoy. It has no signature for distribution, so macOS blocks it on other computers.

**Licences**, at the end of the first page, shows the notices of the Godot Engine and .NET. They go with every copy of the app.

## Play it

1. Choose **Calm passage**. The clock is paused, one minute before the convoy is to sail. The top bar says which nation you lead, where you are, and the time.
2. Press **Next: Escort decision** in the top bar. Convoy CV-1 needs an escort. You promised two ships to Lark at Saltmere, and you promised to meet Teal at Amber Quay at noon. Teal is one of the two.
3. Read what each choice would do, pick one and confirm it. Or start the clock: you are asked once more, and then the fleet's own plan stands as your choice.
4. Let the clock run. Reports come into the inbox. Teal writes a letter and waits three days for an answer.
5. On day 31 the run ends. The page says who decided what, what it kept and broke, and what the other choice was. Below stands a comparison. Play again from the same start and choose differently. The last three different runs stand side by side. A run replaces an earlier one with the same choice and passage, and giving no instruction counts as choosing the fleet's plan. All runs outside the three branches below share one place.

The map lies under everything. **Yours**, at the left, lists your stations, fleets and ships. Press a row to see what you can do with it. What cannot be done now stays there and says why. **Nations** has everybody else with their stations. A list stays open beside a panel, so you can go through it row by row. The bar at the top says whom you lead, where you are, and how many ships you have. Each of these is a button that leads there.

Press an officer's name on a panel, or **About** in a list, to open that officer's page: post, whereabouts, standing with you, what your office told her, promises and abilities.

**Send one ship** does not settle the escort decision. You are still asked, and the fleet's plan still stands if you give no other instruction. If the ship you sent is one of its two, the plan is refused and no convoy sails.

To stop on the way, save. **Resume the last save** on the first page goes on from there.

| Key | Does |
| --- | --- |
| `P` | Pause and go on |
| `1` `2` `3` | Slow, normal, fast |
| `4` | Fastest, two days a second. Only in a [scenario of your own](#look-at-a-scenario-of-your-own) |
| `I` `O` `R` `J` | Inbox, orders, promises, journal |
| `Q` | Show or hide the list of what is yours |
| `T` `F` `H` | The same list at your stations, fleets or ships |
| `N` | The nations and their stations |
| `C` | What merchant ships carried on each day. Only in a [scenario of your own](#look-at-a-scenario-of-your-own) with an economy |
| `M` | The whole world |
| `V` | Whose land and seas these are. Only on a map of your own world |
| `B` `S` | On the page of a port in a [scenario of your own](#look-at-a-scenario-of-your-own): bring cargo here, send cargo from here. `+` and `-` then change the amount |
| `G` | Go to what the line of news is about |
| `Esc` | Close what was opened last |
| `Tab`, `Enter` | Reach and press any button without a mouse |
| `Cmd+S`, `Ctrl+S` | Save |

Saves lie outside the checkout. On a Mac that is `~/Library/Application Support/Godot/app_userdata/Harbor Check/saves`, for the app and the checkout alike.

## Look at the world

**World map**, the first button on the first page, opens a small invented world. In a run, `M` shows the convoy on it, moving along its route as the clock runs. It goes by the plan the leader was told, so a delay stops it only when she hears of it.

Drag the map to move it and use the wheel to zoom, or the arrow keys, `+` and `-`. Press a station for its name and holder, or the sea for its zone. **Next station** goes through them all without a mouse. Nothing can be ordered there yet.

**The map of a run** goes by your world too. If your world file names any port of the run, by the same identifier, the run has one map: that world's land in the colours of its nations, and on it the ports, routes, convoy and cargo. It fills the window and goes round without end to the left and right. The first view has your own ports in its middle. **Colours** or `V` opens and closes the list of colours, and so does a press on land or sea, which also says whose it is. The list and a page take the same place, so each closes the other. A port that it does not name is not drawn: a line at the lower edge says which, and the lists still have it. If it names none, the convoy sample keeps its own drawing. The world that comes with the program changes nothing there.

Your ports have a thick magenta ring, and those that build ships are filled. Ports of others are smaller, with a thin dark ring. From afar only your ports with a yard have names, and the port where you are. If you have no yard, all of yours do. Come nearer with the wheel, a pinch or the **+** button. First all your ports get names, and those that you trade with. Then everyone does, and yours tell their fuel and ships. The port whose page is open has a second ring, and its routes are magenta. From afar the map shows only routes that your standing shipments use, if you have any. A sign can be pressed a little beside it too. Drag the map to move it. Without a mouse, press `Tab` until the map has a frame, then use `+`, `-` and the arrow keys. `Enter` says whose land or sea lies under the cross in the middle of what no panel covers. Where room is short, those nearest to the middle get their names first. **World** or `M` goes back, and **Show the convoy** finds it. A port that you open from a list comes into sight beside the panels by itself. The convoy sample's own drawing does not zoom.

**Each small ship on the map is a cargo** that you were told has sailed, with its bow where it goes. From afar it is a dot. It moves with the clock and stands where its plan has it. Press it for all cargo of the day it sailed. The line at the lower right counts what sailed and landed on the newest day and what is at sea. Press that for the day's list. It makes room while a page is open.

Land has the colour of the nation whose station it goes with, and a tinted sea is home waters: one nation has at least two stations there and no other has any. The tint fades towards the open sea, which is nobody's. A darker band runs along every coast and says nothing. Press land or sea to read whose it is. Each colour is in the list at the lower right.

**To always play with a world of your own,** put its file, named `world.json`, into the folder that holds the `saves` folder. On a Mac that is `~/Library/Application Support/Godot/app_userdata/Harbor Check/world.json`. The first page says which world is loaded and where the program looked. If your file cannot be used, the page names it, says why and opens the sample.

To see another world once, give the full path of a [world file](../contracts/README.md#world-file-v1):

```bash
bash tools/play.sh -- --world /full/path/to/world.json
```

```bash
open "build/Harbor Check.app" --args -- --world /full/path/to/world.json
```

## Look at a scenario of your own

The window can open a [scenario file](../contracts/README.md) of yours. You lead one of its nations, let days pass, and see what your stations have, what will run out and when. You can send cargo between ports. Warships cannot be ordered yet.

```bash
bash tools/play.sh -- --scenario /full/path/to/scenario.json --government gov-b
```

**To open it without Terminal,** put the file, named `scenario.json`, into the folder that holds the `saves` folder, beside a `world.json` of your own. On a Mac that is `~/Library/Application Support/Godot/app_userdata/Harbor Check/scenario.json`. If the folder is not there yet, start the program once. Then start the program: the first page has **Your scenario** and says where the file is. You lead the first nation in the file that has a leader. A file named with `--scenario` comes first.

- `4` or **Fastest** passes two days each second, so a year takes about three minutes. `P` stops it at once.
- **Send cargo.** Open a port and press **Bring cargo here** or `B`. The sheet is filled in with what the port lacks and with a port that can send it. Change what you like, or press another port of yours on the map. The sheet says when it lands and how long both stores then last, if nothing else changes. If it cannot be sent, it says why. The clock stands while the sheet is open.
- **Every day or once.** What goes every day sails after each midnight until you end it. `O` or **Orders** lists it, with **Change** and **End**, and what became of your orders.
- **Save** as in the convoy. **Resume your scenario** on the first page goes on from there. Each scenario file and each nation has a save of its own. **Start your scenario anew** begins another run, and the first time you save that one, it asks before it takes the place of your save. **If you change the scenario file,** it counts as another scenario and starts without a save. The old save stays in the `saves` folder, and it is offered again when the file is exactly as it was.
- `C` or **Reports** lists the days on which merchant ships of yours, or for you, sailed or landed. Open a day for a line for each route, with the goods and when they are due. The list has the days that the run still holds, as a rule the last 30. **Show older** at its end reads the ones before, a week or more with each press. After a midnight they leave the list, and a press brings them back.
- The first page has the button **Your scenario** above everything else. If the file cannot be used, the page says why there.
- `--government` takes the identifier of the nation you want to lead. Without it, you lead the first one in the file that has a leader. To lead another, close the window and start it again with its identifier. The top bar says whom you lead.
- With an economy, the bar also says how many of your stations are short of nothing they use each day, and how many of the standing shipments that were due at the last midnight sailed.
- The ports lie where your world file has the same identifiers. A port without a place is not drawn, and the lists have them all. Only the identifiers of the invented samples have places without a world of yours.
- To name a world file for this start only, add `--world /full/path/to/world.json`.
- The variables `MARITIME_SCENARIO` and `MARITIME_GOVERNMENT` do the same as the options.
- **Refused:** a file whose news take time (`newsDelay` above 0), one of version 1, and one with scripted test data (`fixture`).

A station of yours then reads like this, on the first day:

```
Stores     Now
Supplies   80 t, 10 kept back. Uses 7 a day. Short on Day 12
Fuel       120 t, 20 kept back. Uses 3 a day. Short on Day 41, sooner if ships load here
Yard       None
```

What a shortage or a lack of material has stopped stands first, with a `!`. The list **Yours** marks every port of yours that lacks something. The sample `supply.json` is such a scenario, but it has test data and a news delay. This writes a copy without both to try:

```bash
python3 -c 'import json, os; s = json.load(open("samples/supply.json", encoding="utf-8")); s.pop("fixture"); s["newsDelay"] = 0; json.dump(s, open(os.path.expanduser("~/supply-to-look-at.json"), "w"))'
```

```bash
bash tools/play.sh -- --scenario "$HOME/supply-to-look-at.json"
```

## Pictures of officers

The program has none of its own and shows initials. It can show yours. Put PNG files into one folder, each named after its picture in the scenario, and give the folder's full path. A picture is cut to 4 by 5 about its middle. The variable `MARITIME_PICTURES` does the same as the option.

```bash
bash tools/play.sh -- --pictures /full/path/to/pictures
```

In the convoy sample the names are `officer-a1.png` for Teal, `officer-a2.png` for Marrow, `officer-a3.png` for Lark and `officer-a4.png` for Fulmar. A missing or broken file, or one of more than 4096 pixels a side, shows the initials. After you change a file, start the program again.

## The three branches

| Branch | Passage | Your decision |
| --- | --- | --- |
| Both sail | Calm | Teal and Plover sail. This is the fleet's plan |
| Teal stays | Calm | Only Plover sails |
| Both sail, interrupted | Interrupted | Teal and Plover sail, and something happens at sea |

Giving no instruction is a decision too. It sails like the first branch, or like the third in the interrupted passage, and counts as your choice. You can also keep Teal at home in the interrupted passage, or send single ships. The sample has no pinned result for that.

<details>
<summary>What happens in each. Play first.</summary>

| | Both sail | Teal stays | Both sail, interrupted |
| --- | --- | --- | --- |
| Convoy arrives | Day 11 · 20:00, 4 h early | Day 11 · 20:00, 4 h early | Day 12 · 08:00, 8 h late |
| Fuel used | 24 t | 12 t | 24 t |
| Promise to Lark | Kept | Partly kept, one ship short | Missed, because of the interruption |
| Meeting with Teal | Missed, by your order | Kept | Missed, by your order |
| Teal | Cooler | Warmer | Cooler |
| Lark | Unchanged | Cooler | Unchanged |

The delay costs you nothing with Lark, because you did not cause it. It does not excuse the meeting either: Teal would have been at sea at noon without it.

</details>

## What still needs a person

[Ten minutes by hand](hand-test.md) is a checklist for a person. Its second part is about your own world and pictures.

Scripts play every branch with clicks and with keys, and measure every screen for size, contrast and overlap. They cannot tell

- whether the texts are clear, and whether you can say afterwards who decided what and why;
- whether three speeds feel right, and whether anything moves too fast to read;
- whether the window closes as you expect with its own button and with `Cmd+Q`. It should ask first while a run is open, even one just saved. It closes at once on the first page and after a finished run that was stored;
- whether it looks right on your display, and after you make the window larger;
- whether a screen reader can use it.

On Linux, scripts play it in a window on a virtual display with a software renderer. A real Linux display and Windows are untried.
