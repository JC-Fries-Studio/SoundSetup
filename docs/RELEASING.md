# Publishing SoundSetup on GitHub

Short steps, written for a screen reader. SoundSetup checks this address for updates:
https://api.github.com/repos/JC-Fries-Studio/SoundSetup/releases/latest

So the organization must be named exactly JC-Fries-Studio, the repository exactly SoundSetup, and it must be public.

## 1. Create the free organization JC-Fries-Studio (one time)

1. Sign in to github.com as carlo1996.
2. Open your profile menu (the button with your picture, top right), then Settings.
3. In the left side menu, choose Organizations.
4. Press the New organization button.
5. Choose the Free plan (Create a free organization).
6. Organization name: JC-Fries-Studio
7. Contact email: your email. "This organization belongs to": My personal account.
8. Accept the terms and press Next. You can skip adding members (Skip this step or Complete setup).

You are the owner of the organization. The links show JC-Fries-Studio, not carlo1996.

## 2. Create the public repository SoundSetup inside it (one time)

1. Go to https://github.com/organizations/JC-Fries-Studio/repositories/new
   (or open the organization page, then the Repositories tab, then New repository).
2. Owner: JC-Fries-Studio. Repository name: SoundSetup
3. Description (optional): Stereo microphone to clear mono, with equalizer and compressor. By JC Fries Studio.
4. Choose Public.
5. Leave "Add a README file", .gitignore and license all unchecked. The repository must be empty.
6. Press Create repository.

## 3. Push the code (one time)

