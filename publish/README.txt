SoundSetup 1.7.3.59, by JC Fries Studio
Read me first

SoundSetup turns a stereo microphone, like a Realtek microphone, into one clear channel (mono), so other apps hear all of you. It has an equalizer and a compressor to make your voice sound better. SoundSetup was called MicTune before this version, and Mono Mic before 1.2.0. Version 1.2.0 brought automatic updates from GitHub; this version brings the SoundSetup name, and your settings come with it. Everything else works as in Mono Mic 1.1.1, with the same shortcuts.


INSTALLING

1. Run SoundSetup-1.7.3.59-Setup.exe.
2. Windows SmartScreen may say "Windows protected your PC", because SoundSetup is not signed with a paid code-signing certificate. This is expected. Press Tab to "More info" and press Enter, then press Tab to "Run anyway" and press Enter. Then choose Yes when Windows asks for administrator permission.
3. The Setup pages: Welcome, then the install folder (Program Files\SoundSetup is fine), then the parts to install:
   - SoundSetup (required).
   - Desktop shortcut. Not checked by default.
4. SoundSetup carries its own .NET runtime (new in 1.6.2), so there is nothing else to install and no download page. Setup is about 50 MB because of that.
5. On the last page, "Open SoundSetup now" is checked. Press Finish.

SoundSetup is then in the Start menu, in a folder called SoundSetup, with "Read me first" and "Uninstall SoundSetup" next to it. It is also in Settings, Apps, Installed apps, with the publisher JC Fries Studio.


INSTALLING OVER MONO MIC OR MICTUNE

If you already have SoundSetup or MicTune (its name before 1.7.3.9), just run this Setup. You do not need to uninstall
anything first.

Since 1.7.3.15 the program lives in C:\Program Files\SoundSetup. If yours is in the old C:\Program Files\MicTune
folder, Setup moves it: it reads the old folder from the uninstall entry, installs everything into the new folder,
points the microphone filter's registration at the new copy, and takes the old program, its uninstaller and the rest of
the old folder away. The microphone filter in the old folder cannot be deleted while Windows audio has it loaded, so
Windows removes what is left, and then the folder itself, the next time the computer starts. The last page says so and
offers Restart now.

You keep one app: the same entry in Installed apps, with the same identity, now pointing at the new folder. Your
settings, shortcuts, start-with-Windows choice and logon task come along. If you chose another folder yourself, with a
different name, Setup keeps that folder and does not move it.


Just run the SoundSetup Setup. You do not need to uninstall Mono Mic first. Setup:
1. Closes Mono Mic if it is running, so it lets go of the Ctrl+Alt+M hotkey.
2. Removes the Mono Mic program, its Start menu folder, its desktop shortcut, its start-with-Windows entry and its entry in Installed apps.
3. Moves your Equalizer APO setup from Mono Mic to SoundSetup: the same microphone, mode, volume, Best quality result, equalizer and compressor. The old Mono Mic lines and plugin are taken out of Equalizer APO, so your microphone is processed once, not twice.
4. The old Mono Mic start-up entry is removed. SoundSetup has its own optional start with Windows (see MUTE HOTKEY below).
When SoundSetup opens the first time, it copies your settings from Mono Mic (from %APPDATA%\MonoMic to %APPDATA%\SoundSetup), and Status says "Mono Mic is now called SoundSetup. Your settings came along." The old settings file is left where it was.
If you used the portable Mono Mic (MonoMic.exe) with no installer, you can delete MonoMic.exe after installing SoundSetup. If you use the portable SoundSetup instead, close Mono Mic first (Exit in its notification area menu), or Ctrl+Alt+M stays with Mono Mic.


AUTOMATIC UPDATES

SoundSetup checks for a newer version on its GitHub page, https://github.com/JC-Fries-Studio/MicTune/releases . It needs no GitHub account.
- When it checks: 20 seconds after SoundSetup starts, then about once a day while it runs.
- When a newer version is out, a message opens with the new version number and what is new. NVDA and JAWS read it. Choose Update now (Alt+U) or Later (Alt+L). If SoundSetup is only in the notification area, nothing is shown over your work: the message opens the next time you open the SoundSetup window.
- Update now downloads the new Setup, checks it against its SHA-256 checksum file from the same release, and installs it quietly. If the checksum file is missing or does not match, SoundSetup deletes the download and installs nothing. Windows asks once for administrator permission: choose Yes. SoundSetup closes, updates, and opens again by itself, in the notification area or with its window, as it was. Your settings and start-with-Windows choice are kept.
- Later: SoundSetup does not ask about that version again for a day. You can update any time with Check for updates.
- Check for updates (Alt+O) checks right away, and always tells you the result: you have the newest version, no internet, GitHub busy, and so on. Automatic checks stay silent when there is nothing new or something goes wrong.
- To stop automatic checks, uncheck "Check for updates automatically" (Alt+I). Check for updates (Alt+O) still works.
- GitHub allows about 60 checks an hour from one internet connection. If that is used up, Check for updates says when to try again.


WHAT IS NEW IN 1.7.3.56

The numbers the filter reports are now the numbers for the stream you have open.

- Before, some of them were only written when a stream ended, so a diagnose run taken while you were hearing the filter
  described the stream before it. That is why a report could say the noise removal was off while you could hear it
  working. Those numbers are now written every two seconds while the microphone is open.
- Diagnose separates two things that used to be one: what the filter was told to do, and what it is doing right now. If
  they disagree, the report now says so.
- The block-time line separates the filter's own time from the time it waited on a VST plugin, so a dropout can be
  blamed on the right one.
- The loudness figure is the loudest moment of the whole stream, not the last block, so it no longer reads 0 because the
  stream happened to end quietly.
- Diagnose prints the per-microphone settings profile in full, and the mono line now says which channel your weights
  actually copy.


WHAT IS NEW IN 1.7.3.59

The own mic filter can now be updated without restarting the computer, and Remove can no longer tell you it worked when
the filter is still on your microphone.

- Updating: the installer stops the Windows audio service, which lets go of the filter, puts the new one in place, and
  starts the service again. If Windows will not let go, it does what it did before and says a restart is needed.
- Remove: it now checks what is actually attached instead of trusting its own record. If anything is left it says so and
  points at recovery\recovery.bat. It used to say "Removed" when its record was missing, even with the filter still on.
- If a removal fails, the uninstaller keeps your record and the recovery folder instead of deleting them.
- If the audio service does not come back after an install, SoundSetup says so and tells you to restart, instead of
  saying "Installed".
- If your settings cannot be saved (a full disk, or another program holding the file), SoundSetup says so once instead of
  losing them quietly.
- If Windows is still running an older filter than the one you installed, the status line says so and tells you what to do.


WHAT IS NEW IN 1.7.3.58

The app volume keys work in packaged apps again, Unigram first among them, and nothing else about them changed.

- Before, pressing Windows+F3 or Windows+F2 with Unigram in front said "ApplicationFrameHost is not playing any audio".
  A packaged app's window belongs to a Windows host process, and the keys were reading the host's name and identity
  instead of the app's.
- Now the host is looked through to the app inside it, so the keys name the app (Unigram), find its sound, and turn it.
- If the app is not playing anything at the moment you press, the line says so with the app's name, not the host's.
- Every other app is announced exactly as before, by its program name, never by the title of its window.


WHAT IS NEW IN 1.7.3.54

Back to plain noise removal, plus the fixes from 1.7.3.52, and a set of numbers you can send me.

- The block that was passed through in 1.7.3.53 is gone. It did not make the sound cheaper to process, and it could put a
  small tick in it. Noise removal is exactly what it was in 1.7.3.52.
- The number the Customize window speaks is now the number the filter is running. Before, after you changed the preset in
  that window, it could say 0 dB while 6 dB was running, and snap the box back to 0 every time you touched it.
- Your settings survive a microphone change, and the box can no longer be left on while the voice clean-up is on.
- If the microphone still cuts in and out, diagnose now writes one line with the numbers that tell us why: the period the
  audio engine gave, how many blocks were processed, the slowest one, and how many took more than half the period. Run
  diagnose while it is happening and send that line; if the slowest block is far under the period, the filter was never
  late and something else on the computer starved the sound.


WHAT IS NEW IN 1.7.3.53

One change: the microphone no longer cuts in and out while the machine is busy, when Neural noise removal is on.

- The speech model costs a little of every 10 milliseconds of sound, and when another program is loading the computer can
  be too busy to give it that little. Before, that made the microphone cut in and out until the program had finished.
  Now the filter gives up the model on the one block that is already late and passes your own microphone through for it,
  so the sound never stops. You lose a fraction of a second of noise removal instead of the whole microphone. Nothing to
  restart: tick the box and it applies at once.
- The filter will not let that give-up pile up: if the machine stays busy, it drops old sound rather than queueing it, so
  the noise removal always works on what you are saying now and never falls behind.
- diagnose now reports how many blocks were passed through and how many were dropped, so a real number can be sent if it
  still happens.


WHAT IS NEW IN 1.7.3.52

Two fixes from a review of 1.7.3.51, both of them things you could have hit yourself.

- Your settings survive a microphone change, properly this time. 1.7.3.51 tried to decide with a timestamp, and it could
  never work, so switching microphone still lost your presets and could overwrite the other microphone's saved settings
  with the current one's. The app now remembers which microphone its settings belong to: switch back to it and they are
  kept, switch to another one and that microphone's own settings are loaded.
- Neural noise removal can no longer be left on while the voice clean-up is on. The Customize window had its own copy of
  the setting and could leave the two disagreeing: the box stayed ticked while the stage was refused, so noise removal
  stopped and nothing said so. It now goes off, and you are told, whichever window you change it in.
- The microphone's own settings keep the preset names, so a microphone that has them reads Voice or Light, not Custom.

WHAT IS NEW IN 1.7.3.51

Four fixes. The neural noise removal now works the way you asked for it, the s comes back, your settings survive a
microphone change, and the microphone stops dropping out while another program loads.

- Neural noise removal runs only while the voice clean-up is Off. While the clean-up is on, the box refuses to stay
  ticked and says so in one sentence: the two remove noise in different ways, and running both at once is what made your
  voice thin. It never changes your preset now, and it never touches the values you set.
- The s comes back. The speech model was taking the sibilants with the noise: measured, 10 decibels off the s with a fan
  in the room, and up to 35 with the stage on its own. The filter now lets the model keep everything below 4.5 kHz and
  passes your own microphone through above it, lined up with the model's own delay, so the s and the top of your voice
  come through untouched and the fan and the room noise still go. Measured, the split is flat to 0.00 dB from 100 Hz to
  19 kHz, so it cannot colour the sound at the corner.
