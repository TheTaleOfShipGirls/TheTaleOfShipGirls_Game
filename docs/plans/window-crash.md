# The window must not crash when .NET clears its memory

**Status:** built with this pull request. Figures: see the pull request.

## The fault
On a busy computer the convoy window crashes or stands still for good, in the middle of play as well as while it closes. It is shown in three ways: `Disposable not registered`, `attempted to call a UnmanagedCallersOnly method from managed code`, and signal 11.

**The likely cause,** as described in [godotengine/godot#125385](https://github.com/godotengine/godot/issues/125385) and [#123707](https://github.com/godotengine/godot/issues/123707): Godot 4.8 passes native code a bare pointer into a text, list or event that .NET frees on a second thread. If .NET clears its memory again in that moment, it can move the object. Native code then writes to the old place. Our own runs fit this. They do not prove it. No released engine has a fix.

## The repair
`Cleaner` is a node that Godot loads before any window, so no page has to know about it.

1. It asks .NET not to clear while a frame runs, for up to 128 MB of new objects.
2. After 8 MB, about twelve times that a page is drawn anew, it clears between two frames and waits until everything found is freed. That takes about 10 ms.
3. When the window closes it does so once more, because the engine reports events that are not freed by then as errors.

## Examples
| | What happens | What is seen |
| --- | --- | --- |
| W1 | A frame allocates 2 MB, 5 MB since the last clearing | Nothing is cleared |
| W2 | 8 MB are reached | One clearing between two frames, shorter than one frame |
| W3 | One frame allocates more than 128 MB | .NET clears by itself, as before. The next frame starts again at step 1. The old risk is there for that one frame |
| W4 | The window is closed | All events are freed, no error is reported |

## What was tried and not taken
| Way | Why not |
| --- | --- |
| Clear seldom (`DOTNET_GCgen0size`) | .NET reads it from the environment only, so an app cannot bring it along. It makes the fault rare and does not remove it |
| No clearing in the background (`gcConcurrent`) | Two clearings can still follow each other closely |
| Only step 1, without a full clearing first | The game took between 3 and 5 GB |
| Clear after 64 MB | Each pause took 54 ms, which can be seen while the clock runs |
| Free every object by hand | The engine makes many of them itself, for example each event of the mouse |
| Another version of the engine | 4.8 is the newest, and 4.7 has the same reports |

## When to remove it
When a version of the engine names a repair of one of the two reports. Take `Cleaner` out and repeat the runs under load.
