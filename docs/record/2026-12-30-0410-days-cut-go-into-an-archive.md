# Days that were cut go into an archive

Part 3 of the [bounded history](../plans/bounded-history.md), which had to land before battles and before a long scenario is played with orders.

- **A day that is cut waits in memory until the next save,** which writes it to a folder beside the saves first. A stop between the two loses nothing. Only a campaign whose host asks for it keeps days, so one without saves does not grow.
- **`Campaign.Earlier` gives older reports in pages of 100,** and says before which day nothing can be shown if a part is missing or damaged. In random campaigns the pages and the kept reports together are what a campaign without a cut has, for every reader.
- **The form of a save did not change.** The name of the newest part has been in it since the cut was built.
- **Found by the tests:** the oldest part has no part before it, and was first taken for a damaged one.
- The command line can print all reports of a run that was saved on the way. The windows do not ask yet.