- A new setting in Customize voice clean-up: Neural noise removal, your own voice back, percent. 0 is the speech model
  alone, which is how it starts, so nothing changes until you move it. Higher mixes your own microphone back under the
  model: the ends of words come back too, and more room noise with them. Try 20 or 30 if word endings still disappear.
- Your settings now survive a microphone change. A microphone's own saved settings used to come back as Custom even when
  the values were untouched, and an old one could put back numbers you had changed since. The preset names are saved with
  the values now, and the newer of the two records wins.
- The microphone no longer cuts in and out while another program, like Chrome, is loading. The thread that carries the
  sound now runs at the highest priority Windows gives it, and the garbage collector stays out of its way while the
  cable runs.


WHAT IS NEW IN 1.7.3.50

Three fixes to the neural noise removal, and the box itself has moved to the main window, beside the voice clean-up.

- Neural noise removal and the dB noise reduction can no longer run together. Before, the filter ran the preset's own
  dB reduction underneath the neural stage, so two noise removers worked on the same sound and the voice came out thin;
  it only sounded like itself when the preset was Custom. The filter now forces the dB reduction to 0 whenever the
  neural stage is on, whatever the preset, so there is no state in which both run. The neural stage and the spectral
  reducer are mutually exclusive, and the filter is where that is enforced.
- It never touches your preset values. Ticking the box does not change the preset, the high-pass, the dB, the gate or
  the de-click. If the voice clean-up is Off, ticking it turns the clean-up on, with your values as they are, and says
  so.
- With the voice clean-up set to Off, ticking the box no longer leaves a neural stage running under a clean-up that is
  off. Off means off, for the whole clean-up.
- The box now lives in the main window, right below the Voice clean-up list, and it is the only copy: Customize voice
  clean-up no longer has one, so the two cannot disagree. Tab reaches it just after the Voice clean-up list. Every Alt
  key in the main window was already taken, so it has none of its own: Space ticks it, and it reads checked or not
  checked like the other boxes.
- In Customize voice clean-up, while the neural box is ticked, the Noise reduction box shows 0, which is what the filter
  runs, and it says so when you reach it: not in use while neural noise removal is on. It stays where it is in the Tab
  order. If you change it anyway, the number you type is saved as your own amount and you hear that it is saved but not
  in use, so nothing happens silently, and it comes back when you untick the neural box.
- diagnose now reports what the filter actually ran: the stage on or off, the dB it is really applying to the reducer,
  and the delay in force. If the spectral reducer was left running under the neural stage it says MISMATCH and names the
  1.7.3.49 fault.


WHAT IS NEW IN 1.7.3.49

Noise removal built into the filter itself: the kind you asked for, with no plugin in the way. Nothing changes unless
you tick it.

- Voice clean-up (Alt+Z) has a new box, Neural noise removal (RNNoise). Ticked, the own mic filter takes steady noise
  out of the microphone, a fan, a hiss, a room, with a speech model instead of the dB noise reduction, and the dB box is
  not used while it is ticked. Unticked, which is how it starts and how an update leaves it, the sound is exactly what
  it was.
- It is not a plugin. RNNoise's own code and its model are compiled into the own mic filter, so there is no second
  program, no waiting for an answer, and no block that goes through unprocessed because a plugin was late.
- It adds 10 milliseconds of delay, which is the model's own: at 48 kHz with 10 ms blocks it holds one frame of 480
  samples. An RNNoise plugin has that same 10 ms plus the trip to its host, so this is slightly quicker, not slower.
  The filter tells Windows its delay, so the microphone stays lined up with everything else.
- It works in the own mic filter only. On the virtual cable the box does nothing, and the window says so.
- The hum removal still runs in front of it, and it is still the thing for mains hum.
- diagnose now says whether it is on, what delay it adds, and whether the filter that is running is new enough to have
  it.
- Its licence is BSD 3-Clause: its notice has to travel with the program, so the text and the Xiph.Org copyright line
  are in LICENSES.txt, NOTICE.txt, the About window, and next to the vendored source.

WHAT IS NEW IN 1.7.3.48

The wait budget is yours to set. Nothing changes if you leave it on Automatic.

- The VST window has a new choice, Wait budget: Automatic, or 1 to 5 milliseconds. Automatic is what it does today: a
  third of a block, never more than 3 ms.
- A number you set is used as it is, but the wait is the smaller of that and half a block, and never below 1 ms. On a
  short block it uses less than you asked, and the line under the box says so. Below a 2 ms block the 1 ms floor is the
  limit, so the wait there can be more than half the block.
- The line under it also says how the wait is shared: every running slot gets an equal share, and because the slots run in
  chain order a slot's deadline is its own share plus whatever the earlier slots left unused, so the last slot can have
  the whole wait. That is what to read a slot's miss count against.
- Raising it can help or hurt. While a plugin is late the sound thread is waiting for it on the same machine, so a larger
  budget can let a nearly fast enough plugin answer, or can take time from the plugin it is waiting for. The miss share in
  the same window is how you tell which way it went.
- The sound, the chain, its latency and every setting you already have are unchanged.


WHAT IS NEW IN 1.7.3.47

Two numbers, so you can see what your plugins cost instead of guessing at it. Nothing about the sound changed.

- The VST window and diagnose now say how many blocks went through the plugins unprocessed and what share of the total
  that was, for example: Of 1,254,484 blocks through the plugins, 27,939, 2.2 percent, went through unprocessed because a
  plugin did not answer in time, which can be heard as roughness in the sound. It also says which kind of miss they were:
  the plugin overran the wait budget, or it was still working on the block before, which is the worse of the two.
- Per slot, it says how long the plugin took to answer: about the time half the blocks came in under, and the time 99
  percent of them came in under, over the last ten seconds.
- The times are approximate: they are read from buckets, and a bucket can overstate the real time by up to a fifth.
- They only cover the blocks a plugin answered, so they can tell you whether a plugin fits inside the wait budget, and
  they can never tell you how far over it was when it did not.
- The wait budget itself is unchanged: three milliseconds at a 10 ms block, and a block the plugin misses still keeps the
  dry sound instead of stalling the microphone.


WHAT IS NEW IN 1.7.3.46

One fix: the plugin host is no longer closed and reloaded every time the microphone stream ends, so the noise suppressor
no longer drops out and comes back when another app opens.

- A stream that comes back within five seconds reuses the running plugin host instead of reloading it. If no stream comes
  back, the host closes itself and exits, so nothing is kept running.
- A re-lock on the same format keeps the host too. A stream that changes its rate or channel count still reloads, because
  the host is opened at the stream's format.
- The end of a stream no longer holds the audio engine: it used to wait up to 20 seconds for the host to close.
- The honest edge: if a plugin host is genuinely wedged and takes more than five seconds to close, that one stream can
  fail to start rather than start with no processing, and the app will try again. If an app ever shows no microphone,
  close and reopen the app.
- What does not change: the latency reported to Windows, the sound, and the rule that a slot which keeps failing is given
  up after 32 late blocks.


WHAT IS NEW IN 1.7.3.45

One fix for the VST chain: a plugin that needs a little longer to answer no longer crackles.

- The chain waited a fixed 1 ms for the plugin. A stereo noise suppressor such as RNNoise needs most of a millisecond per
  block on a loaded laptop, so blocks came back late, and a late block is replaced by the unprocessed sound for that
  block, which is heard as crackle. The wait is now up to max(1 ms, a third of a block), at most 3 ms - 3 ms instead of
  1 ms on a 10 ms block.
- What it costs: while a plugin is late the sound thread spins for that time, up to that limit, on one core.
- What does not change: the latency reported to Windows, the sound, and the rule that a slot which keeps failing is given
  up after 32 late blocks.


WHAT IS NEW IN 1.7.3.44

One fix, and it is the one that made 1.7.3.43 unusable. After Windows restarted the microphone stream, the filter could
stop applying any of your settings - equalizer, compressor, gate, hum canceller and voice clean-up all doing nothing -
while the app still showed them switched on. 1.7.3.43 is withdrawn; install this one instead.

- The filter no longer depends on its settings thread to build the chain. If no settings have arrived yet, the first
  block reads them itself and builds the chain from them, so a settings thread that never starts, or that is stuck,
  can no longer leave the chain doing nothing.
- After a stream restart the settings thread publishes its settings again. Before, it compared against the settings it
  had already sent and found nothing new, so the filter kept the settings it had and never picked up another change.
- diagnose.ps1 could not run at all in 1.7.3.43: an apostrophe inside a quoted line ended the text early and PowerShell
  stopped with "Unexpected token 's'". The wording is fixed, and the build now fails if any single-quoted string in that
  script holds an apostrophe or does not close.


WHAT IS NEW IN 1.7.3.43 (withdrawn - use 1.7.3.44)

Four fixes in the VST chain and one in what diagnose shows: a 32-bit plugin could never start, a plugin that crashes every
time was restarted for ever, and a stream restart could leave the filter with no settings thread while the window still
said VST was on.

- A 32-bit plugin could not start from the portable version: the 32-bit host, MicTuneVstHost32.exe, was not in the
  portable zip at all. It is now, and diagnose says which host each slot's plugin needs. (Choosing the right host by
  reading the plugin file's own header was already in 1.7.3.42.)
- A plugin that crashes the VST host every time it loads was started again every three seconds for the whole session.
  A slot now stops after three crashes without a minute of clean running in between, and the window says so and tells
  you the way back: untick and tick the slot again, choose the plugin again, or press Try again. A host that ends
  itself while the microphone is quiet is not counted as a crash.
- When Windows restarts the stream (a volume or mute change, a device switch), the filter is locked again. It used to
  answer "already locked" and never start a second settings thread, so VST stayed off with nothing in the log and the
  window still showing it on. A second lock now sets the stream up again.
- The filter publishes a heartbeat, and diagnose prints it, so a chain that never started can no longer look like one
  that is simply switched off. Diagnose also says which host each slot's plugin needs.


WHAT IS NEW IN 1.7.3.42

One fix: the settings stay applied when Windows restarts the microphone.

- Changing the microphone volume in Windows, or muting and unmuting it, can make Windows create SoundSetup's microphone
  filter again. The new filter reads its settings by itself, but it reads them from the place it can find, and a
  microphone whose Windows id changed, or a filter Windows gave no id, came up on its own defaults while the SoundSetup
  window still showed your settings. That is why the sound went plain and the window looked right.
