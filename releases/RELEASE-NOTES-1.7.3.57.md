# SoundSetup 1.7.3.57

The app volume keys reach a packaged (UWP) app again, Unigram first among them. No change to the filter, the audio path
or anything else.

## What he hit

Pressing Windows+F3 or Windows+F2 with Unigram in front said "ApplicationFrameHost is not playing any audio".

## Why

`Volume.Foreground` (src/Audio.cs) took the window in front at face value: its process id, its image name, and the
package family name of that process. A packaged app's window belongs to ApplicationFrameHost.exe, and the host is not a
packaged process, so all three of those described the host: no pid match (the app's session reports process id 0), no
image-name match (the session's image is empty), and no package to match against (the host has none). `StepApp` found
nothing, returned null, and the window spoke the "not playing any audio" line with the host's name in it.

1.7.3.34 fixed the packaged-app SESSION - it reads the package family name out of the session's instance identifier -
but nothing ever fixed the packaged-app WINDOW. It worked only when the window in front happened to be the app's own
process. The per-app path is otherwise untouched since 1.7.3.41, so this is not a regression from 1.7.3.55 or .56.

## What it does now

- A UWP host window is looked through: the app behind it owns the content window inside it, and that process is where
  the image name and the package family name come from. Only the known hosts are looked through (ApplicationFrameHost,
  WWAHost), so an ordinary desktop app's child windows are never mistaken for the app in front.
- The app is named by that process ("Unigram"), or by the window title when nothing better is available, and never
  "ApplicationFrameHost".
- The session match then works exactly as it does for every other packaged app: the package family name from the app
  against the one inside each session's identifier. Two apps sharing one host are told apart by those identifiers, and
  all of the app's playing sessions are turned together, as before.
- A silent session is still selectable: with nothing playing, the best silent session of that app is turned. When the
  app has no session at all (Windows makes one only while the app plays), the line now says "Unigram is not playing any
  audio" with the right name.
- The health log line now also records what the look-through found (host pid and image, the app's pid and image, and its
  package), so a machine that still does not respond can be read from its own log.

## Tests

Eight new checks in the app suite, and the negative control was run: with `VolumeKeys.Identify` put back to the old
behaviour, five of them fail (the resolution, the end-to-end pick, the title fallback, the hosted desktop app, and two
apps under one host); with the fix they pass. The whole suite is ALL PASSED.

The old path is kept as a check in its own right: a host window with no package finds nothing, which is the sentence he
heard. That check passes before and after, and it is there so the bug is written down rather than remembered.
