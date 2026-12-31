# Ten minutes by hand

Steps 1 to 16 play the convoy. [Steps 17 to 31](#your-world-and-your-pictures) look at your own world and pictures.

A script plays every branch of the convoy sample, but nobody has yet used the window. This checklist is for that. A script also walked its steps once, on 2026-12-24, so a difference is worth a report. Start it as [How to play](play.md) says, and do not read that page's list of outcomes first.

Tick a step if you saw what the right column says. Otherwise note the step, the clock at the top left and what you saw instead. Saving here replaces an earlier save, which stays as the one before it.

| | Do | You should see |
| --- | --- | --- |
| ☐ 1 | Start the program. Make the window larger, then small again | A page "World and convoy" with the world map first and two ways to start the convoy sample. No text is cut off or overlaps |
| ☐ 2 | Press **Calm passage** and wait a few seconds | A map. The clock says "Day 10 · 23:59" and stands still, and the button beside it says "Paused" |
| ☐ 3 | Press **Next: Escort decision** in the top bar | "Instruct First Flotilla (Fulmar)" with two choices. **Confirm the instruction** is pale and does nothing yet |
| ☐ 4 | Read both choices. Pick **Sail with Teal and Plover**, then confirm | "Instruction given." The clock still stands |
| ☐ 5 | Press `1`, then `2`, then `P`, then `P` again, then `P` once more | "Convoy CV-1 has sailed" within about a second. `2` is clearly faster than `1`. `P` pauses, and the second `P` goes on at the same speed |
| ☐ 6 | Press `Cmd+S` (`Ctrl+S` on Linux). Then **Menu**, and `Esc` | "Saved." Then "Leave this run?". `Esc` brings you back and nothing has changed |
| ☐ 7 | **Menu** again, **Leave without saving**, then **Resume the last save** | The first page names the time of your save. The run is back at that time, paused |
| ☐ 8 | Press `3` and watch until the top bar says "Next: Answer Teal's letter". Press `P`, then that button | It takes about twelve seconds. The letter opens and says that the meeting was missed and why |
| ☐ 9 | Press **Explain**, then `3` | First "Answer given: Explain." and that you can change it for one more minute. Then "You answered: you explained. The letter is closed." |
| ☐ 10 | Let it run for about four minutes. Meanwhile open the inbox (`I`), a report in it, the orders (`O`), promises (`R`) and journal (`J`). Press a station and the convoy on the map. Go around with `Tab` and `Enter` only | You can always see which button has the focus. `Esc` closes what you opened last. The clock runs on |
| ☐ 10a | Press **Amber Quay** on the map, then **Marrow** | A page with "M" and "no picture" in a frame at the left, and beside it the post, the place and the standing. **Close** brings the map back |
| ☐ 11 | Wait for the end, on day 31 | The clock stops and "The run is over" appears. "What you decided, and what it cost" says that you sent Teal with the convoy, that you missed the meeting with Teal by it and kept the promise to Lark, and what the other choice was. Below it is the table of runs |
| ☐ 12 | Press **Play again from the save**, then **Interrupted passage**, then `3` without deciding anything | "Go on without an instruction?" The clock stands |
| ☐ 13 | Press **Go on. This is my choice** | The convoy sails. After about five seconds comes "Convoy CV-1 is delayed at sea" |
| ☐ 14 | Close the window with its own button | It does not close. "Leave this run?" appears |
| ☐ 15 | Press **Stay**, then `Cmd+Q` (on Linux close it again), then **Leave without saving** | The same question, and then the program ends |
| ☐ 16 | Start it once more and close it on the first page | It closes at once |

## Your world and your pictures

Another ten minutes. Your world is only there to look at. The officers belong to the convoy sample. A script tried the main steps in a window on 2026-12-26, with a world of 96 stations and 21 nations.

The steps expect a world file that says whose the land is (`holdings`) and whose nations have home waters. In a smaller one, step 22 may find no tinted sea, and a short list does not scroll and cannot be reached with `Tab`.

**Before you start,**

- put your world file where [How to play](play.md#look-at-the-world) says;
- put one picture into an empty folder and name it `officer-a1.png`. It has to be a PNG of at most 4096 pixels a side;
- close the program if it runs, then start it with the full path of that folder in place of the one below. Keep the quotation marks:

```bash
bash tools/play.sh -- --pictures "/full/path/to/pictures"
```

| | Do | You should see |
| --- | --- | --- |
| ☐ 17 | Read the line beside **World map** on the first page | "This is your own world, from" and the place of your world file. If it says "the invented sample" instead, it also says why |
| ☐ 18 | Press **World map** | The whole world. Land has the colours of its holders, and some seas are tinted. Most nations have their name on or beside their land; names that would overlap are left out. At the lower right is a list of all nations |
| ☐ 19 | Compare one nation in the list with the map. Then move the pointer over the list and use the wheel | Each row shows the colour of its land, and at the right the paler one that its home waters would have. A list longer than its box scrolls to the last nation |
| ☐ 20 | Press a station. Then press **Next station** three times | Its name, its holder and its waters above the list. The dot, the land around it and the row in the list have related colours. Each press shows another station, in sight |
| ☐ 21 | Press land, away from a station | "Land of" its nation, and "It goes with" a station. For land that your file gives to no station: "Land of nobody" |
| ☐ 22 | Press **Whole world**. Press a tinted sea, then a plain one | First "Home waters of" a nation, and that no other has stations there. Then "Home waters of nobody" |
| ☐ 23 | Zoom in with the wheel over a crowded coast. Drag the map. Then press **Whole world** | More names appear as you come nearer. A drag moves the map and does not change what is selected. The whole world is back |
| ☐ 24 | Without the mouse: `Shift+Tab` three times, until the map has the frame. Press `+` three times, the arrow keys, then `−`. Then `Tab` until the list has the frame, and the arrow down | The map zooms and moves, and the list scrolls. You can always see what has the focus |
| ☐ 25 | Press `Esc`, then **Calm passage**, then `M` | The world again, with the top bar of the run. It says "This world does not have the convoy's stations." and shows no convoy |
| ☐ 26 | Press `M` again | The convoy's own map with its six ports |
| ☐ 27 | Press **Amber Quay**, then **Teal** | Your picture in the frame, not stretched. What does not fit is cut off at the edges. Beside and below it: post, place, standing, what your office told her, promises and abilities |
| ☐ 28 | Press **Amber Quay** on her page, then **Marrow** | "M" and "no picture" in the same frame, because the folder has none for her |
| ☐ 29 | Press **Menu**, **Leave without saving**, then close the window | The program ends |

**A scenario of your own.** Any scenario without a news delay does. [Look at a scenario of your own](play.md#look-at-a-scenario-of-your-own) has a command that writes one.

```bash
bash tools/play.sh -- --scenario "$HOME/supply-to-look-at.json"
```

| | Do | You should see |
| --- | --- | --- |
| ☐ A | Press **Your scenario** | The nation you lead, where you are and how many ships you have in the top bar. **Yours** is open at the left. No inbox |
| ☐ B | Press `T`, one of your stations, then **Open**. Press `3` and wait for two days, then `P` | Its stocks change at the end of each day, and the clock runs without stutter |
| ☐ C | Go on until a line of news says that something is short, then press `G` | The page of that station. What is short stands first, with a `!` and the day |
| ☐ D | Press `4`, wait for ten seconds, then `P` | About 20 days pass, without stutter. The clock stops at once |
| ☐ E | Press `C`, then a day and **Open**. Needs a file with standing shipments | A line for each route, with its goods and when they are due. Every line can be read |
| ☐ F | Needs a world file of your own that names the scenario's ports. Look at the map, then press `3` for a few seconds | Land in the colours of its nations under the ports, without pressing anything. Dots move along the routes. The line at the lower right goes on with the day |
| ☐ F2 | Drag the map to the left for more than a whole world, then open and close **Yours**, **Nations** and a station | The world comes round again without an edge. No list or page moves the map or makes it smaller |
| ☐ G | Zoom in with the wheel over your own ports, then press land, then `Esc` | The signs grow in two steps, first your ports and then all get names, and the dots become small ships. Borders are clean lines without stairs. A box says whose the land is and lists the colours, and `Esc` closes it |
| ☐ H | Open a port that will run short, then press `B` | A sheet for cargo to it, filled in. It says when it lands and how long both stores then last. The clock stands |
| ☐ I | Press **Once**, then **Send this once**. Press `2` until the landing | The page of the port says what is on its way. After the landing it has more, and the day on which it is short is later |
| ☐ J | Press `B`, then **Send this every day**, then `O`, then `1` | The shipment is in the list with **Change** and **End** |
| ☐ K | Press `Cmd+S` or `Ctrl+S`, close the window, start again, press **Resume your scenario** | The same day and the same shipment, paused |
| ☐ L | Let a day pass, then press **Menu** | It asks first, and offers **Save and leave** |
| ☐ M | **Leave without saving**, press **Start your scenario anew**, let a day pass, press `Cmd+S` or `Ctrl+S`, then `Esc` | "Replace your save?" names the time of your save. After `Esc` nothing is saved, and the first page still offers the old run |
| ☐ N | Needs a file with standing shipments. Press `4` until about Day 45, then `P`, then `C`, and go to the end of the list. Press **Show older** until it is off | Each press brings a week or more, and the list goes on at the first new day. At last it is at the first days with cargo, and "Nothing is older." |

**A world that does not say whose the land is.** On a Mac, this makes a copy of your world file without that part, beside it. Your own file stays as it is.

```bash
python3 -c "import json, os; f = os.path.expanduser('~/Library/Application Support/Godot/app_userdata/Harbor Check/world'); w = json.load(open(f + '.json', encoding='utf-8')); w.pop('holdings', None); json.dump(w, open(f + '-without-holders.json', 'w'))"
```

```bash
bash tools/play.sh -- --world "$HOME/Library/Application Support/Godot/app_userdata/Harbor Check/world-without-holders.json"
```

| | Do | You should see |
| --- | --- | --- |
| ☐ 30 | Press **World map** | All land has one colour. Stations and home waters keep theirs. Above the list: "This file does not say whose the land is." |
| ☐ 31 | Press land | "Land", and "This file does not say whose it is." It names no nation |

Afterwards you can delete the copy. The next start without `--world` opens your own file again.

## What only you can say

Answer in a few words. Any "no" is worth more than a tick above.

1. At step 4, did you know what each choice would cost you before you confirmed?
2. After step 11, can you say who decided what, and why the meeting was missed? Read the end once, then answer without looking
3. Was the end worth waiting for? At which moment did you want the clock to be faster or slower?
4. Was any word unclear, or any text too small to read comfortably?
5. Did anything happen that you had not asked for?
6. At step 18, could you tell at a glance which land is whose? Which two nations look too much alike?
7. Did the map show anything as true that is wrong in your world? Name the step, not the place, if you report it in public