- SoundSetup now watches the filter's own start counter. Whenever the filter starts again it writes the settings it is
  showing back to it, for the microphone you chose and for the fallback, and says so in the health log. It writes
  nothing while your saved microphone is not connected, so a late USB microphone never gets another one's settings.

WHAT IS NEW IN 1.7.3.41

A batch of fixes from two reviews, most of them inside the VST chain.

- The VST chain's parameter description was wrong, and this is a correction of my own mistake: 1.7.3.39 followed a
  layout for VST2's parameter properties that a review had given me, and I applied it without opening the SDK's own
  header. The real struct is 152 bytes, not 92, and its flags field sits at byte 76, not 20. A plugin that filled it in
  wrote 60 bytes past the host's own stack in MicTuneVstHost.exe, which looks like a host crash, then the retry ladder,
  then "this plugin stopped the host twice" blaming your plugin for our bug. The struct is now copied field for field
  from aeffectx.h, every offset is asserted at compile time, and the test plugin fills the real struct so a wrong layout
  cannot hide again. Anything a plugin's own description said about switches and steps now reads correctly, because it
  was being read out of the label text before.
- The filter's count of how many chain slots are running read the shared block without counting itself in, so the worker
  could unmap it in between. It now uses the same guard the sound loop uses.
- Teardown gives the chain worker a bound it can meet (8 seconds, which covers closing all four slots) and checks the
  answer. If the worker does not come back, nothing is freed under it and no second worker starts.
- The clean reopen after a missed block is limited to one per 30 seconds per slot. Arrowing through a plugin's parameter
  list could ask for it about one time in ten, and a reopen means unloading and reloading your plugin.
- Stages: the bit that is supposed to turn the equalizer, S-boost, compressor and hum canceler off stopped doing
  anything in 1.7.3.32, while the field's own description said 0 passes the sound through. Measured: with Stages 0 a
  +12 dB equalizer and a 12 dB S-boost leave the sound at 0.100 (the input), and with Stages 4 or 7 at 0.398.
- The app's volume is now applied in the same place on the cable path as in the filter: after the voice clean-up, before
  the equalizer. On the cable it used to be inside the mono mix, before the clean-up, so the volume changed what the
  noise gate and the noise reduction saw. Measured at 400 percent: a -60 dBFS hiss comes out 30 dB quieter than before,
  because the gate now hears the hiss and not the volume.
- The volume is divided out of the S-boost detector, in the filter and in the app. It is applied after the equalizer, so
  at 400 percent the detector was hearing room noise 12 dB louder than it is. Measured: a -50 dBFS hiss at 400 percent
  no longer switches the boost on, and a -20 dBFS tone still gets its full 12 dB.
- The VST plugin window announced every value twice: once from the window and once through the main window's status box.
  It now announces once, from the window that has the focus.
- A slot that fails while it is running is now shown as failed. The window used to read the host's report file, which is
  only written when the plugin loads, so a slot that gave up still read as loaded.
- The three-second give-up after a parameter change used to wrap around every 49.7 days and could speak a stale value
  after a slot switch. Both fixed.
- A plugin that hangs inside its own load no longer leaves the slot silently dry: after eight seconds the window says it
  could not start.
- The volume keys' wait is bounded now. If the volume thread is stuck, a press gives up after five seconds and says the
  volume could not be changed, instead of hanging the window.
- Copies of plugin files that no slot uses any more are removed at start, and the uninstaller removes the plugin copies,
  the report and crash files, the filter log and the filter's own settings key, which every earlier version left behind.
- The mute hotkey's failure message pointed at a window that no longer sets keys. It now points at Keyboard shortcuts
  (Alt+0).

WHAT IS NEW IN 1.7.3.40

The volume keys have a thread of their own, and a reused process id can no longer point at the wrong app.

- A volume key press used to wait its turn on the same thread the app uses for recording, playback and device work. With a
  microphone in use, a press could sit behind that job and the window looked hung. The volume keys now run on their own
  thread, so a press never waits behind a recording and a recording never waits for a press.
- The app's memory of which program a process id belongs to is checked against that process's own start time before it is
  used. Windows reuses process ids, and a new program inheriting one would otherwise be spoken and matched by the old
  program's name.

WHAT IS NEW IN 1.7.3.39

Fixes from an independent review of 1.7.3.38. The VST chain can no longer crash the Windows audio service, and the
parameter list now knows what kind of control each parameter is.

- A plugin's shared memory can no longer be taken away while the sound is using it: the sound side counts itself in before
  it looks at the slot, and the chain closes a slot only when that count is zero.
- Closing the chain at the end of a stream now waits for the thread that closes it, instead of guessing three seconds.
- A block that a plugin has not answered is no longer written over: the plugin never sees half of one block and half of
  another, and a slot that missed and came back is reloaded clean.
- Each parameter's kind now comes from the plugin's own description, read the way VST2 defines it, so a switch is a switch
  and a stepped control moves in whole steps instead of hundredths.
- The latency the chain reports is the sum of the plugins that are switched on, read from the chain's own copy.
- The parameter list speaks from its own window as well, so it cannot be silent because another window's message was not
  heard.

WHAT IS NEW IN 1.7.3.38

The volume keys answer at once again.

- 1.7.3.34 made the volume keys reach every app, including packaged (Store) apps, and to do that they surveyed every
  active output device on every press: a new device enumerator, every device's name, every device's session list, and a
  process lookup for every session. On a machine with a headset, a monitor over HDMI and a virtual cable that is tens of
  milliseconds before the sound moves.
- The device list is kept now and rebuilt only when it is older than ten seconds or the default output device has changed
  (a headset plugged in). The app is looked for on the default output device first and the search stops as soon as it has
  been found there; an app playing to another device is still found on every device that has it.
- Process names and package names are kept for half a minute, so no process is opened per session per press.
- The survey is no longer written to the health log on every press, which was disk work on the path where the sound was
  waiting to move. It is written when a press finds nothing, when a press takes longer than 25 milliseconds, and
  otherwise at most once every 30 seconds.
- Every press now times itself and says so in the log: "took 4.2 ms over 1 of 3 devices, 6 sessions".

WHAT IS NEW IN 1.7.3.37

The VST window's parameter list is the way to work now. Reaching a parameter, changing it, and hearing what it became.

- The window opens with the keyboard already in the parameter list, on the parameter you were last on in that slot. Alt+R
  goes back to it from anywhere in the window.
- One line per parameter: its name, the value in the plugin's own words and unit, and how it changes. For example
  "Threshold: -12.0 dB, continuous, 40 percent", "Ratio: -6.0 dB, step 5 of 10", "Bypass: On, switch, on".
- Left and Right change the value where it is. A switch flips, a parameter with steps moves one step of its own grid, a
  continuous one moves a hundredth. Shift with Left or Right, or PageUp and PageDown, change it ten times as far. Ctrl
  with Home or End goes to the lowest or highest value.
- Each change is spoken at once with the parameter's name, the new value and how it changes, and again a moment later in
  the plugin's own words and unit ("Threshold: -12.0 dB").
- Enter in the list puts the keyboard in the value box with the number selected, for typing an exact value.
- Which parameter had the focus is remembered for each slot, so coming back to the window puts you where you were.
- The plugin's own window is not a way in and never was: the plugin runs inside the Windows audio service, which has no
  screen. The window says so once, plainly. Every parameter a plugin has is in the list.

WHAT IS NEW IN 1.7.3.36

The VST chain no longer crackles.

- The filter gave each plugin one millisecond of a ten millisecond block, and when that millisecond ran out it waited with
  a timeout. On Windows a timeout waits for the next system timer tick, which is up to 15.6 ms, so one slow answer held
  the sound thread past its own block and the stream broke up. The answer is now checked with no wait at all, inside the
  same one millisecond, so the sound thread can never be held longer than that.
- With a chain there are up to four of those waits in one block. The one millisecond is now the budget for the whole
  chain, shared out between the plugins that are running, so a slow plugin uses its own share and no more.
- The chain's order was being rewritten while the sound thread was reading it, every quarter of a second. One block could
  run through the wrong order, or through a plugin twice, which is a click. The order is now one value that is read
  whole, so a block always runs the order you set.
- A 32-bit plugin now really gets the 32-bit host. The filter looked for the plugin file by its name alone, in the
  audio service's own folder instead of C:\ProgramData\MicTune\plugins, so it never found the file and always chose
  the 64-bit host, which cannot load a 32-bit plugin.

WHAT IS NEW IN 1.7.3.35

A chain of up to four VST plugins, in the order you choose, with the chain's own latency.

- The VST window now holds four slots. Put a plugin in each one you want, then move them up or down to set the order the
  sound goes through them. Every slot has its own on/off switch, so a plugin can be taken out of the sound without
  losing its settings, and its own parameters, presets and status line.
- Each plugin still runs in its own program, so one plugin crashing or hanging cannot take the others with it. A slot
  that stops answering leaves the sound as the slot before it left it, instead of cutting out.
- 32-bit plugins are accepted now. The filter reads the plugin's own file header and starts the 32-bit host for a 32-bit
  plugin, and the 64-bit host for a 64-bit one.
- The window shows the whole chain's latency: the sum of every plugin's own delay in samples and milliseconds, at the
  microphone's real rate. Measured with two plugins that each delay by 480 samples at 48 kHz: the sound comes out
  delayed by 960 samples, 20.0 ms, the sum of the two, with the sound itself unchanged.
- Your single plugin from 1.7.3.34 becomes slot 1 the first time you open the window, with its saved parameters and its
  saved state. Nothing else moves, and 1.7.3.34 can still be put back: it finds its own settings where it left them.

WHAT IS NEW IN 1.7.3.34

The volume keys now reach every app, including the ones Windows calls packaged (Store) apps, such as Unigram.

- A packaged app's audio session reports process id 0 and keeps its identity in the session's instance identifier. The
  volume keys only matched a session by process id and image name, so such an app was never found and the keys said it
  was not playing anything. The window's package family name is read now and matched against the session's, so
  Unigram, the Store builds of WhatsApp, Spotify, Teams and any other packaged app are found.
- Every active output device is searched, not only the default one. An app playing to a headset that is not the default
  device had no session on the device that was searched.
- Every playing session of the app is turned, not one of them. A silent helper session is still left alone, and with
  nothing playing the keys behave exactly as before.
- Every press now writes the full list of audio sessions to the health log at
  C:\ProgramData\SoundSetup\app-health.log: each session's device, process id, image name, instance identifier and
  whether it is playing, then which ones were changed. If an app still does not respond, its log says why.

WHAT IS NEW IN 1.7.3.33

The VST plugin's delay, and a latency readout for it.

