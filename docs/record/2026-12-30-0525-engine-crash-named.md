# A crash of the engine in the check has a name

The engine sometimes crashes in the convoy check, on `main` too, on a Mac under heavy load. Most of these crashes came in the middle of the check, some after it had said `CONVOY_CHECK_OK`. The gate only said that the check had failed, so it read as a fault of the change.

- **Such a run says nothing, good or bad.** It hides whatever the check had not reached.
- **`tools/scene.sh` says which it was:** `ENGINE_CRASHED` if one of three known messages came and no other error, else `SCENE_FAILED`.
- **The gate plays the scenes again,** three times at most in all, if nothing else was wrong. Only a run that ends with 0 counts. Every try is named, and the last line of the gate says `passed on try 2 of 3` and not only that it passed.
- **It names the part that failed** and shows its last lines.
- **Given up:** a name only for crashes after the last line of a scene. It rested on the belief that the engine crashes while it closes.
- **Open:** the cause is not proven, and it can happen in play. Reports of the same messages are [123707](https://github.com/godotengine/godot/issues/123707) and [125385](https://github.com/godotengine/godot/issues/125385).
