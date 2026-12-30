# A crash of the engine while it closes has a name

The convoy check sometimes said `CONVOY_CHECK_OK` and then the engine crashed, on `main` too, on a Mac under heavy load. The gate only said that the check had failed, so it read as a fault of the change.

- **`tools/scene.sh` says which it was:** `ENGINE_CRASHED_CLOSING` if one of three known messages came after the line that the scene had to print, else `SCENE_FAILED`.
- **The gate names the part that failed and shows its last lines.** If nothing but such a crash was wrong, it says so.
- **It never passes on it.** A crash may hide a fault, so the check has to be run again.
- **Open:** the cause is not proven. Reports of the same messages, [123707](https://github.com/godotengine/godot/issues/123707) and [125385](https://github.com/godotengine/godot/issues/125385), tell of crashes in the middle of a run too. So a player could meet it.