- The filter told every VST plugin that its block size was 4096 frames, whatever the microphone stream really was (480
  frames, 10 ms). A look-ahead limiter sizes its own buffer from that number, so LoudMax came back with a delay eight
  and a half times the real block. The filter now tells the host the stream's real block size before the host loads
  anything, the host tells the plugin, and it re-tells it if the stream's blocks change. Measured with a test plugin
  that sizes its look-ahead from the block size, which is that pattern: told 4096 it added 4,096 samples (85.3 ms at
  48 kHz), told the real 480 it adds 480 samples (10.0 ms). The link between the filter and the plugin process adds
  nothing at all.
- The VST window now shows the plugin's latency in samples and in milliseconds, and the filter adds that number to the
  delay it reports to Windows, so the microphone is lined up with the rest of the audio graph. Before, the plugin's
  delay was reported as nothing at all.

If you use a VST plugin, open the VST window after this build: it now tells you what the plugin is really adding.

WHAT IS NEW IN 1.7.3.32

Seven fixes from an independent review of the filter, worst first, plus three smaller ones. This build changes the
microphone filter, so it waits for your test.

- The S-boost is now in the limiter's rule. It was the one stage that can add 12 dB that the limiter did not know
  about: with everything else off, a loud "s" took the sound to 3.18 (18,000 samples over full scale in a three second
  test), and even the default 6 dB reached 1.15. Measured after the fix: the limiter runs, the peak stays at 0.891 and
  nothing goes over.
- The hum canceler's attenuation reading was wrong, and that is the number the window and diagnose show. It summed
  the error's power once per harmonic, which is the harmonic count times the real figure: 198 times too much on a
  16-harmonic hum, so a microphone with ordinary room noise read "not locked". It now correlates the leftover with
  each harmonic first and then squares, and it reads +45.9 dB where the true figure is +45.9 dB.
- The hum canceler listened to the left channel only. On a stereo microphone whose right side carries the voice, it
  never heard the voice, kept learning, and ate the voice's own harmonics: measured, a voice harmonic at 240 Hz came out
  21.4 dB down. It follows the louder channel now and that harmonic comes out at 0.0 dB.
- Mono applied the volume and the soft clip before the voice clean-up while stereo applied them after, so the volume
  changed what the gate and the noise reducer saw and the two paths sounded different. Measured with the volume at 300
  percent on a signal 8 dB under the gate: 25.0 dB apart, now bit for bit identical.
- Turning the voice clean-up on or off jumped the sound by 767 samples in one block with no fade, which is heard as a
  click, and the filter told Windows it added no delay at all. The clean-up now fades in and out over the delay it
  adds, the chain always runs so its own 1.5 ms never comes and goes, and the real delay is reported: 1.50 ms with the
  clean-up off, 17.48 ms with it on at 48 kHz.
- The equalizer's preamp moved the S-boost's hiss gate: +12 dB of preamp switched 12 dB of boost on for a -60 dBFS
  hiss, 23 dB louder than it should be. The preamp is now taken out of the detector's reach, and the boost still gives
  its full 12 dB to a real "s".
- A stream that started mid-sentence had its first 0.4 s pulled down by the noise reducer, because the noise estimate
  was seeded from the first frame. Measured: the first second of a sentence came out 6.0 dB low. The reducer now passes
  the sound at unity for the first 0.4 s while it learns, and the first 0.4 s comes out unchanged.
- Smaller: the hum canceler has a denormal guard, the equalizer flushes the filters that are fading out as well,
  the de-click stage no longer counts 16 samples of delay while it is off, and the comments in the hum canceler no
  longer describe a least-mean-squares update the code does not do.

WHAT IS NEW IN 1.7.3.31

Four small problems found by checking 1.7.3.30, plus the release notes that were missing for the two builds before it.

- Diagnose reads the health log where the app now writes it (C:\ProgramData\SoundSetup), so it can find it again.
- The volume the filter now applies soft-clips the way the cable path does. Without it, 400 percent with mono on and
  everything else off hard-clipped: 1.600 through the filter against 1.000 through the cable. Measured through the
  filter's own loop, a 0.25 input at 400 percent now peaks at 0.976, which is the soft knee, not a clip.
- A microphone whose saved profile holds a volume now applies it when it is selected, instead of falling back to 100
  percent while the slider shows his value.
- When the virtual cable has not started after two minutes of retries, the window says so instead of going quiet, and
  the retries no longer re-read the device list, which could move the Microphone row to another microphone underneath
  him.
- The shortcut list says the mute key mutes the microphone chosen in SoundSetup, not the default one.

WHAT IS NEW IN 1.7.3.30

Eight fixes from an independent review, worst first. This build changes the microphone filter, so it waits for your test.

- Updating from 1.7.3.14 or earlier with the filter on could leave the microphone with a filter that could never be taken
  off. Setup cleared the old folder's recovery backups before the new folder existed, and the removal needs those
  backups to put the microphone back byte for byte. Setup now copies them into the new folder first, and only then
  clears the old one.
- The Limiter row can no longer remove the limiter the chain needs. 1.7.3.29 made the row authoritative, so with the
  equalizer on and a +12 dB preamp the sound reached 2.787 (clipped) where it used to stay at 0.891. The limiter now runs
  whenever the equalizer or the compressor is on, and the row can only add it, never take it away, on both methods.
- The volume control now works with the own mic filter. Before, the slider only reached the virtual cable and the Test:
  the filter never applied it. The filter reads the volume and applies it in the same place the cable path does, so 100
  percent is the same sound on both, and 400 percent is +12 dB on both.
- The virtual cable now notices when the microphone is unplugged or the cable device goes away, says so in plain words
  and tries again. Before, the sound simply stopped while the window still said Running.
- Best quality is per microphone again. The weights measured on one microphone were carried over to another one, and the
  hint said they work like Mix both, which is only true of the untouched defaults. A different microphone now reads as
  untested and the hint asks for a Test.
- The VST host can no longer hold the microphone up: the filter waited up to 6 ms of every 10 ms block for it. It now
  waits at most a tenth of a block, and a block that is not answered in time keeps the dry sound.
- The Read me and the shortcut list say the same thing about the mute key: it mutes the microphone chosen in SoundSetup,
  not the Windows default one.
- The health log now goes to the folder it always named, C:\ProgramData\SoundSetup, and the uninstaller removes it and
  the filter's own log.

WHAT IS NEW IN 1.7.3.29

A bug pass over the whole app, with nine fixes. The two that could cost him something:

- Your settings can no longer be lost without a word. The file is now written to a temporary file and swapped in, and
  the previous good copy is kept, so a crash or a power cut in the middle of a save cannot leave a half-written file
  that reads as nothing. If the settings file ever will not read, the old one is kept as settings.bad.json, the last
  good copy is used instead, and the window says one plain line about it at the next start.
- The voice clean-up's Limiter row now means the same thing on both methods. Before, the microphone filter worked the
  limiter out from the equalizer and the compressor and never read this row, so unticking it changed nothing while the
  filter still limited. The app writes the switch now and the filter obeys it. A snapshot written by an older build has
  no such value, and then the old rule still applies, so nothing changes for a settings file that never set it.

The rest:

- The "works only while mono is on" note no longer appears for the equalizer, the compressor, the S-boost or the voice
  clean-up when the own mic filter is the method: the filter runs those stages whether mono is on or off. The note is
  still right for the virtual cable method, and it is now only said there.
- The Compare on and off button says that it leaves out mains hum removal, so a hum he still hears is in both halves of
  the comparison. The comparison itself is unchanged.
- The voice clean-up row no longer says it only works with the virtual cable method. It works with both.
- The filter's stage mask (Stages) is now written with every change, so a value left by an older build cannot switch a
  stage off while the window says on. Diagnose prints the mask and names any stage that is switched off.
- Diagnose now prints the hum canceler's state as a word beside the number (nothing heard yet, running and not locked on
  yet, locked on) and says plainly that a 0 dB reading is normal right after the stream starts or a settings change, or
  when the microphone is silent at that moment, so a 0 is never mistaken for a fault. The canceler's own meter also stops
  reporting 0 dB for near-perfect cancellation, which it used to.
- The dead DynOn value is gone; the filter reads CompOn.
- The low cut row says the voice clean-up's high-pass is there whenever voice clean-up is on, instead of always.
- The preset description under the equalizer preset list is now also the list's own description, so a screen reader can
  read what the chosen preset is for at any time, not only when it is chosen.

WHAT IS NEW IN 1.7.3.28

The volume keys said everything twice. One press of a volume key moved the volume once but spoke the same line twice,
"Chrome 71 percent" and then "Chrome 71 percent" again, and it did it for the app in front and for the main output
alike. The press said the line, and then the hold-to-repeat timer, 250 ms later, could not tell a tap from a hold: it
found the key already let go and said the final level, which for a tap is the same value.

- A tap now says one line, straight away, as before.
- A hold says the press value and then the final value, two different numbers, once each.
- A second press inside the 250 ms delay used to be thrown away completely, so tapping quickly lost steps. Every press
  now moves the volume once and says its own value once.
- The release names the app that was in front when the key was pressed, even if another window comes forward while the
  key is held.

Measured here by counting the spoken lines: a tap says 1 line, a one second hold says 2 lines (70 to 90 percent in 20
steps), two presses 100 ms apart say 2 lines and move the volume twice. Before this build the same three cases said 2,
2 and 2 lines, and the double tap moved the volume once. Nothing in the microphone filter was touched in this build.

WHAT IS NEW IN 1.7.3.27

The equalizer presets, rebuilt, plus three new ones and a way to save your own. Every preset now has one clear purpose,
no preset brings a low cut any more, and the numbers below were measured through the same equalizer the microphone
filter runs (plugin/mm_eq.h), not written down from memory.

- No preset brings a low cut. The voice clean-up's 50 Hz high-pass is the only low cut in the chain, so nothing takes
the bottom out of your voice twice. The low cut row in the equalizer window is still there and is yours to set; every
preset leaves it exactly where you put it. If a preset was quietly adding an 80 Hz cut for you, that cut is gone now:
your voice keeps more of its bottom end and may sound fuller. The window says so, once, the first time it starts after
this update.
- Warm and Radio voice used to come out quieter everywhere, because their preamp took away more than their boost added.
They now do what their names say.
- Deep voice: for a voice that sounds small or thin. +4.6 dB at 60 Hz and +1.8 dB at 120 Hz, the top left open, and no
low cut, so the bottom of your voice stays.
- Noisy room: for a fan, a computer or traffic. The bottom is trimmed (-2.0 dB at 60 Hz), the words are lifted
(+2.7 dB at 3 kHz) and the voice band is left alone (+0.1 dB at 1 kHz). It sets the compressor to Gentle. The steady
hiss itself is the noise cut's job, in voice clean-up.
- Quiet talker: for a soft or distant voice. +3.6 dB at 3 kHz with the voice band near flat, and the compressor set to
Strong, so quiet speech comes up and stays even.
- Save as my preset. A new button in the equalizer window: type a name, press Enter, and everything in that window is
saved under it. It appears in the preset list as "My preset: your name", it is kept with your settings, so it is still
there after an update, and Delete my preset removes it.

