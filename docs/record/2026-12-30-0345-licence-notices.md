# The app shows the licences of what it contains

A release check found that the packaged app holds the Godot Engine and the .NET runtime without their notices. Both licences ask for them in every copy.

- **Licences** on the first page shows all texts. It works without a network and in an app that was only copied.
- **Almost no text is kept by hand.** The engine knows its own notices. For .NET the build takes the two files from the runtime package that goes into the app. So an update of either brings its own notices.
- **By hand:** MoltenVK, SPIRV-Tools and cereal. They are in the engine's program for the Mac and missing in its own list. Look again when the engine is updated.
- **The check of the package fails without them,** because it opens that page inside the app and looks for words of each part.
- In a checkout the page says that .NET is the one installed on the computer.
- [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md) says the same for readers of the repository.
- **Open:** this repository has no licence for the game itself. That is for the owner to choose.
