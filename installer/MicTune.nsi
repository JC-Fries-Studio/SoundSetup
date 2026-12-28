; SoundSetup installer, by JC Fries Studio.
; Built on Linux with:  makensis -DSRCDIR=<folder with SoundSetup.exe, MicTuneDynamics.dll, README.txt> MicTune.nsi
; Standard Windows wizard pages (Modern UI 2), so NVDA, JAWS and Narrator read every page, button and checkbox.

Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma
RequestExecutionLevel admin

!define APPNAME "SoundSetup"
!define COMPANY "JC Fries Studio"
!define VERSION "1.7.3.59"
!define EXE "SoundSetup.exe"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\JCFriesStudio.MicTune"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define TASKNAME "SoundSetup start at sign-in"
!define APPROVEDKEY "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"
; Mono Mic: SoundSetup's name before 1.2.0. Setup removes it and moves its settings and Equalizer APO setup over.
!define OLDUNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\JCFriesStudio.MonoMic"
!define OLDNAME "Mono Mic"
; 1.7.3.9: the name the app had before the rename. Its program, shortcuts, Run value and scheduled task are removed
; during setup, so an update leaves one app and one set of shortcuts.
!define RENAMEDFROM "MicTune"
!define RENAMEDTASK "MicTune start at sign-in"
!define OLDEXE "MonoMic.exe"
!ifndef SRCDIR
  !define SRCDIR "..\dist\SoundSetup"
!endif
!ifndef OUTFILE
  !define OUTFILE "SoundSetup-${VERSION}-Setup.exe"
!endif

Name "${APPNAME} ${VERSION}"
OutFile "${OUTFILE}"
InstallDir "$PROGRAMFILES64\${APPNAME}"
InstallDirRegKey HKLM "${UNINSTKEY}" "InstallLocation"
BrandingText "${COMPANY}"

VIProductVersion "${VERSION}"
VIAddVersionKey /LANG=1033 "ProductName" "${APPNAME}"
VIAddVersionKey /LANG=1033 "CompanyName" "${COMPANY}"
VIAddVersionKey /LANG=1033 "LegalCopyright" "Copyright (c) 2026 ${COMPANY}"
VIAddVersionKey /LANG=1033 "FileDescription" "${APPNAME} ${VERSION} Setup"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "ProductVersion" "${VERSION}"

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "FileFunc.nsh"
!include "Sections.nsh"

; 1.7.3.7: section numbers for .onInit, where a section label cannot be used yet because the sections are declared
; further down. They are the declaration order below: 0 is "SoundSetup (required)", 1 is "Desktop shortcut". The tests
; read this file and check these two numbers against the order of the Section lines, so a reorder cannot go unnoticed.
!define SEC_MAIN 0
!define SEC_DESKTOP 1

!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC

!define MUI_WELCOMEPAGE_TITLE "Welcome to SoundSetup ${VERSION} Setup"
!define MUI_WELCOMEPAGE_TEXT "SoundSetup by ${COMPANY} turns a stereo microphone, like a Realtek microphone, into one clear channel, with an equalizer and a compressor.$\r$\n$\r$\nIf an older SoundSetup, or Mono Mic (its name before 1.2.0), is installed or running, Setup closes it and installs this version in its place. Your settings are kept.$\r$\n$\r$\nSoundSetup carries everything it needs: there is nothing else to install. SoundSetup 1.7.0 has its own microphone filter and does not need Equalizer APO. The filter is experimental and is not turned on by Setup."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "SoundSetup ${VERSION} is installed"
!define MUI_FINISHPAGE_TEXT "SoundSetup is in the Start menu. If a copy was running, Setup closed it first, so it could replace its files; leave Open SoundSetup now ticked to start it again.$\r$\n$\r$\nThe equalizer, compressor and microphone filter keep working inside Windows without it. Ctrl+Alt+M turns mono on and off while a SoundSetup window is focused."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Open SoundSetup now"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\README.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Open the Read me first file"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_TEXT_REBOOT "A restart finishes the update. As the computer starts, Windows puts the new SoundSetup microphone filter in place and clears away what is left of the old folder, before anything uses them. Until then SoundSetup runs with the filter that is already installed."
!define MUI_FINISHPAGE_TEXT_REBOOTNOW "Restart now"
!define MUI_FINISHPAGE_TEXT_REBOOTLATER "I will restart later"
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Var OldDir
Var Relaunch
; 1.7.3.15: the folder an older install lives in, when it is the old program folder that is being moved.
Var MigrateFrom

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "SoundSetup needs 64-bit Windows 10 or 11."
    Abort
  ${EndIf}
  SetRegView 64
  ; 1.7.3.15: the program now lives in C:\Program Files\SoundSetup. An install in the old MicTune folder is moved
  ; there: its folder is read from its own uninstall entry, everything is installed into the new folder, and the old
  ; folder is cleared away afterwards (what Windows audio still holds goes at the next restart). A folder he chose
  ; himself, with another name, is kept as it is: only the old program folder is moved.
  StrCpy $MigrateFrom ""
  ReadRegStr $0 HKLM "${UNINSTKEY}" "InstallLocation"
  ${If} $0 != ""
    ${GetFileName} "$0" $1
    ${If} $1 == "${RENAMEDFROM}"
      StrCpy $MigrateFrom $0
      StrCpy $INSTDIR "$PROGRAMFILES64\${APPNAME}"
      DetailPrint "An older install in $MigrateFrom is moved to $INSTDIR"
    ${Else}
      StrCpy $INSTDIR $0
    ${EndIf}
  ${EndIf}
  ; Mono Mic installed? It is removed during setup.
  ReadRegStr $OldDir HKLM "${OLDUNINSTKEY}" "InstallLocation"
  ; 1.7.3.7: the desktop shortcut box starts the way the desktop already is, so his choice carries over from one
  ; version to the next instead of asking again every time. It is checked here, in .onInit, so a silent update
  ; (/S, which never shows the components page) keeps his shortcut too instead of deleting it.
  SetShellVarContext all
  ${IfNot} ${FileExists} "$DESKTOP\${APPNAME}.lnk"
  ${AndIfNot} ${FileExists} "$DESKTOP\${RENAMEDFROM}.lnk"
    SetShellVarContext current
    ${If} ${FileExists} "$DESKTOP\${APPNAME}.lnk"
      SectionSetFlags ${SEC_DESKTOP} ${SF_SELECTED}
    ${ElseIf} ${FileExists} "$DESKTOP\${RENAMEDFROM}.lnk"
      SectionSetFlags ${SEC_DESKTOP} ${SF_SELECTED}
    ${EndIf}
    SetShellVarContext all
  ${Else}
    SectionSetFlags ${SEC_DESKTOP} ${SF_SELECTED}
  ${EndIf}
  ; /RELAUNCH: SoundSetup's own Update now. Open SoundSetup again when done.
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/RELAUNCH" $1
  ${IfNot} ${Errors}
    StrCpy $Relaunch "1"
  ${EndIf}
