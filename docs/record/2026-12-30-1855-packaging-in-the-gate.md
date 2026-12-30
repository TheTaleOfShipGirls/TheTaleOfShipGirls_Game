# The gate can package the app

[Pull request 94](https://github.com/TheTaleOfShipGirls/TheTaleOfShipGirls_Game/pull/94) added a script that the engine loads before all others. In a fresh clone it was not built yet, so the export failed. Only a person noticed, because no check packages the app.

- **`python3 tools/gate.py <number> --package`** also runs `tools/package.sh` in a new folder of its own, where nothing was built, and shows the errors if it fails.
- **Only on request,** because it takes about two minutes on a quiet Mac and needs one with Apple Silicon.
- **The gate says when it is needed:** if a pull request changes a file that only packaging proves, such as `project.godot`, the row `package` asks for it. It does not refuse.
- **Proven on the old fault:** without the repair of pull request 94 it fails after 9 seconds and names the script.
- **Open:** hosted checks still do not package. A script that is loaded in another way than by those files would not be asked about.
