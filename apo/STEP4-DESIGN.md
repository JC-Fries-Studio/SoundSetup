# Step 4 design: install, uninstall, restore, safe mode (all keyboard-only, no GUI needed for recovery)

Confirmed from Equalizer APO's DeviceAPOInfo.cpp (GPL v2+, keep notices when ported):
- Mic APO attaches by writing OUR APO GUID string into the endpoint's
  HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\{endpointGuid}\FxProperties
  value "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5" (SFX slot; EAPO's slot table: ,1 LFX, ,2 GFX, ,5 SFX, ,6 MFX, ,7 EFX, ,13-15 multi).
- EAPO backs up to backup_<device>_<connection>.reg before touching FxProperties. We do the same, byte-exact export/import of the whole FxProperties key.
- COM registration: HKCR\CLSID\{A3F1C2E4-7B5D-4A96-8E2C-1D0F9B8A7C65}\InprocServer32 = <install dir>\MicTuneAPO.dll, ThreadingModel=Both. Plus AudioEngine registration under HKCR\AudioEngine\AudioProcessingObjects\ like EAPO's installer does (check ~/w/eapo/Setup).
- DisableProtectedAudioDG=1 under HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Audio is required or audiodg refuses unsigned APOs. Setting it weakens protected-audio paths: tell the user plainly.
- Our own state key: HKLM\SOFTWARE\JCFriesStudio\MicTune (matches the app's existing key): InstallDir, SafeMode (DWORD), per-endpoint backup file path.

Rules (from parent/user):
- Refuse to install on an endpoint whose FxProperties already lists Equalizer APO's GUID (extract EQUALIZERAPO_PRE_MIX_GUID value from ~/w/eapo/EqualizerAPO/*.h before coding).
- Uninstall = restore the byte-exact FxProperties backup, then remove our COM registration, then restart audiosrv.
- Safe mode: HKLM\SOFTWARE\JCFriesStudio\MicTune\SafeMode=1 -> APOProcess passes through unchanged (APO reads it on Initialize; cheap registry read, no file I/O in audiodg).
- Recovery without the GUI: recovery.bat (reg import backup + reg delete our CLSID + net restart audiosrv) and the .reg backup itself, both written to <install dir>\recovery\ at install time. Works even if the app is broken.
- Everything needs admin; app must say so and use a manifest with requireAdministrator for the install actions only.