Measured, dB at each frequency, through the filter's own equalizer:

  preset          60 Hz   120 Hz   300 Hz   1 kHz   3 kHz   6 kHz
  Natural          +0.0     +0.0     +0.0    +0.0    +0.0    +0.0
  Clear voice      -1.1     -1.4     -3.0    -0.9    +1.7    +0.5
  Warm             +2.8     +1.2     +0.1    -1.0    -1.9    -2.0
  Reduce boom      -2.9     -1.9     -2.1    -0.2    -0.0    -0.0
  Less harsh       -0.0     -0.0     -0.0    -0.3    -2.8    -2.1
  Radio voice      +3.5     +0.8     -4.8    -1.0    +3.5    +1.2
  Voice            -0.1     -0.6     -3.0    +0.1    +3.6    +2.0
  Deep voice       +4.6     +1.8     -1.8    -1.0    +0.4    -0.2
  Noisy room       -2.0     -1.4     -2.0    +0.1    +2.7    +1.4
  Quiet talker     +1.9     +1.0     +0.1    +0.4    +3.6    +1.8

WHAT IS NEW IN 1.7.3.26

No echo after speech. 1.7.3.25 learned a little of every burst of speech and then kept subtracting it after the
words stopped, which is heard as a room tail or an echo. The canceller now stops learning while you speak, lets
go of the hum quickly when the hum itself stops, and takes a hum that comes back as a level to learn rather than
mistaking it for speech. Measured: a speech burst then silence leaves 80 dB of quiet at 10 ms and nothing at all
by 50 ms, where 1.7.3.25 left a tail 36 dB below the words; a hum that stops no longer rings (52 dB down, was 6);
a hum that comes back is cancelled again as before.

Still open: with speech over a hum, the hum is not cancelled in the half second right after a burst, because the
burst pulls the estimate and it has to settle again. That is the same as 1.7.3.25 and the test says so out loud.

WHAT IS NEW IN 1.7.3.25

Remove mains hum, rebuilt. The fixed notch is gone. The filter now learns the hum and subtracts it: one adaptive
canceller per harmonic, locked to the mains frequency, from 60 Hz up to 960 Hz (800 Hz on a 50 Hz mains), following
a mains frequency that drifts. On a hum shaped like his own recording it takes 37 to 56 dB out of 60 Hz and every
harmonic up to 600 Hz, where the notch took about 9 dB out of the hum in total. A voice tone at 200 Hz comes
through unchanged, where the notch took 1.7 dB off it, and speech with no hum in it is untouched. Off by default,
saved per microphone as before. The "Remove mains hum" row now reads Off, On 60 Hz and On 50 Hz.

The reason the notch never worked on his microphone: the filter's own sample loop never called the hum stage. With
the own mic filter method the notch was set, the filter reported it as on, and it was applied to nothing. That is
fixed, and a test now measures the hum stage through that loop.

Diagnose now shows what the canceller is doing: whether the filter read it as on, whether it has locked, how much
it is taking out, and the mains frequency it has locked to.

WHAT IS NEW IN 1.7.3.24

Mains hum notch, second pass. It now cuts six teeth (60, 120, 180, 240, 300, 360 Hz, or the 50 Hz family) at
minus 30 dB instead of four at minus 18 dB, and the cut on the fundamental is wider, so a mains frequency that
drifts a little stays inside it. Diagnose now shows HumOn, HumBase and chainOn exactly as the filter reads them.

WHAT IS NEW IN 1.7.3.23

- Automatic updates work again. The updater still looked for releases under the app's old repository name, MicTune, so
  it found the new release but refused its files. It now looks in the SoundSetup repository, and still accepts a release
  that was published under the old name, so an older copy can update once more.
- The microphone filter's own build number follows the version, and the app's health log and diagnose output name it.
- Nothing else changed. Everything in 1.7.3.22 is in this build.


WHAT IS NEW IN 1.7.3.22

- The microphone filter is built from source again, so the filter itself can grow new features. It is the same DSP as
  before, plus one new thing:
- Remove mains hum: a new choice in the main window, "Remove mains hum", with Off, On 60 Hz (and 120, 180, 240) and
  On 50 Hz (and 100, 150, 200). It cuts the hum a microphone picks up from the mains without touching the rest of your
  voice: about 18 dB at each of those frequencies, under 1.5 dB at 300 Hz and nothing at 1 kHz. Off by default, so
  nothing changes until you choose it. Works with the own mic filter method.
- The filter now writes its own build number when Windows loads it, so the app's health log and diagnose output can say
  which filter build is really running.
- Nothing else changed. Everything in 1.7.3.21 is in this build.


WHAT IS NEW IN 1.7.3.21

- The mute hotkey and the mute button now mute the microphone you picked in SoundSetup, not the Windows default
  recording device. If Windows has another microphone as its default, that one is left exactly as it was, and the one
  you use is the one that goes quiet. When the microphone you picked is the Windows default too, nothing changes.
- If the microphone you picked is unplugged or gone, nothing is muted, and SoundSetup says so instead of muting a
  microphone you are not using.
- The cue, the tray tick and the status line are the same as before: Mic muted, Mic on.
- Nothing else changed. Everything in 1.7.3.20 is in this build.


WHAT IS NEW IN 1.7.3.20

- The Setup file is now called SoundSetup-<version>-Setup.exe, so the download, the installer and the program all
  carry the same name. Its checksum file is SoundSetup-<version>-Setup.exe.sha256. An older SoundSetup still updates:
  its updater looks for the SoundSetup name first and still accepts the old MicTune name.
- Nothing else changed. Everything in 1.7.3.19 is in this build.


WHAT IS NEW IN 1.7.3.19

- The filter status line is said when you open the window yourself, once, through the Status box, and never at sign-in.
- Nothing else changed. Everything in 1.7.3.18 is in this build.


WHAT IS NEW IN 1.7.3.18

- SoundSetup now starts silently at sign-in. It used to say its whole filter status line out loud at every logon,
  because the first thing it writes into the Status box was spoken when the window was hidden. That line now goes into
  the box only: it is there when you open the window yourself, and nothing is said at sign-in.
- The same is true of the two messages about a saved microphone that is not connected yet, and of a virtual cable
  message during a start. Cues you ask for are unchanged: the mute cue, the volume keys and the default device change
  are still spoken, whenever they happen.
- Nothing else changed. Everything in 1.7.3.17 is in this build.


WHAT IS NEW IN 1.7.3.17

- The "a program is still using them" stop that blocked a fresh install is fixed properly. Setup now skips files that
  do not exist yet, and only treats a real sharing or lock violation (Windows error 32 or 33) as a file in use. A
  permissions problem is said out loud as what it is, and Setup carries on instead of stopping.
- Every file Setup writes now reports its own failure, so a file another program holds can no longer bring up
  Windows' own "Error opening file for writing" box with Abort, Retry, Ignore.
- If something really does hold a file, Setup names that file once, at the end, and says what to do: wait a moment and
  run Setup again, or add the SoundSetup folder to your antivirus exclusions.
- Nothing else changed. Everything in 1.7.3.16 is in this build.


WHAT IS NEW IN 1.7.3.16

- Setup no longer stops on a machine that never had SoundSetup. It used to check whether the files it was about to
  replace were free, and on a new machine none of them exist yet, so every check failed and Setup said files were in
  use that no program was holding. Now a file that is not there is simply skipped, and the install folder is created
  before anything is checked inside it.
- If Windows or antivirus software holds the program file for a moment, Setup waits a second and a half and tries
  once more before it says anything, and then the message names antivirus as a possible holder.
- Nothing else changed. Everything in 1.7.3.15 is in this build.


WHAT IS NEW IN 1.7.3.15

- The program folder is now C:\Program Files\SoundSetup, so the folder says the same name as the app. A fresh install
  goes there.
- An update from the old C:\Program Files\MicTune folder moves the install: Setup reads the old folder from the
  uninstall entry, installs everything into the new folder, carries the same Installed apps entry over, and clears the
  old folder away. The old program and its uninstaller go at once, so nothing there can be started; the microphone
  filter in the old folder is deleted at the next restart, because Windows audio keeps it loaded, and the folder itself
  goes then too.
- The filter's registration is pointed at the new folder before the old one is cleared away, so the microphone keeps
  its filter after the restart instead of pointing at a file that has gone.
- The last page says plainly that a restart finishes it, and offers Restart now.
- If you installed to a folder of your own with a different name, Setup keeps it and moves nothing.
- The shortcuts, the logon task and the start-with-Windows entry all point at the new folder. The start-with-Windows
  value is rewritten from the new folder the next time SoundSetup starts.
- The VST plugin folder stays at C:\ProgramData\MicTune, because the microphone filter and the VST host program that
  Windows loads are prebuilt programs that look there, and they were not rebuilt for this version. Nothing in it moves.
- Nothing else changed. Everything in 1.7.3.14 is in this build.


WHAT IS NEW IN 1.7.3.14

- Setup can now replace the microphone filter while Windows audio is using it. That file, MicTuneAPO.dll, is loaded
  by the Windows audio service whenever the filter is on a microphone, so it could not be overwritten, and 1.7.3.13
  stopped and told you to close SoundSetup, which cannot help. Now Setup renames the loaded file to MicTuneAPO.dll.old,
  writes the new one in its place, and Windows deletes the old copy the next time the computer starts. No restart is
  needed for the new filter to be in use, and the update finishes in one go.
- If Windows refuses the rename as well, Setup writes the new file beside the old one and tells Windows to swap it in
  as the computer starts, before the audio service loads it. Setup then says plainly that a restart finishes it.
  Either way you are not left at a dead end.
- The same applies to the VST host (MicTuneVstHost.exe) and the test plugin (MicTuneTestVst.dll), which the audio
  service can also keep loaded.
- The up-front check that stops Setup when a file cannot be replaced no longer stops over those three files, because
  Setup has a way to replace them now. It still stops, and still says to close SoundSetup, for the program itself and
  the other files a running copy holds.
- Nothing else changed. Everything in 1.7.3.13 is in this build.


