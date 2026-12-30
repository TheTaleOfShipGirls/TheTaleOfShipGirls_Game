# Dates after a recall, and files of a killed save

Two findings of the tests by hand, repaired.

- After a recall the reports of that ship still named the old end of her stay and the old day at home. Every later report copied what was said when she sailed. They now have the dates of the recall. Reports that a save holds already keep the old ones.
- A save that is killed while it writes a cut day left a half-written file in the history folder for ever. The next save that writes a day deletes such files if they are more than an hour old, because another program may still be writing.