FunctionEnd

; 1.7.3.11: close everything that can hold the files, before a single byte is written.
; He hit NSIS's own "Error opening file for writing: ...nvdaControllerClient.dll, Abort/Retry/Ignore" during an
; update: the old copy was still running, and the close step only killed the new exe name, so a running
; MicTune.exe (the name before 1.7.3.9) was never touched.
; Order: ask each program to close, wait, then force the ones still there, then check that every file Setup is
; about to replace can actually be written, and say plainly which one it cannot and what to close.
Var ClosedSomething

Function CloseSoundSetup
  StrCpy $ClosedSomething "0"
  ; The new name and the old name, asked first (taskkill without /F), so a running copy closes the way it would
  ; from its own Exit: it saves and leaves. SoundSetup saves every setting as it changes, so nothing is lost.
  nsExec::ExecToStack 'taskkill /IM ${EXE}'
  Pop $0
  Pop $1
  ${If} $1 != ""
    StrCpy $ClosedSomething "1"
  ${EndIf}
  nsExec::ExecToStack 'taskkill /IM ${RENAMEDFROM}.exe'
  Pop $0
  Pop $1
  ${If} $1 != ""
    StrCpy $ClosedSomething "1"
  ${EndIf}
  Sleep 1500
  ; Still there after a second and a half: end it.
  nsExec::ExecToStack 'taskkill /IM ${EXE} /F'
  Pop $0
  Pop $1
  ${If} $1 != ""
    StrCpy $ClosedSomething "1"
  ${EndIf}
  nsExec::ExecToStack 'taskkill /IM ${RENAMEDFROM}.exe /F'
  Pop $0
  Pop $1
  ${If} $1 != ""
    StrCpy $ClosedSomething "1"
  ${EndIf}
  ; The VST host holds MicTuneVstHost.exe and can be running under the audio service's account.
  ; 1.7.3.41: three results, three Pops. The first of these had none, so one value stayed on the installer stack for the
  ; rest of the install and every later Pop read the wrong one.
  nsExec::ExecToLog 'taskkill /IM MicTuneVstHost.exe /F'
  Pop $0
  nsExec::ExecToLog 'taskkill /IM MicTuneVstHost32.exe /F'
  Pop $0
  ; Mono Mic held the Ctrl+Alt+M hotkey.
  nsExec::ExecToLog 'taskkill /IM ${OLDEXE} /F'
  Pop $0
  Sleep 800
FunctionEnd

!macro CheckOneWritable WHAT
  ; 1.7.3.17: a file that is not there cannot be in use, so a missing file or a missing folder is skipped: on a machine
  ; that never had SoundSetup the folder does not exist yet, and every probe used to fail and be reported as a lock.
  ; Only a real sharing or lock violation (Windows error 32 or 33) counts as "in use". Anything else, a permissions
  ; problem for example, is written down and reported as what it is, and never stops the install.
  ${If} ${FileExists} "${WHAT}"
    ClearErrors
    FileOpen $R8 "${WHAT}" a
    ${If} ${Errors}
      ; 1.7.3.59 (review item 16): ANY failure to open is treated as "in use" and the file is named. Reading GetLastError
      ; here raced NSIS's own error handling, which could turn a locked file into "Windows error 0" and let the raw
      ; Abort/Retry/Ignore box through - the thing 1.7.3.17 removed.
      StrCpy $R7 "$R7${WHAT}$\r$\n"
    ${Else}
      FileClose $R8
    ${EndIf}
  ${EndIf}
!macroend

; Every file Setup is about to replace must be writable now. If one is not, say which one and what to close,
; instead of letting NSIS show its raw Abort/Retry/Ignore box.
Function CheckFilesWritable
  StrCpy $R7 ""
  StrCpy $R6 ""
  !insertmacro CheckOneWritable "$INSTDIR\${EXE}"
  !insertmacro CheckOneWritable "$INSTDIR\${RENAMEDFROM}.exe"
  !insertmacro CheckOneWritable "$INSTDIR\nvdaControllerClient.dll"
  !insertmacro CheckOneWritable "$INSTDIR\Uninstall SoundSetup.exe"
  !insertmacro CheckOneWritable "$INSTDIR\README.txt"
  !insertmacro CheckOneWritable "$INSTDIR\LICENSES.txt"
  !insertmacro CheckOneWritable "$INSTDIR\NOTICE.txt"
  !insertmacro CheckOneWritable "$INSTDIR\COPYING.txt"
  !insertmacro CheckOneWritable "$INSTDIR\diagnose.bat"
  !insertmacro CheckOneWritable "$INSTDIR\diagnose.ps1"
  ; 1.7.3.17: files Setup could not check for another reason are said out loud, and the install carries on.
  ${If} $R6 != ""
    DetailPrint "Could not check these files first: $R6"
    MessageBox MB_OK|MB_ICONINFORMATION "Setup could not check whether these files are free to replace:$\r$\n$\r$\n$R6$\r$\nSetup will replace them anyway." /SD IDOK
  ${EndIf}
  ; Only a file that exists and is really held open is listed here.
  ${If} $R7 != ""
    MessageBox MB_OK|MB_ICONSTOP "Setup cannot replace these files, because another program has them open:$\r$\n$\r$\n$R7$\r$\nClose SoundSetup from the notification area (right-click its icon, then Exit), and close anything else that uses the microphone, then run Setup again. Nothing has been changed yet." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Function RemoveMonoMic
  ; Removes the Mono Mic program, shortcuts, start-with-Windows entry and uninstall entry.
  ; Its settings stay in %APPDATA%\MonoMic (SoundSetup copies them on its first start), and its Equalizer APO
  ; setup is moved to SoundSetup below, so the old uninstaller is not run: it would switch the microphone back to stereo.
  SetShellVarContext all
  ${If} $OldDir != ""
  ${AndIf} $OldDir != $INSTDIR
    Delete "$OldDir\${OLDEXE}"
    Delete "$OldDir\MonoMicDynamics.dll"
    Delete "$OldDir\README.txt"
    Delete "$OldDir\LICENSES.txt"
    Delete "$OldDir\BASAHIN-MUNA.txt"
    Delete "$OldDir\startup.txt"
    Delete "$OldDir\Uninstall ${OLDNAME}.exe"
    RMDir "$OldDir"
  ${EndIf}
  ; Same folder chosen for SoundSetup: only the old files go.
  Delete "$INSTDIR\${OLDEXE}"
  Delete "$INSTDIR\MonoMicDynamics.dll"
  Delete "$INSTDIR\Uninstall ${OLDNAME}.exe"
  Delete "$SMPROGRAMS\${OLDNAME}\${OLDNAME}.lnk"
  Delete "$SMPROGRAMS\${OLDNAME}\Read me first.lnk"
  Delete "$SMPROGRAMS\${OLDNAME}\Uninstall ${OLDNAME}.lnk"
  RMDir "$SMPROGRAMS\${OLDNAME}"
  Delete "$DESKTOP\${OLDNAME}.lnk"
  DeleteRegValue HKCU "${RUNKEY}" "MonoMic"
  DeleteRegKey HKLM "${OLDUNINSTKEY}"
