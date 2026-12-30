# Questions in a large world

**Issue:** the benchmark with 2,000 ships had become five times slower when fleets learned to move (#68), and the default load of 20,000 ships for 30 days no longer ended within 45 minutes.

**Cause:** an order acts in the next minute, so whoever asks whether it is possible wants to know which ships will have landed by then. Each question went through every ship. Before, only the ships of the order were looked at, but the move of a fleet needs the others too.

**Resolution:** the campaign keeps the last answer for as long as the ships and the minute are the same. It is no part of the state and of no save. Asking the schedule for the landings of the next minute was tried first. It was still five times slower than before with 20,000 ships, because many land in the same minute and each question docked them all again.
