# SoundSetup 1.7.3.58

The app volume keys reach a packaged (UWP) app such as Unigram again, without changing what they say about any other app.
1.7.3.57 tried this and was refused in review before it shipped; this build is that fix with the review's items done.

## The bug he hit

Windows+F3 or Windows+F2 with Unigram in front said "ApplicationFrameHost is not playing any audio", and it said the
same while a voice message or video was playing, so an idle session was not the cause.

A packaged app's window belongs to ApplicationFrameHost.exe. `Volume.Foreground` (src/Audio.cs) took the window in front
at face value - its process id, its image name, and that process's package family name - so all three described the host:
no pid match (the app's session reports process id 0), no image-name match (a packaged session's image is empty), and no
package to match (the host has none). `StepApp` found nothing and the window spoke the line above.

1.7.3.34 fixed the packaged-app SESSION, which reads the package family name out of the session's instance identifier.
Nothing ever fixed the packaged-app WINDOW. The per-app path is otherwise untouched since 1.7.3.41, so this is not a
regression from 1.7.3.55 or .56.

## What this build does

- A UWP host window is looked through: `EnumChildWindows` is walked, and only a DIRECT child of the frame is considered
  (a deeper descendant, such as a packaged helper, can never be picked over the app's own frame child). A packaged direct
  child wins; otherwise the first direct child is used. Only ApplicationFrameHost and WWAHost are looked through.
- The app is named by that process ("Unigram"), and the session match then works as it does for every other packaged app:
  the app's package family name against the one inside each session's identifier.
- A silent session is still selectable, and when the app has no session at all the line says "Unigram is not playing any
  audio" with the right name.
- The health log line records the look-through: the window's own pid and image, how many direct child windows were seen
  and their pids, and the app it picked with its package.

## What 1.7.3.57 got wrong, and what changed because of it

1.7.3.57 read the window title whenever no package was found, which is every desktop window, so a desktop app would have
been announced by whatever was on screen ("Gmail - Inbox (3) - Google Chrome"), and that text would have been spoken out
loud. The title is now read only for a host window that has nothing behind it, and `VolumeKeys.Identify` takes a
`hostWindow` flag that gates both the look-through and the title. A desktop app is named by its image, as it always was.
- `VolumeKeys.Name` no longer cuts at the first dot, so a dotted image ("Telegram.Desktop") is spoken whole instead of as
  its first label.
- The dump line says "app pid" rather than "window pid", because that is what it now carries.
- The stray zero-byte, misnamed `SoundSetup--Setup.exe.sha256` at the tree root is deleted; the updater's own
  `SoundSetup-<version>-Setup.exe.sha256` is the one the build writes and the package ships.

## Verified, and not verified

Verified here, by running it: the app suite (826 PASS lines, ALL PASSED; 825 distinct checks, one of which runs four
times inside a loop). Two negative controls: with the title gate removed, exactly the three desktop-title checks fail;
with the look-through removed, five host checks fail. The check that passes a look-through value to a NON-host window
passes with and without the fix, so it is a guard against a future mistake, not a control, and it is not counted as one. The filter's
shell null test against the 1.7.3.48 reference tree: 42 output buffers byte-identical, 67,680 samples, max |old - new| =
0.0. The filter source differs from 1.7.3.56 only in the version string. The shipped binaries were checked from the
artefact, not the tree: the DLL out of the finished Setup.exe and out of the portable zip, and the app's own version.

NOT verified here, because it needs his machine: that `EnumChildWindows` finds Unigram's frame child on his Windows build,
and what the keys say with Unigram in front. If the look-through finds nothing, the health log line says "0 direct child
window(s)" and the app is named by its title; that is the signal to switch to the App User Model ID route instead.