FunctionEnd

; 1.7.3.14: files the Windows audio service keeps loaded cannot be deleted or overwritten, and it will not release
; them while the filter is on a microphone. He wants a restart when the filter changes, so the new one runs cleanly and
; no old copy stays loaded. So: stage the new file beside the old one, and if it really is a different file, let Windows
; swap it in at the next start, before the audio service loads anything. If the file is unchanged, nothing happens and
; no restart is asked for. Renaming the loaded file aside is deliberately not done any more.
!macro ReplaceInUse NAME
  SetOutPath "$INSTDIR"
  ${IfNot} ${FileExists} "$INSTDIR\${NAME}"
    ; First install: nothing to replace.
    SetOverwrite try
    ClearErrors
    File "${SRCDIR}\${NAME}"
    ${If} ${Errors}
      StrCpy $R6 "$R6${NAME}$\r$\n"
    ${Else}
      DetailPrint "${NAME}: installed"
    ${EndIf}
  ${Else}
    Delete "$INSTDIR\${NAME}.new"
    ClearErrors
    SetOverwrite try
    File "/oname=${NAME}.new" "${SRCDIR}\${NAME}"
    ${If} ${Errors}
      StrCpy $R6 "$R6${NAME}$\r$\n"
    ${Else}
      ; Is the installed file already this one? Then there is nothing to do and no restart to ask for.
      nsExec::ExecToStack 'cmd /c fc /b "$INSTDIR\${NAME}.new" "$INSTDIR\${NAME}" >nul'
      Pop $0
      Pop $1
      ${If} $0 == "0"
        Delete "$INSTDIR\${NAME}.new"
        DetailPrint "${NAME}: already up to date, nothing to do"
      ${Else}
        ClearErrors
        FileOpen $R0 "$INSTDIR\${NAME}" a
        ${IfNot} ${Errors}
          ; Nobody has it loaded, so it can be replaced now and no restart is needed for it.
          FileClose $R0
          Delete "$INSTDIR\${NAME}"
          Rename "$INSTDIR\${NAME}.new" "$INSTDIR\${NAME}"
          DetailPrint "${NAME}: replaced"
        ${Else}
          ; Windows audio has it loaded. Leave the staged copy beside it and let Windows move it into place at the next
          ; start (MoveFileEx with MOVEFILE_DELAY_UNTIL_REBOOT), before the audio service loads the filter.
          Rename /REBOOTOK "$INSTDIR\${NAME}.new" "$INSTDIR\${NAME}"
          SetRebootFlag true
          StrCpy $R5 "1"
          DetailPrint "${NAME}: changed and in use by Windows audio; Windows puts the new one in place at the next restart"
        ${EndIf}
      ${EndIf}
    ${EndIf}
  ${EndIf}
!macroend