If you already have the repository on your computer, unzip the main repo zip over it, then run `git add -A`, `git commit -m "1.6.2: EQ, compressor, S-boost and voice clean-up apply live per microphone"`, `git tag v1.6.2`, `git push`, `git push origin v1.6.2`. For a first push, unzip SoundSetup-git.zip (the folder SoundSetup-git with the history). You need Git for Windows (https://git-scm.com/download/win). Open Command Prompt or PowerShell and type:

```
cd path\to\SoundSetup-git
git remote add origin https://github.com/JC-Fries-Studio/SoundSetup.git
git push -u origin main
git push origin --tags
```

When Git asks you to sign in, a browser window opens; sign in as carlo1996 and choose Authorize. If you are asked for a password in the console, use a personal access token instead (GitHub, Settings, Developer settings, Personal access tokens), not your account password.

If `git remote add` says the remote already exists, type `git remote set-url origin https://github.com/JC-Fries-Studio/SoundSetup.git` instead.

## 4. Create the release (example: v1.6.2, notes in RELEASE-NOTES-1.6.2.md)

1. Go to https://github.com/JC-Fries-Studio/SoundSetup/releases/new
2. "Choose a tag": type v1.6.2 and pick the existing tag v1.6.2 (it was pushed in step 3).
3. Release title: SoundSetup 1.6.2
4. Description: the release notes. SoundSetup shows them in its update message, so plain short lines read best. For example:
   New name: MicTune (was Mono Mic). Installs over Mono Mic and keeps your settings.
   Automatic updates from GitHub.
5. Attach the files. Press "Attach binaries by dropping them here or selecting them" and choose these four files. Do not rename them:
   - SoundSetup-<version>-Setup.exe (from inside SoundSetup-<version>-Setup.zip; unzip it first)
   - SoundSetup-<version>-Setup.exe.sha256
   - SoundSetup-<version>-portable.zip
   - SoundSetup-<version>-source.zip (optional)
6. Leave "Set as a pre-release" unchecked. Keep "Set as the latest release" checked.
7. Wait until every file has finished uploading, then press Publish release.

The Setup exe and its .sha256 file are the two files the auto-update needs. Without the .sha256 file, SoundSetup refuses to install the update.

## Every future update

1. Change the version in three places: `<Version>` and `<FileVersion>` in src/MicTune.csproj, `!define VERSION` in installer/MicTune.nsi, and `V=` in build-release.sh (and the version lines in plugin/MicTuneDynamics.rc).
2. Run `./build-release.sh`. It writes the files to the out folder.
3. Commit and tag, then push. For version 1.6.2:

```
git add -A
git commit -m "1.6.2: what changed"
git tag v1.6.2
git push
git push origin v1.6.2
```

4. Create a new release with the tag v1.6.2, and upload with the same naming:
   - SoundSetup-1.6.2-Setup.exe
   - SoundSetup-1.6.2-Setup.exe.sha256
   - SoundSetup-1.6.2-portable.zip

Rules SoundSetup's updater relies on:

- The tag is v plus the version: v1.6.2. A higher number than the installed version is offered as an update.
- The installer is named SoundSetup-<version>-Setup.exe. An install older than 1.7.3.20 looks for MicTune-<version>-Setup.exe,
  and 1.7.3.20 and later prefer SoundSetup-<version>-Setup.exe and fall back to the MicTune- name.
- The checksum file is named exactly like the installer plus .sha256, and holds its SHA-256 (the build script makes it). If you make it by hand on Windows: `certutil -hashfile SoundSetup-<version>-Setup.exe SHA256` and save the hash line in the .sha256 file. A file named SHA256SUMS.txt listing the Setup also works.
- Drafts and pre-releases are ignored. Only the release marked Latest counts.

Within about a day, every SoundSetup with automatic checks on will offer the update. Check for updates (Alt+O) finds it right away.

## Build environment (Linux, for a fresh agent)

Beyond the .NET 10 SDK, gcc, zip and makensis (NSIS), the release build needs two more things, both for the own mic filter.

1. Zig, which compiles MicTuneAPO.dll and the two small Windows helpers without MSVC or MinGW.
   - `python3 -m pip install --user ziglang==0.17.1`. A copy of the wheel is kept at ~/toolchain/ for when the network is
     down: `python3 -m pip install --user ~/toolchain/ziglang-0.17.1-py3-none-manylinux_2_12_x86_64.manylinux2010_x86_64.musllinux_1_1_x86_64.whl`
   - Check: `python3 -m ziglang version` answers 0.17.1.

2. Three Microsoft headers. They are Microsoft's, they are not in this tree, and MicTuneAPO.dll cannot be compiled without them.
   - Package: Microsoft.Windows.SDK.CPP 10.0.26100.9457 from nuget.org (a .nupkg is a zip file). A copy is kept at
     ~/toolchain/sdk.nupkg.
   - Extract these three from `c/Include/10.0.26100.0/um/` into `~/w/sdk/inc/`, flat, no subfolders:
     audioenginebaseapo.h, AudioAPOTypes.h, audiomediatype.h
   - Check: `ls ~/w/sdk/inc` lists exactly those three names, and
     `unzip -l ~/toolchain/sdk.nupkg | grep -i audioenginebaseapo` shows where they come from.

apo/build-apo.sh reads the header folder from `MICTUNE_SDK_INC` and falls back to `~/w/sdk/inc`. build-release.sh calls it
only when `python3 -m ziglang version` works AND `$MICTUNE_SDK_INC/audioenginebaseapo.h` exists; otherwise it reuses the
apo/MicTuneAPO.dll already in the tree, so a release can quietly ship a filter that does not match plugin/*.h. Watch the
build log for "Zig or SDK headers missing: reusing apo/MicTuneAPO.dll", and expect two dllexport warnings from
MicTuneAPO.cpp, which are harmless. The built DLL lands in apo/MicTuneAPO.dll and dist/SoundSetup/MicTuneAPO.dll.

What proves what:

- The DSP in plugin/*.h is plain C, compiled by gcc for tests-linux (voice_test, plus the dumps the C# tests compare
  against). That proves the maths, and it runs on Linux.
- apo/mm_apo_glue.h is exercised by tests-linux/apo_glue_test, which is the same sample loop the DLL runs.
- Neither proves the DLL itself. COM registration, the audio engine, the registry keys and the sound can only be tested on
  Windows. A rebuilt MicTuneAPO.dll must be installed and heard on a Windows machine before it is published.

Deliberately left out of the source zip: .git, bin/, obj/, out/, dist/, apo/*.lib, apo/*.pdb, test-results.txt.