WHAT IS NEW IN 1.7.3.13

- SoundSetup now says when the Windows default device changes: "Default output: Speakers, Realtek" when the default
  output changes, "Default microphone: USB Microphone" when the default microphone changes. It uses the same voice as
  the volume cues, so it works with the window minimised or in the notification area, and it says a change once even
  though Windows reports it for several roles.
- It is a setting, on by default: "Say when the Windows default device changes" in the main window.
- It stays quiet while SoundSetup itself changes devices, so installing or removing the microphone filter, or
  restarting the virtual cable, does not talk over what you are doing.
- Nothing else changed. Everything in 1.7.3.12 is in this build.


WHAT IS NEW IN 1.7.3.12

- The mute hotkey is set in one place again. The main window had its own "Mute hotkey, modifier keys" and "Mute hotkey,
  key" lists as well as the Keyboard shortcuts window, so one key could be changed in two different places. The two
  lists are gone; the Keyboard shortcuts window (Alt+0) sets every key SoundSetup owns, including the mute key. The
  key you have now is unchanged and still saved where it was, so nothing to set again.
- The Keyboard shortcuts window now has a button in the main window, next to Hide to tray, Exit and About, labelled
  "Keyboard shortcuts (Alt+0)" for the screen reader the same way the others are. Before, it was only on Alt+0 and in
  the notification area menu.
- Nothing else changed. Everything in 1.7.3.11 is in this build.


WHAT IS NEW IN 1.7.3.11

- Setup closes a running SoundSetup before it replaces any file, so the "Error opening file for writing ...
  Abort / Retry / Ignore" box cannot appear during an update. It asks the program to close, waits a moment, and
  only ends it if it is still there. It does the same for the name the app had before 1.7.3.9, for the VST host and
  for Mono Mic, because each of those can hold a file open. If a file is still in use after that, Setup says which
  one and what to close, and changes nothing.
- If Setup closed a running copy, the last page says so, and Open SoundSetup now (ticked by default) starts it
  again. An update started from SoundSetup itself already comes back the way it was, in the notification area or
  with its window.
- Nothing else changed. Everything in 1.7.3.10 is in this build.


WHAT IS NEW IN 1.7.3.10

- The About screen now says what the app does now: the volume keys for the app in front and for the main output,
  holding a key to keep going, and the Keyboard shortcuts window (Alt+0).
- The Read me's reference part now matches the app. It has a VOLUME KEYS section, the complete shortcut list
  including Alt+0, the mute keys and Alt+J, Alt+S and Alt+Y, a STARTING WITH WINDOWS section that says it does
  start with Windows (on by default, Alt+W), and an honest NOT YET TESTED section. INSTALLING OVER MONO MIC now
  also covers coming from MicTune.
- Nothing else changed. Everything in 1.7.3.9 is in this build.


WHAT IS NEW IN 1.7.3.9

- The name is now SoundSetup. The program is SoundSetup.exe, and the window titles, the tray tooltip and menu, the
  About screen, the Start menu group, the desktop shortcut and the licence text all say SoundSetup.
- Your settings come with it. On the first start, the new settings folder (%APPDATA%\SoundSetup) copies the settings
  file from the old MicTune folder once, so your hotkeys, mute setting, microphone, equalizer, compressor, voice
  clean-up and everything else are exactly as they were. The old folder is left where it is, in case you go back.
- Setup removes the old name's leftovers: MicTune.exe, the old Start menu group and desktop shortcut, the old
  start-with-Windows entry and the old logon task. One app, one set of shortcuts, never two.
- The microphone filter file keeps its old name (MicTuneAPO.dll) on purpose: Windows audio has it registered as the
  microphone's effect, and renaming it would leave an existing install with the old one still attached. The same
  goes for the Equalizer APO file names, the filter's own settings and the entry in Installed apps, so an update
  replaces this install instead of putting a second app beside it.
- The Setup file keeps the name MicTune-<version>-Setup.exe for this version, so the previous version's own updater
  can find it and update to it. A later release can carry the new name.
- Hold a volume key to repeat faster: 250 ms before the second step, then every 40 ms. A tap is still exactly one
  percent, and the final level is spoken once when you let go.
- Nothing else changed. Everything in 1.7.3.8 is in this build.


WHAT IS NEW IN 1.7.3.8

- Setup remembers the desktop shortcut. The Desktop shortcut box now starts ticked when a shortcut is already on the
  desktop and unticked when there is none, so your choice carries over from one version to the next instead of
  having to be made again every time. A quiet update, the kind Update now runs, keeps your shortcut too.
- Setup leaves exactly one desktop shortcut and one Start menu group. The desktop and the Start menu each exist in
  two places, the all-users one and the signed-in user's own, and Windows shows both on the desktop; a copy left in
  the other place by an earlier version used to survive every update and look like a second SoundSetup icon. Setup now
  clears both places before writing the one shortcut and the one Start menu group, and the uninstaller clears both.
- Nothing else changed. Everything in 1.7.3.7 is in this build: the Chrome and Brave volume fix, hold-to-repeat, the
  function key on its own, the shortcut recorder fix, and no tray balloons.


WHAT IS NEW IN 1.7.3.7

- Chrome and Brave now answer the per-app volume keys (Windows+F3 and Windows+F2). A Chromium browser plays its
  sound through a helper process, so the window you are in and the sound session belong to two different
  programs with two different process ids. SoundSetup now matches the program's executable name as well as its
  process id, so the browser is found, and the session that is actually playing wins over a silent one.
  An app that is really not playing anything still says "not playing any audio".
- Hold a volume key to keep moving: hold it and the volume keeps stepping every 60 ms after a 400 ms pause, and
  you hear the final level once when you let go. A single tap is still exactly one percent, so fine adjustment
  is unchanged. SoundSetup runs the repeat itself rather than relying on the Windows key-repeat setting, because
  that setting can be off and cannot be tuned; a key that is somehow never reported as released stops after
  five seconds.
- Changing a key in the Keyboard shortcuts window (Alt+0) now works. In 1.7.3.6 the window never saw a modifier,
  so every combination you tried was refused as needing one, and the arrows and printable keys never reached the
  recorder at all. It now reads the modifier keys from the keyboard itself, sees every key before the list does, and
  accepts Ctrl, Alt or Shift on their own as well as the punctuation keys, so Ctrl+slash is a combination it can
  hold. When it refuses something it says exactly why.
- No tray balloons. Hiding SoundSetup to the notification area no longer shows the "Still running in the system tray"
  balloon, and nothing else pops a notification up over your work either: not mono on and off from the tray, not a
  finished update, and not an update that is waiting. The tray icon stays, with its tooltip and its menu, and an
  update that arrives while the window is hidden opens the next time you open the window.
- A function key can now be a global key on its own. In the Keyboard shortcuts window (Alt+0) you can record a
  bare F1 to F24, for example F9 alone for the app volume, without a Ctrl, Alt, Shift or Windows in front of it.
  It types nothing, so it cannot be stolen from normal typing. A bare letter, digit, space, Tab, Enter, arrow or
  punctuation key is still refused, and the refusal now says which combinations are allowed.
- Nothing else changed. The sound and the rest of the app are the same as 1.7.3.6.


WHAT IS NEW IN 1.7.3.6

- The volume keys moved to F2 and F3, because Ctrl+Windows+F4 was already taken on his machine:
  Windows+F3 louder and Windows+F2 quieter for the app in front, Ctrl+Windows+F3 and Ctrl+Windows+F2 for the
  main output. One percent each press, and every press is spoken.
- Keyboard shortcuts window (Alt+0, or Keyboard shortcuts in the tray menu): every system-wide key SoundSetup owns
  is listed with the keys it has now, and Change records a new combination. It says which action it is
  recording for, announces what it captured, says plainly when another program or another of our own actions
  already uses that combination, and Escape cancels. The chosen keys are saved and survive a restart.
- Nothing else changed. The sound and the rest of the app are the same as 1.7.3.5.


WHAT IS NEW IN 1.7.3.5

- Volume keys that work from any program, so you never have to open Windows volume settings:
  Windows+F4 and Windows+F3 make the app in front louder and quieter, one percent each press.
  Ctrl+Windows+F4 and Ctrl+Windows+F3 do the same for the main output volume.
  Every press is spoken: "Chrome 70 percent", or "Main volume 40 percent".
  If the app in front is not playing anything, it says so. If another program already uses one of the
  keys, SoundSetup says which keys it could not take.
- Nothing else changed. The sound and the rest of the app are the same as 1.7.3.4.


WHAT IS NEW IN 1.7.3.4

- LICENSES.txt and NOTICE.txt now say where the source of nvdaControllerClient.dll is: the NVDA source at tag
  release-2026.3.2, which builds the DLL from its nvdaHelper/client folder. A copy of that source is attached
  to the release as nvda-release-2026.3.2-source.tar.gz. The DLL itself is unchanged.
- Nothing else changed. The app, the sound and the installer are the same as 1.7.3.3.


WHAT IS NEW IN 1.7.3.3

- New licence. SoundSetup is free to download and use, but it is not open source: you may not sell it, share it, change it or reverse engineer it. See COPYING.txt.
- NOTICE.txt and LICENSES.txt now say what is really in the package: NAudio and the .NET runtime (MIT), and nvdaControllerClient.dll (LGPL 2.1).
- The filter's plumbing inside Windows was rewritten. The sound is the same: it was compared sample for sample with the previous build.
- The old 1.6.2 filter file and use-1.6.2-filter.bat are gone. Alt+Y and recovery\recovery.bat still put the microphone back.


NEEDED FIRST

- Nothing from Microsoft to install first: since 1.6.2 SoundSetup includes the .NET runtime it needs.
- Nothing else to install: since 1.6.0 SoundSetup does not use Equalizer APO. Mono in every app comes from SoundSetup's own microphone filter. Equalizer APO itself is not needed and is not changed.
- Optional second method, if you do not want SoundSetup's own mic filter: VB-CABLE (free, donationware), https://vb-audio.com/Cable/ . Your other apps then choose CABLE Output as the microphone, and SoundSetup must be running.