; 1.7.3.59, his ask: replace the filter without asking for a restart. audiodg.exe is the process that maps an APO, and it
; goes when the Windows audio service stops, so the DLL is free once the service is down. The file is still staged as .new
; and moved into place, so a half-written file can never be left behind. If it is still locked after the service stops, or
; the service will not start again, this falls back to exactly what 1.7.3.59 did: stage it, let Windows put it in place at
; the next start, and say so. MicTuneAPO.dll only; the VST host executables are not held by audiodg, so they keep ReplaceInUse.
!macro ReplaceApoDll
  SetOutPath "$INSTDIR"
  ${IfNot} ${FileExists} "$INSTDIR\MicTuneAPO.dll"
    SetOverwrite try
    ClearErrors
    File "${SRCDIR}\MicTuneAPO.dll"
    ${If} ${Errors}
      StrCpy $R6 "$R6MicTuneAPO.dll$\r$\n"
    ${Else}
      DetailPrint "MicTuneAPO.dll: installed"
    ${EndIf}
  ${Else}
    Delete "$INSTDIR\MicTuneAPO.dll.new"
    ClearErrors
    SetOverwrite on
    File /oname=$INSTDIR\MicTuneAPO.dll.new "${SRCDIR}\MicTuneAPO.dll"
    ${If} ${Errors}
      StrCpy $R6 "$R6MicTuneAPO.dll$\r$\n"
    ${Else}
      ClearErrors
      FileOpen $R0 "$INSTDIR\MicTuneAPO.dll" a
      ${IfNot} ${Errors}
        ; nobody has it loaded: replace it now, no restart and no service restart needed
        FileClose $R0
        Delete "$INSTDIR\MicTuneAPO.dll"
        Rename "$INSTDIR\MicTuneAPO.dll.new" "$INSTDIR\MicTuneAPO.dll"
        DetailPrint "MicTuneAPO.dll: replaced"
      ${Else}
        DetailPrint "MicTuneAPO.dll: in use by Windows audio; stopping the audio service to replace it without a restart"
        ; 1.7.3.59 (review pass 3): the note goes down BEFORE the service is stopped, so a run that is killed here still
        ; explains the silence at the next start. It is written beside the program only: $APPDATA follows SetShellVarContext
        ; in the installer (it is "all" here, so it means C:\ProgramData, not the user's folder), and an elevation under a
        ; different administrator account has a different profile again. The app reads this file, says it once, and records
        ; that it has been said in the user's own folder.
        FileOpen $R0 "$INSTDIR\audio-service-down.txt" w
        FileWrite $R0 "SoundSetup stopped the Windows audio service to replace the microphone filter. If you can hear nothing and the screen reader is silent, restart the computer: the sound and the voice come back with the restart."
        FileClose $R0
        nsExec::ExecToLog 'net stop audiosrv /y'
        Pop $R8
        StrCpy $R7 0
        micTune_apo_retry:
          Sleep 400
          ClearErrors
          FileOpen $R0 "$INSTDIR\MicTuneAPO.dll" a
          ${IfNot} ${Errors}
            FileClose $R0
            Goto micTune_apo_free
          ${EndIf}
          IntOp $R7 $R7 + 1
          IntCmp $R7 20 micTune_apo_giveup micTune_apo_retry micTune_apo_retry
        micTune_apo_free:
          Delete "$INSTDIR\MicTuneAPO.dll"
          Rename "$INSTDIR\MicTuneAPO.dll.new" "$INSTDIR\MicTuneAPO.dll"
          ; 1.7.3.59 (review item N7): only claim it when the staged file really went. If it is still there, the replace did
          ; not happen, and the next-start path is the honest answer instead of a success message.
          ${If} ${FileExists} "$INSTDIR\MicTuneAPO.dll.new"
            Goto micTune_apo_giveup
          ${EndIf}
          ; the service must come back: no sound and no screen reader speech without it. Give it 20 seconds (10 tries, two
          ; seconds apart, 1.7.3.59 pass 3); a start that is going to work takes a second or two.
          StrCpy $R7 0
          micTune_apo_start:
            nsExec::ExecToLog 'net start audiosrv'
            Pop $R8
            StrCmp $R8 "0" micTune_apo_replaced
            Sleep 2000
            IntOp $R7 $R7 + 1
            IntCmp $R7 10 micTune_apo_service_down micTune_apo_start micTune_apo_start
          micTune_apo_service_down:
          ; 1.7.3.59 (review items N6, N8): in a silent install a message box is auto-dismissed and DetailPrint goes nowhere,
          ; so the failure is made visible in the two ways that survive it: a note the app reads and speaks at its next
          ; start, and a forced restart, which is the only thing that reliably brings audio back.
          ; 1.7.3.59 (review pass 3): one note, beside the program, which is where the app reads it.
          FileOpen $R0 "$INSTDIR\audio-service-down.txt" w
          FileWrite $R0 "The Windows audio service did not start after the update. Restart the computer: the new filter is in place, and the sound and the screen reader voice come back with the restart."
          FileClose $R0
          SetRebootFlag true
          StrCpy $R5 "1"
          MessageBox MB_OK|MB_ICONEXCLAMATION "The new filter is in place, but the Windows audio service did not start, so there is no sound and no screen reader speech until it does. Restart the computer." /SD IDOK
          DetailPrint "MicTuneAPO.dll: replaced, but the audio service did not start; a restart is needed and the next start will say so"
          Goto micTune_apo_done
        micTune_apo_replaced:
          Delete "$INSTDIR\audio-service-down.txt"
          DetailPrint "MicTuneAPO.dll: replaced after restarting the Windows audio service, no restart needed"
          Goto micTune_apo_done
        micTune_apo_giveup:
          ; still locked after the service stop: put the service back, then fall back to the next-start rename.
          ; 1.7.3.59 (review pass 2): this path never compared the start's exit code, and it is the machine most likely to
          ; have a dead service, so it gets the same retries and the same note.
          StrCpy $R7 0
          micTune_apo_giveup_start:
            nsExec::ExecToLog 'net start audiosrv'
            Pop $R8
            StrCmp $R8 "0" micTune_apo_giveup_ok
            Sleep 2000
            IntOp $R7 $R7 + 1
            IntCmp $R7 10 micTune_apo_giveup_down micTune_apo_giveup_start micTune_apo_giveup_start
          micTune_apo_giveup_down:
            FileOpen $R0 "$INSTDIR\audio-service-down.txt" w
            FileWrite $R0 "The Windows audio service did not start after the update. Restart the computer: the sound and the screen reader voice come back with the restart."
            FileClose $R0
            ; 1.7.3.59 (review pass 4): without this jump the note written just above falls straight into the branch below that
            ; deletes it, so the one path this note exists for would have explained nothing.
            Goto micTune_apo_giveup_up
          micTune_apo_giveup_ok:
          ; the service is back, so the note written before the stop no longer applies: the sound is working, only the new
          ; filter waits for the restart.
          Delete "$INSTDIR\audio-service-down.txt"
          Goto micTune_apo_giveup_up
          micTune_apo_giveup_up:
          Rename /REBOOTOK "$INSTDIR\MicTuneAPO.dll.new" "$INSTDIR\MicTuneAPO.dll"
          SetRebootFlag true
          StrCpy $R5 "1"
          DetailPrint "MicTuneAPO.dll: still in use; Windows puts the new one in place at the next restart"
        micTune_apo_done:
      ${EndIf}
    ${EndIf}
  ${EndIf}
!macroend

; 1.7.3.17: one plain copy, with its own failure noted instead of NSIS's Abort/Retry/Ignore box.
!macro CopyOrNote NAME
  ClearErrors
  File "${SRCDIR}\${NAME}"
  ${If} ${Errors}
    StrCpy $R6 "$R6${NAME}$\r$\n"
  ${EndIf}
!macroend

; 1.7.3.7: one desktop shortcut and one Start menu group, in one place.
; The all-users desktop and the signed-in user's desktop are two different folders, and Windows shows both on the
; desktop (all the more so when the user's Desktop is redirected to OneDrive), so a shortcut left in the other one
; looked like a second SoundSetup icon. Every install clears both before writing the one it wants, and the uninstaller
; clears both, so an update leaves exactly one shortcut if he wants one and none if he does not.
!macro ClearDesktopShortcut
  SetShellVarContext current
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete "$DESKTOP\${RENAMEDFROM}.lnk"
  SetShellVarContext all
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete "$DESKTOP\${RENAMEDFROM}.lnk"
!macroend

; The same for the Start menu: a loose shortcut or a group folder left by an earlier version in either place would
; show a second SoundSetup next to the new one.
!macro ClearStartMenu
  SetShellVarContext current
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Read me first.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Uninstall SoundSetup.lnk"
  RMDir "$SMPROGRAMS\${APPNAME}"
  Delete "$SMPROGRAMS\${RENAMEDFROM}.lnk"
  Delete "$SMPROGRAMS\${RENAMEDFROM}\${RENAMEDFROM}.lnk"
  Delete "$SMPROGRAMS\${RENAMEDFROM}\Read me first.lnk"
  Delete "$SMPROGRAMS\${RENAMEDFROM}\Uninstall ${RENAMEDFROM}.lnk"
  RMDir "$SMPROGRAMS\${RENAMEDFROM}"
  SetShellVarContext all
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Read me first.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Uninstall SoundSetup.lnk"
  RMDir "$SMPROGRAMS\${APPNAME}"
  Delete "$SMPROGRAMS\${RENAMEDFROM}.lnk"
  Delete "$SMPROGRAMS\${RENAMEDFROM}\${RENAMEDFROM}.lnk"
  Delete "$SMPROGRAMS\${RENAMEDFROM}\Read me first.lnk"
  Delete "$SMPROGRAMS\${RENAMEDFROM}\Uninstall ${RENAMEDFROM}.lnk"
  RMDir "$SMPROGRAMS\${RENAMEDFROM}"
!macroend

Section "SoundSetup (required)" SecMain
  SectionIn RO
  SetShellVarContext all
  Call CloseSoundSetup
  Call RemoveMonoMic
  SetShellVarContext all
  ; 1.7.3.16: the folder is made first. On a clean machine it does not exist yet, and a check inside a folder that is
  ; not there can only fail; it also means the pages have somewhere to write to whatever the check finds.
  CreateDirectory "$INSTDIR"
  ; 1.7.3.11: nothing is written until every file to be replaced is free.
  Call CheckFilesWritable
  DetailPrint "Closed a running copy of SoundSetup or MicTune before copying: $ClosedSomething"
  SetOutPath "$INSTDIR"
  StrCpy $R6 ""
  SetOverwrite try
  File "${SRCDIR}\${EXE}"
  IfErrors 0 exe_copied
  ; 1.7.3.16: antivirus can hold a freshly written file for a moment. Wait and try once more before saying anything.
  Sleep 1500
  ClearErrors
  File "${SRCDIR}\${EXE}"
  IfErrors 0 exe_copied
  MessageBox MB_OK|MB_ICONSTOP "Setup could not write SoundSetup.exe. Something is holding the file: a copy of SoundSetup that is still open, or antivirus software scanning the new file. Wait a moment and run Setup again. If it keeps happening, add the SoundSetup folder to your antivirus exclusions. Nothing has been changed." /SD IDOK
  Abort
  exe_copied:
  SetOverwrite on
  ; SoundSetup 1.6.2 does not use Equalizer APO any more: the old compressor file is not installed.
  Delete "$INSTDIR\MicTuneDynamics.dll"
  ; Experimental own microphone filter. Only copied here; nothing is registered until the user presses Install in SoundSetup.
  ; The Windows audio service keeps this file loaded while the filter is on a microphone, so it goes through the
  ; rename path (1.7.3.14) rather than a plain copy.
  !insertmacro ReplaceApoDll
  ; 1.7.0 (EXPERIMENTAL): the VST host program and SoundSetup's own test plugin. Nothing runs until the user turns VST on in SoundSetup.
  ; Both can be loaded by the audio service, so both go through the rename path too.
  !insertmacro ReplaceInUse MicTuneVstHost.exe
  ; 1.7.3.35: the same host built for x86, used only for 32-bit plugins in the VST chain.
  !insertmacro ReplaceInUse MicTuneVstHost32.exe
  !insertmacro ReplaceInUse MicTuneTestVst.dll
  ; 1.7.3.0: the 1.6.2 fallback filter and use-1.6.2-filter.bat are gone. Alt+Y and recovery.bat are the way back.
  SetOutPath "$INSTDIR"
  ; 1.7.2.0: NVDA controller client (LGPL 2.1, from NV Access), used only to speak the mute cue through NVDA. Separate file, replaceable.
  ; 1.7.3.17: each copy notes its own failure, so a file another program holds never brings up NSIS's own box.
  SetOverwrite try
  !insertmacro CopyOrNote nvdaControllerClient.dll
  !insertmacro CopyOrNote NVDA-CONTROLLER-CLIENT-LICENSE.txt
  !insertmacro CopyOrNote README.txt
  !insertmacro CopyOrNote LICENSES.txt
  !insertmacro CopyOrNote NOTICE.txt
  !insertmacro CopyOrNote COPYING.txt
  !insertmacro CopyOrNote diagnose.bat
  !insertmacro CopyOrNote diagnose.ps1
  ; 1.7.3.17: anything that could not be written is named once, here, and Setup stops only then.
  ${If} $R6 != ""
    MessageBox MB_OK|MB_ICONSTOP "Setup could not write these files:$\r$\n$\r$\n$R6$\r$\nSomething is holding them: a copy of SoundSetup that is still open, or antivirus software scanning the new files. Wait a moment and run Setup again. If it keeps happening, add the SoundSetup folder to your antivirus exclusions." /SD IDOK
    Abort
  ${EndIf}
  ; An older Read me in Filipino from the portable zip, if someone copied it here.
  Delete "$INSTDIR\BASAHIN-MUNA.txt"
  ; 1.7.2.0: only the old Mono Mic startup entry is removed here; SoundSetup keeps its own optional one.
  Delete "$INSTDIR\startup.txt"
  Call RemoveStartupEntries

  ; 1.7.3.9: the program and the start-with-Windows pieces of the old name are removed, so an update replaces the
  ; old install instead of leaving a MicTune.exe, a Run entry pointing at it, or a second logon task behind.
  Delete "$INSTDIR\${RENAMEDFROM}.exe"
  DeleteRegValue HKCU "${RUNKEY}" "${RENAMEDFROM}"
  DeleteRegValue HKCU "${APPROVEDKEY}" "${RENAMEDFROM}"
  nsExec::ExecToLog 'schtasks /Delete /TN "${RENAMEDTASK}" /F'
  Pop $0
  Call CreateLogonTask
  WriteUninstaller "$INSTDIR\Uninstall SoundSetup.exe"
  !insertmacro ClearStartMenu
  SetShellVarContext all
  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "SoundSetup by ${COMPANY}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Read me first.lnk" "$INSTDIR\README.txt"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Uninstall SoundSetup.lnk" "$INSTDIR\Uninstall SoundSetup.exe"

  WriteRegStr HKLM "${UNINSTKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNINSTKEY}" "Publisher" "${COMPANY}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall SoundSetup.exe"'
  WriteRegStr HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall SoundSetup.exe" /S'
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" "$0"

  ; Mono Mic was set up in Equalizer APO: move that setup (microphone, mode, equalizer, compressor) to SoundSetup,
  ; and take the old Mono Mic lines out, so the microphone is processed once.
  nsExec::ExecToLog '"$INSTDIR\${EXE}" --migrate-monomic "$TEMP\MicTune-migrate.txt"'
  Pop $0
  Delete "$TEMP\MicTune-migrate.txt"

  ; An own filter installed by an earlier version has an older recovery.bat: write this version's (needs administrator, which Setup has).
  nsExec::ExecToLog '"$INSTDIR\${EXE}" --ownapo-refresh-recovery'
  Pop $0

  ; 1.7.3.15: a filter installed from the old folder has its COM registration pointing at the old copy. Point it at
  ; this one before the old folder is cleared away, or the microphone would lose its filter at the next start.
  ${If} $MigrateFrom != ""
    nsExec::ExecToLog '"$INSTDIR\${EXE}" --ownapo-repoint "$TEMP\MicTune-repoint.txt"'
    Pop $0
    IfFileExists "$TEMP\MicTune-repoint.txt" 0 +2
      DetailPrint "The filter's registration could not be moved to the new folder"
    Delete "$TEMP\MicTune-repoint.txt"
    Call MigrateOldFolder
  ${EndIf}

SectionEnd

Section /o "Desktop shortcut" SecDesktop
  !insertmacro ClearDesktopShortcut
  SetShellVarContext all
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "SoundSetup by ${COMPANY}"
SectionEnd

; 1.7.2.0: a Task Scheduler task "At log on" for the signed-in user, limited rights, hidden. It starts SoundSetup as soon as the user signs in,
; without the extra wait Windows adds to Run entries. The Run entry written by the app stays as a backup, and SoundSetup's single-instance lock
; makes the second start leave quietly. Whether SoundSetup really starts is decided by the app's setting "Start SoundSetup with Windows".
; 1.7.3.15: after a move, the old program folder is cleared away. Everything that can go now goes now, so no dead
; program is left behind; the filter files the Windows audio service keeps loaded, and the folder itself, go at the
; next restart, and the last page says so. Nothing here touches the new folder.
Function MigrateOldFolder
  ${If} $MigrateFrom == ""
    Return
  ${EndIf}
  DetailPrint "Clearing away the old program folder: $MigrateFrom"
  ; The old program first, so nothing in the old folder can be started any more.
  Delete "$MigrateFrom\${EXE}"
  Delete "$MigrateFrom\${RENAMEDFROM}.exe"
  Delete "$MigrateFrom\Uninstall SoundSetup.exe"
  Delete "$MigrateFrom\README.txt"
  Delete "$MigrateFrom\LICENSES.txt"
  Delete "$MigrateFrom\NOTICE.txt"
  Delete "$MigrateFrom\COPYING.txt"
  Delete "$MigrateFrom\diagnose.bat"
  Delete "$MigrateFrom\diagnose.ps1"
  Delete "$MigrateFrom\nvdaControllerClient.dll"
  Delete "$MigrateFrom\NVDA-CONTROLLER-CLIENT-LICENSE.txt"
  Delete "$MigrateFrom\startup.txt"
  Delete "$MigrateFrom\BASAHIN-MUNA.txt"
  Delete "$MigrateFrom\MicTuneDynamics.dll"
  Delete "$MigrateFrom\use-1.6.2-filter.bat"
  ; 1.7.3.31: the FxProperties backups in recovery are what --ownapo-remove needs to put the microphone back. They used
  ; to be deleted with the old folder, and the new folder was not created yet, so a filter installed from the old folder
  ; could never be taken off again and recovery.bat was gone. Copy the backups across first, then clear the old folder.
  CreateDirectory "$INSTDIR\recovery"
  CopyFiles /SILENT "$MigrateFrom\recovery\*.reg" "$INSTDIR\recovery"
  CopyFiles /SILENT "$MigrateFrom\recovery\*.bat" "$INSTDIR\recovery"
  CopyFiles /SILENT "$MigrateFrom\recovery\*.ps1" "$INSTDIR\recovery"
  RMDir /r "$MigrateFrom\recovery"
  RMDir /r "$MigrateFrom\fallback"
  ; These can be loaded by the Windows audio service, so they may not go until the restart.
  Delete /REBOOTOK "$MigrateFrom\MicTuneAPO.dll"
  Delete /REBOOTOK "$MigrateFrom\MicTuneAPO.dll.new"
  Delete /REBOOTOK "$MigrateFrom\MicTuneVstHost.exe"
  Delete /REBOOTOK "$MigrateFrom\MicTuneVstHost.exe.new"
  Delete /REBOOTOK "$MigrateFrom\MicTuneTestVst.dll"
  Delete /REBOOTOK "$MigrateFrom\MicTuneTestVst.dll.new"
  RMDir "$MigrateFrom"
  IfFileExists "$MigrateFrom\*.*" 0 migrate_gone
    ; Something is still there, because Windows audio has the filter loaded: Windows removes it, and then the folder,
    ; as the computer starts.
    RMDir /REBOOTOK "$MigrateFrom"
    SetRebootFlag true
    StrCpy $R5 "1"
    DetailPrint "The old folder goes at the next restart, because Windows audio still has its filter loaded"
  migrate_gone:
  ; The start-with-Windows values pointed at the program that has just gone. SoundSetup writes its own again the next
  ; time it starts, from its new folder.
  DeleteRegValue HKCU "${RUNKEY}" "${APPNAME}"
  DeleteRegValue HKCU "${APPROVEDKEY}" "${APPNAME}"
  DeleteRegValue HKCU "${RUNKEY}" "${RENAMEDFROM}"
  DeleteRegValue HKCU "${APPROVEDKEY}" "${RENAMEDFROM}"
FunctionEnd

Function CreateLogonTask
  ReadEnvStr $R2 USERDOMAIN
  ReadEnvStr $R3 USERNAME
  StrCmp $R3 "" task_done
  StrCmp $R2 "" 0 +2
    ReadEnvStr $R2 COMPUTERNAME
  nsExec::ExecToLog 'schtasks /Delete /TN "${TASKNAME}" /F'
  Pop $0
  FileOpen $0 "$TEMP\MicTune-task.xml" w
  FileWriteWord $0 "65279"
  FileWriteUTF16LE $0 '<?xml version="1.0" encoding="UTF-16"?>$\r$\n<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">$\r$\n'
  FileWriteUTF16LE $0 '<RegistrationInfo><Description>Starts SoundSetup hidden in the tray when you sign in, so the mute hotkey works right away.</Description></RegistrationInfo>$\r$\n'
  FileWriteUTF16LE $0 '<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>$R2\$R3</UserId></LogonTrigger></Triggers>$\r$\n'
  FileWriteUTF16LE $0 '<Principals><Principal id="Author"><UserId>$R2\$R3</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>$\r$\n'
  FileWriteUTF16LE $0 '<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>false</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Hidden>true</Hidden><Priority>4</Priority></Settings>$\r$\n'
  FileWriteUTF16LE $0 '<Actions Context="Author"><Exec><Command>$INSTDIR\${EXE}</Command><Arguments>--tray --autostart</Arguments><WorkingDirectory>$INSTDIR</WorkingDirectory></Exec></Actions>$\r$\n</Task>$\r$\n'
  FileClose $0
  nsExec::ExecToLog 'schtasks /Create /TN "${TASKNAME}" /XML "$TEMP\MicTune-task.xml" /F'
  Pop $0
  Delete "$TEMP\MicTune-task.xml"
  task_done:
FunctionEnd

!macro RSE un
Function ${un}RemoveStartupEntries
  ; 1.7.2.0: Setup and updates keep SoundSetup's own optional start-with-Windows entry (the app writes and repairs it). Only the old
  ; Mono Mic entry is removed at install. The uninstaller removes SoundSetup's entry too, for this account and every loaded account.
  DeleteRegValue HKCU "${RUNKEY}" "MonoMic"
  DeleteRegValue HKCU "${APPROVEDKEY}" "MonoMic"
  !if "${un}" == "un."
    DeleteRegValue HKCU "${RUNKEY}" "SoundSetup"
    DeleteRegValue HKCU "${APPROVEDKEY}" "SoundSetup"
    DeleteRegValue HKCU "${RUNKEY}" "${RENAMEDFROM}"
    DeleteRegValue HKCU "${APPROVEDKEY}" "${RENAMEDFROM}"
  !endif
  StrCpy $R0 0
  ${un}rse_loop:
    EnumRegKey $R1 HKU "" $R0
    StrCmp $R1 "" ${un}rse_done
    DeleteRegValue HKU "$R1\${RUNKEY}" "MonoMic"
    !if "${un}" == "un."
      DeleteRegValue HKU "$R1\${RUNKEY}" "SoundSetup"
      DeleteRegValue HKU "$R1\${APPROVEDKEY}" "SoundSetup"
      DeleteRegValue HKU "$R1\${RUNKEY}" "${RENAMEDFROM}"
      DeleteRegValue HKU "$R1\${APPROVEDKEY}" "${RENAMEDFROM}"
    !endif
    IntOp $R0 $R0 + 1
    Goto ${un}rse_loop
  ${un}rse_done:
FunctionEnd
!macroend
!insertmacro RSE ""

Function .onInstSuccess
  ${If} $Relaunch == "1"
    ; Through Explorer, so SoundSetup opens as you, not as administrator. It comes back in the tray or with its window, as it was.
    Exec '"$WINDIR\explorer.exe" "$INSTDIR\${EXE}"'
  ${EndIf}
  Call RemoveStartupEntries
  ${IfNot} ${SectionIsSelected} ${SecDesktop}
    !insertmacro ClearDesktopShortcut
    SetShellVarContext all
  ${EndIf}
FunctionEnd


!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "SoundSetup itself, its own microphone filter file, and the Read me first file."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Puts a SoundSetup shortcut on the desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function un.onInit
  SetRegView 64
FunctionEnd

!insertmacro RSE "un."

Section "Uninstall"
  SetShellVarContext all
  ; 1.7.3.11: both names, and the VST host, so nothing keeps the files open during the uninstall either.
  nsExec::ExecToLog 'taskkill /IM ${EXE} /F'
  Pop $0
  nsExec::ExecToLog 'taskkill /IM ${RENAMEDFROM}.exe /F'
  Pop $0
  ; 1.7.3.41: every nsExec result is popped once. One of these had no Pop and the next one was popped twice, so the
  ; stack went out of step for the rest of the uninstall.
  nsExec::ExecToLog 'taskkill /IM MicTuneVstHost.exe /F'
  Pop $0
  nsExec::ExecToLog 'taskkill /IM MicTuneVstHost32.exe /F'
  Pop $0
  Sleep 800
  ; SoundSetup's own filter first: restore the microphone from its backup. Does nothing when it was never installed.
  nsExec::ExecToLog '"$INSTDIR\${EXE}" --ownapo-remove "$TEMP\MicTune-ownapo-remove.txt"'
  Pop $0
  Delete "$TEMP\MicTune-ownapo-remove.txt"
  ; 1.7.3.59: the helper's own exit code decides, not the install marker. The marker is exactly what can be missing
  ; while the filter is still attached, so reading it here used to treat "still attached" as success and then delete
  ; the DLL the filter is loading (review findings 1 and 2b). 0 = verified gone, 2 = still attached, 3 = removed but
  ; the audio service did not start, 4 = removed but a microphone's original settings could not be put back.
  StrCmp $0 "0" ownapo_clear
  StrCmp $0 "3" ownapo_audio_down
  StrCmp $0 "4" ownapo_partial
    MessageBox MB_OK|MB_ICONEXCLAMATION "SoundSetup could not take its own microphone filter off your microphone, so nothing else was removed. The MicTuneAPO.dll file and the recovery folder were kept.$\r$\n$\r$\nRun recovery\recovery.bat in the SoundSetup folder as administrator." /SD IDOK
    Goto ownapo_done
  ownapo_audio_down:
    MessageBox MB_OK|MB_ICONEXCLAMATION "The filter was taken off your microphone, but the Windows audio service did not start, so there is no sound until it does. Restart the computer." /SD IDOK
    Goto ownapo_clear
  ownapo_partial:
    MessageBox MB_OK|MB_ICONEXCLAMATION "The filter was taken off your microphone, but the microphone's original settings could not be put back, because no backup of them existed. Windows' own settings apply to it now. If the sound is wrong, run recovery\recovery.bat as administrator." /SD IDOK
    Goto ownapo_clear
  ownapo_clear:
  ; 1.7.3.59: the settings key is deleted only on this path, which is only reached when the filter is off the microphone.
  DeleteRegKey HKLM "SOFTWARE\JCFriesStudio\MicTune"
  Delete /REBOOTOK "$INSTDIR\MicTuneAPO.dll"
  Delete /REBOOTOK "$INSTDIR\MicTuneAPO.dll.new"
  Delete /REBOOTOK "$INSTDIR\MicTuneVstHost.exe.new"
  Delete /REBOOTOK "$INSTDIR\MicTuneVstHost32.exe"
  Delete /REBOOTOK "$INSTDIR\MicTuneVstHost32.exe.new"
  Delete /REBOOTOK "$INSTDIR\MicTuneTestVst.dll.new"
  RMDir /r "$INSTDIR\recovery"
  ; 1.7.0: the VST host, the imported plugin copies and the VST report files
  Delete /REBOOTOK "$INSTDIR\MicTuneVstHost.exe"
  Delete "$INSTDIR\MicTuneTestVst.dll"
  Delete "$INSTDIR\use-1.6.2-filter.bat"
  Delete "$INSTDIR\fallback\MicTuneAPO-1.6.2.dll"
  RMDir "$INSTDIR\fallback"
  RMDir /r "$APPDATA\SoundSetup\plugins"
  ; 1.7.3.31: the logs the app and the filter write for troubleshooting are ours; nothing else uses them.
  ; 1.7.3.59 (review pass 4): these said $COMMONAPPDATA, which this NSIS (3.06.1) does not define - it warned "unknown
  ; variable/constant" on every line and the deletes never happened, so the ProgramData logs survived an uninstall. It has
  ; no $COMMONPROGRAMDATA either (both tried, both warned). un.onInit sets SetShellVarContext all, so $APPDATA here is
  ; C:\ProgramData, the same folder the app writes these logs into.
  Delete "$APPDATA\SoundSetup\app-health.log"
  RMDir "$APPDATA\SoundSetup"
  ; 1.7.3.41: the filter's log, the VST host's report and crash files and the plugin copies all live in
  ; %ProgramData%\MicTune (Vst.cs: DataDir), not in %APPDATA%\SoundSetup, so the old deletes removed nothing and the
  ; copied plugins were left behind. The whole folder is SoundSetup's own, so it goes, contents and all.
  Delete "$APPDATA\MicTune\apo-load.log"
  Delete "$APPDATA\MicTune\vst-info.txt"
  Delete "$APPDATA\MicTune\vst-info.tmp"
  Delete "$APPDATA\MicTune\vst-crash.txt"
  Delete "$APPDATA\MicTune\vst-info-1.txt"
  Delete "$APPDATA\MicTune\vst-info-2.txt"
  Delete "$APPDATA\MicTune\vst-info-3.txt"
  Delete "$APPDATA\MicTune\vst-info-4.txt"
  Delete "$APPDATA\MicTune\vst-crash-1.txt"
  Delete "$APPDATA\MicTune\vst-crash-2.txt"
  Delete "$APPDATA\MicTune\vst-crash-3.txt"
  Delete "$APPDATA\MicTune\vst-crash-4.txt"
  RMDir /r "$APPDATA\MicTune"
  ; leftovers from before 1.7.3.41, which looked for these in the roaming folder
  Delete "$APPDATA\SoundSetup\vst-info.txt"
  Delete "$APPDATA\SoundSetup\vst-info.tmp"
  Delete "$APPDATA\SoundSetup\vst-crash.txt"
  ownapo_done:
  ; Only when an older SoundSetup left lines in Equalizer APO's config: take them out (cleanup only; Equalizer APO itself is not touched).
  ReadRegStr $1 HKLM "SOFTWARE\JCFriesStudio\MicTune" "DeviceGuid"
  StrCmp $1 "" keep_apo
    MessageBox MB_YESNO|MB_ICONQUESTION "An older SoundSetup added lines to Equalizer APO's settings. Remove them now, so your microphone goes back to normal stereo?$\r$\n$\r$\nChoose Yes unless you plan to install SoundSetup again soon." /SD IDYES IDNO keep_apo
    nsExec::ExecToLog '"$INSTDIR\${EXE}" --apo-remove "$TEMP\MicTune-remove.txt"'
    Pop $0
    Delete "$TEMP\MicTune-remove.txt"
  keep_apo:
  ; 1.7.3.59 (review item N6): with the audio service down, do not put the app back into the tray where nothing can be
  ; read or heard. The marker makes the next start show its window and say what happened.
  ; 1.7.3.41: the filter's own settings key was left behind by every earlier uninstall. It is ours: the app writes it,
  ; the filter reads it, and nothing else uses it. Your settings in %APPDATA%\SoundSetup are still kept (see below).
  ; 1.7.3.59: it is deleted in the ownapo_clear branch above, only when the filter really came off the microphone.
  ; Deleting it here unconditionally was how a failed removal lost the install marker (review finding 2b).
  Call un.RemoveStartupEntries
  nsExec::ExecToLog 'schtasks /Delete /TN "${TASKNAME}" /F'
  Pop $0
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\MicTuneDynamics.dll"
  Delete "$INSTDIR\MicTuneAPO.dll.new"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\LICENSES.txt"
  Delete "$INSTDIR\NOTICE.txt"
  Delete "$INSTDIR\COPYING.txt"
  Delete "$INSTDIR\diagnose.bat"
  Delete "$INSTDIR\diagnose.ps1"
  Delete "$INSTDIR\nvdaControllerClient.dll"
  Delete "$INSTDIR\NVDA-CONTROLLER-CLIENT-LICENSE.txt"
  Delete "$INSTDIR\startup.txt"
  Delete "$INSTDIR\Uninstall SoundSetup.exe"
  RMDir "$INSTDIR"
  !insertmacro ClearStartMenu
  !insertmacro ClearDesktopShortcut
  DeleteRegKey HKLM "${UNINSTKEY}"
  ; Your settings in %APPDATA%\SoundSetup are kept, in case you install SoundSetup again.
SectionEnd