MONO IN EVERY APP (MICTUNE'S OWN MIC FILTER)

1. Open SoundSetup. In Microphone (Alt+M), choose your microphone.
2. Method (Alt+H): "Own mic filter". Press Install own mic filter (Alt+J). Windows asks for administrator permission; choose Yes. SoundSetup saves a backup of the microphone's settings first, refuses a microphone that another audio effect program is on, and starts in safe mode, where the sound is not changed.
3. Untick Safe mode when you want the voice clean-up, equalizer, S-boost and compressor to run. Alt+Y removes the filter and puts the backup back.
4. Press Test (Alt+5) and speak normally for 5 seconds. SoundSetup measures both channels and picks the clearest mono for Best quality. Then it plays your real microphone, then the mono, then the mono with the equalizer and compressor if they are on.


WHAT IS NEW IN 1.5.1: the own mic filter install failed on a real PC with "Could not save the backup". The microphone key was written without its curly braces, so Windows had no such key. Fixed, plus the APO registration, ownership of the microphone key, and the real reason in every error. STILL UNTESTED on Windows after this fix, still EXPERIMENTAL.

WHAT IS NEW IN 1.4.0 (EXPERIMENTAL: OWN MIC FILTER, NO EQUALIZER APO)

Alt+J installs SoundSetup's own filter on the selected microphone, so the voice clean-up runs inside Windows, with no cable and no Equalizer APO. Alt+Y removes it. It starts in safe mode (sound not changed). The Safe mode checkbox turns the clean-up on and off.
This was built on Linux and has NEVER been run on Windows. The install, the filter loading in Windows audio, the rollback and the sound quality are all untested. Read RELEASE-NOTES-1.4.0.md (in the releases folder of the source). If anything goes wrong, run recovery\recovery.bat in the SoundSetup folder as administrator.
It changes a Windows setting (DisableProtectedAudioDG) so an unsigned filter can load. SoundSetup saves the old value and puts it back when you remove the filter.
SoundSetup is free to download and use, but it is not open source. See COPYING.txt for the licence and LICENSES.txt for the parts other people wrote.

WHAT IS NEW IN 1.3.0 (VOICE CLEAN-UP)

Voice clean-up cleans your microphone before the equalizer and compressor: a high-pass filter for rumble, de-click for mouth clicks, noise reduction for hiss and room noise, a noise gate for pauses, and a final limiter. In the main window: "Voice clean-up" (Alt+L) with Off, Light, Voice (default), Strong noise and Custom. "Customize voice clean-up" (Alt+Z) has every value; changes are heard right away.
It works with the Virtual cable method (Method, Alt+H, then choose CABLE Input in the cable list, Alt+C). In your other apps, choose CABLE Output as the microphone. Equalizer APO's plugin does not have voice clean-up.
It adds about 19 ms of delay (estimate), plus the capture and playback buffers. If voice clean-up fails inside the app, it switches itself off and plain sound goes on.
The list of shortcut keys is in SHORTCUT-KEYS.txt (in the docs folder of the source).

WHAT WAS NEW IN 1.2.3

- S-boost now has settings in the app. In the main window there is a new list, Fix weak S (S-boost) (Alt+F). Choose Off, Light, Normal (try this first), Strong, Weak mic quiet S, or Tinny thin mic. Every value is in the Equalizer, compressor and S-boost settings window (Alt+E): Boost amount (Alt+U), Band frequency (Alt+E inside that window), Sensitivity (Alt+V), Fade out (Alt+F inside that window). Changing a number switches the list to Custom.
- Presets: Light 3 dB. Normal 6 dB at 6000 Hz (the same as 1.2.2). Strong 9 dB. Weak mic 8 dB with sensitivity -22 (hears a very quiet S). Tinny mic 4 dB at 5000 Hz (a thin, bright mic). They are starting points: please listen and adjust.
- It works in Equalizer APO and in the Virtual cable method, and Test and Compare play it too.
- Turn all off (in the settings window) now also turns the S-boost off. Status (Alt+U) says what the S-boost is doing.
- Your settings from 1.2.2 are kept. The sound plugin file is the same as in 1.2.2.

WHAT WAS NEW IN 1.2.2

- S-boost: the sound plugin now lifts a weak or muffled "s" only while an "s" is heard (about +6 dB near 6 kHz, on by default). It sits between the equalizer and the compressor. There is no screen for it yet; see tuning notes in the docs folder of the source (SBOOST-TUNING.reg) if you want to change it.
- The plugin is installed in Equalizer APO as MicTuneDynamics-1.2.2.dll, so the new sound code loads even if the old file is still in use.
- Your equalizer and compressor settings are unchanged.


WHAT WAS NEW IN 1.2.0

- New name: SoundSetup (it was Mono Mic). Setup replaces Mono Mic and keeps everything. See INSTALLING OVER MONO MIC.
- Automatic updates from GitHub, with Check for updates (Alt+O) and Check for updates automatically (Alt+I). See AUTOMATIC UPDATES.
- Check for updates is also in the notification area menu.


WHAT WAS NEW IN 1.1.1

- The compressor no longer crackles. In 1.1.0 it reacted to every single sample, so it bent each wave of your voice, and the safety limiter cut off loud samples one by one. Now it follows how loud you are over about 10 milliseconds, changes the volume smoothly, and the limiter looks 1.5 milliseconds ahead and turns down gently. It also no longer turns up hiss when you are quiet.
- The equalizer now runs inside SoundSetup's own sound plugin (MicTuneDynamics.dll), the same place as the compressor, and no longer as Equalizer APO filter lines. Every change fades in over 30 milliseconds, without a click, and Equalizer APO no longer has to reload.
- Status (Alt+U) now says what Equalizer APO is really doing: whether the plugin runs, the equalizer and compressor values it uses, how much it is turning you down, and whether that matches your settings. You see this after Test (Alt+5) and a moment after you change a preset.
- Clear voice is gentler. Natural is completely untouched sound.
- Updating: run the new Setup. It updates the SoundSetup part of Equalizer APO by itself and keeps your settings.


THE EQUALIZER AND COMPRESSOR

Both work on the mono sound, after the mono step, and only while mono is on.

Equalizer (Alt+Q in the main window). Presets:
- Natural (equalizer off: your sound untouched).
- Clear voice. Try this first. Cuts low rumble below 80 Hz, gently turns down the muddy low-mid, and brings words a little forward.
- Warm, fuller voice. More bass, a bit softer highs.
- Reduce boom and low rumble. Cuts below 120 Hz. Good if you sit close to the mic or the desk bumps.
- Less harsh, softer highs. For sharp S sounds or a hissy mic.
- Radio voice. Fuller and more forward, like a radio host.
- Custom. Your own values. Changing any band switches to Custom.

Compressor (Alt+P in the main window). It evens out loud and quiet parts of your voice, so you sound steady to others. Presets: Off, Gentle, Medium (try this first), Strong, Custom.

All the settings (Alt+E opens the Equalizer and compressor window). Every change is heard right away; there is nothing to save. The window has:
- Equalizer preset (Alt+Q).
- Low cut (Alt+L): Off, 60, 80, 100, 120, 150 or 200 Hz. Removes rumble, desk bumps and fan hum below it.
- Bass at 120 Hz (Alt+B), Low-mid at 300 Hz (Alt+I), Presence at 3500 Hz (Alt+P), Treble at 8000 Hz (Alt+T). Each from minus 12 to plus 12 dB, in half dB steps. Up and Down arrows change by half a dB, Page Up and Page Down by more.
- Equalizer preamp (Alt+A), minus 12 to plus 12 dB. Turn it down when you boost bands a lot.
- Compressor preset (Alt+C).
- Threshold (Alt+H), minus 60 to 0 dB. Sound louder than this is turned down.
- Ratio (Alt+R), 1 to 20. 2 is gentle, 5 is strong.
- Attack (Alt+K), 1 to 200 milliseconds. How fast it reacts.
- Release (Alt+S), 10 to 2000 milliseconds. How fast it lets go.
- Makeup gain (Alt+M), 0 to 24 dB. Makes your voice louder again after compressing.
- Compare on and off (Alt+N), Turn both off (Alt+O), Done (Alt+D or Escape).

No clipping: whenever the equalizer or the compressor is on, a safety limiter keeps the sound from ever going louder than minus 1 dB, even with every band and gain at maximum.

Where they work:
- Equalizer APO method: both work in every app. Both run in a small plugin made for SoundSetup by JC Fries Studio, MicTuneDynamics.dll, which Equalizer APO runs right after the mono step. Setup puts it in place; nothing else to download.
- Virtual cable method: both work in CABLE Output, inside SoundSetup itself. SoundSetup must be running (the notification area is fine).
- The two methods use the same values and the same math, so they sound the same.


HEARING THE DIFFERENCE

- Test (Alt+5): speak for 5 seconds. You hear your real microphone, then plain mono, then mono with the equalizer and compressor.
- Play the comparison again (Alt+G).
- Compare equalizer and compressor on and off (Alt+N): plays your last Test as plain mono, then with the equalizer and compressor. Change a preset and press Alt+N again to hear the new one. No need to speak again.


TURNING MONO ON AND OFF

- The "Turn on mono" checkbox (Alt+T), or
- Ctrl+Alt+M while a SoundSetup window is focused (not from other apps, since 1.6.2). High beep: on. Low beep: off, normal stereo again.
- Or the notification area menu: Windows+B, find SoundSetup, press the Applications key.


VST PLUGIN (NEW IN 1.7.0, EXPERIMENTAL, NEVER RUN ON REAL WINDOWS)

SoundSetup can send the filtered sound through ONE VST2 plugin that you bring yourself, for example LoudMax (loudmax64.dll, the 64-bit version). SoundSetup does not include, download or change any plugin. Only 64-bit VST2 .dll files work. VST3 is not supported yet.
- Needs: the own mic filter installed (Alt+J) and Safe mode off.
- Press Alt+K. Press Import plugin file and pick the .dll. SoundSetup copies it to C:\ProgramData\MicTune\plugins (your original is not touched). Tick "Use the VST plugin". The status box says if it loaded and why not if it did not.
- The plugin runs in its own program, MicTuneVstHost.exe, started by the filter. If the plugin crashes, only that program stops: the sound stays unchanged and Windows audio keeps running. A plugin that crashes it twice is blocked until you press Try again or import it again.
- The plugin's own window cannot open (the host runs inside the audio service, which has no screen). Change its settings in the Parameters list with the Value box. Save preset and Load preset keep the plugin's settings in a .mtvst file, including its own saved state when the plugin has one.
- If the filter misbehaves: press Alt+Y. It removes the filter and puts the microphone's saved settings back. recovery\recovery.bat in the SoundSetup folder does the same from outside the app, as administrator.
- VST is OFF by default. Untick it, or press Alt+Y, or use Safe mode, and you are back to the normal filter.
- Test plugin: MicTuneTestVst.dll is in the SoundSetup folder. Import it first to check the chain without any third-party plugin: its Level parameter at 50 percent leaves the sound unchanged, 25 percent is half as loud.
- Not tested on Windows: the host starting from the audio service, the audio service's account reading the plugin folder, how much delay the round trip adds, and every real plugin including LoudMax. Run diagnose.bat after a try: it has a VST section.
- Security note: C:\ProgramData\MicTune is writable by every account on the computer (it was already, for the log file). A plugin placed in its plugins folder is loaded by the audio service's account. Only import plugins you trust, and use this on a computer you alone use.

WHEN THE WINDOWS DEFAULT DEVICE CHANGES

When you change the default output or the default microphone in Windows (Sound settings, or mmsys.cpl), SoundSetup
says which one it is now: "Default output: Speakers, Realtek" or "Default microphone: USB Microphone". It uses the
same voice as the other cues, so it works with the window minimised or in the notification area, and it says one
change once even though Windows reports it for several roles.

It is on by default. Untick "Say when the Windows default device changes" in the main window to turn it off. It stays
quiet while SoundSetup itself is changing devices, for example while it installs or removes the microphone filter and
the audio service restarts.

VOLUME KEYS (FROM ANY PROGRAM)

Four keys work while SoundSetup is running, with any program in front, and every press is spoken:
- Windows+F3 louder and Windows+F2 quieter: the app in front. Chrome, Edge and Brave work too, because SoundSetup
  finds the browser's sound even when Windows plays it from a different part of the browser. If the app in front is
  not playing anything, SoundSetup says so.
- Ctrl+Windows+F3 louder and Ctrl+Windows+F2 quieter: the main output, the default playback device.
- Hold a key and the volume keeps moving: after 250 ms it steps every 40 ms, and the final level is spoken once
  when you let go. A single tap is still exactly one percent.
- If another program already holds one of the keys, SoundSetup says which ones it could not take.
- Every system-wide key can be changed. Press Alt+0 for the Keyboard shortcuts window: it lists each key with the
  combination it has now, and Change records a new one. A combination needs Ctrl, Alt, Shift or Windows, or a
  function key (F1 to F24) on its own. The microphone mute key, Ctrl+Alt+F10 by default, is in the same window.

STARTING WITH WINDOWS

SoundSetup can start with Windows, hidden in the notification area, so the mute key and the volume keys work straight
away. It is on by default: untick "Start SoundSetup with Windows, hidden in the tray" (Alt+W) to stop it. Setup sets
up a scheduled task that starts it at sign-in, and SoundSetup keeps a Run entry as a backup; its single-instance lock
makes the second start leave quietly. The sound itself (equalizer, compressor, S-boost, voice clean-up and the mono
mix of the own mic filter) runs inside Windows' audio service, so it keeps working whether or not SoundSetup is open.


ALL SHORTCUTS IN THE MAIN WINDOW

Alt+T Turn on mono
Alt+K VST plugin window (experimental)
Alt+M Microphone
Alt+D Mode
Alt+V Volume
Alt+Q Equalizer preset
Alt+P Compressor preset
Alt+F Fix weak S (S-boost) preset
Alt+R Remove mains hum (Off, On 60 Hz, On 50 Hz)
Alt+L Voice clean-up preset
Alt+Z Customize voice clean-up: every value
Alt+E Equalizer, compressor and S-boost settings window
Alt+N Compare equalizer, compressor, S-boost and voice clean-up on and off
Alt+H Method
Alt+C Cable to play into
Alt+J Install own mic filter (experimental)
Alt+S Install own mic filter on all plugged-in microphones (experimental)
Alt+Y Remove own mic filter and restore the microphone
Alt+5 Test
Alt+G Play the comparison again
Alt+2 Say the mute cue through the screen reader (checkbox)
Alt+3 Windows voice for the mute cue (used when no screen reader speaks it)
Alt+4 Mute or unmute the microphone now
Alt+W Start SoundSetup with Windows, hidden in the tray (checkbox)
Alt+I Check for updates automatically
Alt+O Check for updates
Alt+U Status
Alt+B About SoundSetup: version, "Made by JC Fries Studio", the licence, the credits, a button to contact the developer and a button that opens a feedback window, where you type a message and Send sends it from the app, with no account and no mail program
Alt+A Hide to notification area
Alt+X Exit
Alt+0 Keyboard shortcuts: every system-wide key SoundSetup owns, what it is now, and Change to record a new one
Ctrl+Alt+M, while a SoundSetup window is focused: turn mono on and off.
Closing the window (Alt+F4 or Escape) only hides it in the notification area. Exit really closes SoundSetup.


MODE

- Best quality (recommended). After the Test, it uses the clearest choice for your mic: one whole channel untouched, or both channels lined up in time before mixing.
- Left channel only / Right channel only.
- Mix both channels, plain. The old way. Can sound hollow on a Realtek mic with two small mics apart.
- Mix both, fix out of phase. When your voice almost disappears when mixed.


WITHOUT EQUALIZER APO: THE VIRTUAL CABLE METHOD

Install VB-CABLE and restart. In Method (Alt+H), choose Virtual cable, and in Cable to play into (Alt+C), choose CABLE Input. In other apps (TeamTalk, J-Talk, Discord), choose CABLE Output as the microphone. SoundSetup must be running. It adds a little delay.


UNINSTALLING

Settings, Apps, Installed apps, SoundSetup, Uninstall. Or Start menu, SoundSetup, Uninstall SoundSetup. It asks if you also want to remove SoundSetup from Equalizer APO, so your microphone goes back to normal stereo. Your settings are kept in your AppData folder, in case you install again.
To put the microphone back to normal without uninstalling: "Remove own mic filter and restore the microphone" (Alt+Y). A leftover Equalizer APO setup from an older version is removed with "Remove Equalizer APO setup", which has no key since 1.6.x.


PORTABLE VERSION

The portable zip has SoundSetup.exe, MicTuneAPO.dll, MicTuneVstHost.exe, MicTuneVstHost32.exe, MicTuneTestVst.dll, nvdaControllerClient.dll, README.txt, NOTICE.txt, LICENSES.txt, COPYING.txt, NVDA-CONTROLLER-CLIENT-LICENSE.txt, diagnose.bat and diagnose.ps1. MicTuneVstHost.exe runs 64-bit plugins and MicTuneVstHost32.exe runs 32-bit ones; keep both, because SoundSetup picks the one your plugin needs. Keep them all in the same folder. The installer is the recommended way. The portable version also checks for updates; Update now installs the Setup version.


NOT YET TESTED

The volume keys, the Keyboard shortcuts window, the installer and the rename from MicTune have been run on Windows.
Not yet run on a real Windows PC: the VST host starting from the audio service, any real third-party VST plugin, and
the Voice clean-up and S-boost screens with a screen reader. The sound processing itself was tested with made-up
sounds. If something does not work, copy the whole Status text (Alt+U) and send it, or run diagnose.bat.


Credits to JC Fries Studio.
SoundSetup uses NAudio (MIT licence), the NVDA controller client (LGPL 2.1) and .NET (MIT licence), and its microphone filter is its own code. VB-CABLE is by VB-Audio. See LICENSES.txt.


MUTE HOTKEY (new in 1.7.1.0, EXPERIMENTAL)

Ctrl+Alt+F10 mutes and unmutes the microphone you chose in SoundSetup (the Microphone row above), from any program. It
is not the Windows default microphone: if Windows has another one as its default, that one is left alone. It uses
Windows' own mute switch, the same one as in Sound settings, and reads the real state on every press. If the microphone
you chose is unplugged, nothing is muted and SoundSetup says so.

The key itself is changed in the Keyboard shortcuts window (Alt+0, or the Keyboard shortcuts button in the main window), together with the volume keys. That window is the only place a key is set: the two lists that used to sit in the main window are gone.
After each press you hear "Mic muted" or "Mic on". The order: NVDA (if it is running), then JAWS (if it is running), then a Windows voice, then a beep (high = on, low = muted). Only one of them speaks.
The hotkey works only while SoundSetup is running. Hidden in the tray is fine. If SoundSetup is fully closed (Exit), the key does nothing.
Settings, in the main window: Mute hotkey modifier keys (Alt+R), Mute hotkey key (Alt+1), Say the mute cue through the screen reader (Alt+2), Windows voice (Alt+3), and "Mute or unmute the microphone now" (Alt+4), which tests it without the hotkey. The tray menu has Mute microphone too.
Start SoundSetup with Windows, hidden in the tray (Alt+W) is on by default. It starts quietly when you sign in. Nothing is shown or spoken. Uncheck it to stop. A quiet line is written to %APPDATA%\SoundSetup\start.log at each start, only for finding problems.
If another program already uses the hotkey, SoundSetup tries again a few times, then says so in the Status box. Choose other keys then.
The mono toggle Ctrl+Alt+M is unchanged: it works only while a SoundSetup window is focused.
nvdaControllerClient.dll (next to SoundSetup.exe) is NV Access's NVDA controller client, LGPL 2.1, used only to speak through NVDA. See NVDA-CONTROLLER-CLIENT-LICENSE.txt and NOTICE.txt.

START AFTER BOOT (new in 1.7.2.0, EXPERIMENTAL)

Setup adds a Task Scheduler task "SoundSetup start at sign-in" (limited rights, hidden). It starts SoundSetup right at sign-in, without the delay Windows adds to start-up entries. The start-up entry from 1.7.1.0 stays as a backup, and only one copy runs. The checkbox "Start SoundSetup with Windows" (Alt+W) still turns it on and off: when it is off, SoundSetup exits at once when Windows starts it. Uninstall removes the task.
The mute hotkey and the tray icon come first; listing the sound devices happens after.
VST: a plugin is now blocked only after two REAL crashes. A restart, shutdown or switching the microphone in another app no longer counts. If the host cannot start at boot, the filter tries again every 30 seconds. Try again in the VST window still clears a block.
%APPDATA%\SoundSetup\start.log has timing lines (milliseconds since SoundSetup started) to find out where the time goes.

BAD SOUND SAMPLES (new in 1.7.2.2)

If a broken driver or another program ever hands the microphone filters a garbage sound sample (not a number, or an absurdly huge one), the filters now treat it as a moment of silence instead of letting it poison their memory. Before, one such sample could leave the microphone silent or distorted until the audio stream restarted. Also, when Windows resets the audio stream, the filters now start with fresh memory.

UPDATE CHECKS (new in 1.7.2.1)

SoundSetup checks for a newer version at most once every 23 hours, even when you open it many times a day. Before, every start asked GitHub right away, and GitHub allows only a few checks an hour from one internet connection. When that limit is used up, the check said so. Now the limit is not used up by opening the app. Checking yourself with Check for updates (Alt+O) still works right away, any time.
