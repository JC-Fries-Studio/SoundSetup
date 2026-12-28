# SoundSetup diagnose (1.7.3.25, EXPERIMENTAL, untested on real Windows when written). READ ONLY: it changes nothing.
# It writes one text file on your Desktop that shows how the SoundSetup microphone filter is installed and whether Windows used it.
$ErrorActionPreference = 'Continue'
$clsid = '{A3F1C2E4-7B5D-4A96-8E2C-1D0F9B8A7C65}'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$desk = [Environment]::GetFolderPath('Desktop')
if (-not $desk -or -not (Test-Path $desk)) { $desk = $env:USERPROFILE }
$out = Join-Path $desk 'SoundSetup-diagnose.txt'
$script:lines = New-Object System.Collections.Generic.List[string]
function Say([string]$t) { $script:lines.Add($t) }
function Sec([string]$t) { Say ''; Say ('==== ' + $t + ' ====') }
function Try-Do([string]$name, [scriptblock]$b) {
    try { & $b } catch { Say ('(could not read ' + $name + ': ' + $_.Exception.Message + ')') }
}
function Unsigned32($v) {
    if ($v -eq $null) { return [long]0 }
    if ($v -lt 0) { return ([long]$v + 4294967296) }
    return [long]$v
}
function Inv {
    return [System.Globalization.CultureInfo]::InvariantCulture
}
function N0([long]$n) {
    return $n.ToString('N0', (Inv))
}
function MsText([long]$us) {
    if ($us -ge 4294967295) { return '20 ms or more' }
    # 1.7.3.47: tenths of a millisecond in whole numbers, rounded half up, so this and the window print the same text.
    # Math.Round here rounds to even (1.25 ms printed 1.2 here and 1.3 in the window) and the culture could change the
    # decimal separator, so both sides now do the same integer arithmetic and print a point.
    $tenths = [long][math]::Floor(($us + 50) / 100)
    return (([string][math]::Floor($tenths / 10)) + '.' + ([string]($tenths % 10)) + ' ms')
}
function MissText([long]$n, [long]$late, [long]$busy) {
    if ($n -le 0) { return '' }
    if (($late + $busy) -ne $n) { return (', ' + (N0 $n) + ' blocks missed') }
    if ($busy -le 0) { return (', ' + (N0 $n) + ' blocks missed, all of them overran the deadline') }
    if ($late -le 0) { return (', ' + (N0 $n) + ' blocks missed, all of them because the plugin was still working on the previous block') }
    return (', ' + (N0 $n) + ' blocks missed, ' + (N0 $late) + ' overran the deadline and ' + (N0 $busy) + ' were still working on the previous block')
}
function Ms1([long]$tenths) {
    return (([string][math]::Floor($tenths / 10)) + '.' + ([string]($tenths % 10)) + ' ms')
}
# 1.7.3.48: the wait budget in force and how the filter shares it out. The same sentences the VST window shows, built here
# from the same numbers; the wording is kept short because it is spoken in the window, and the full explanation is in the
# README. The clamp is the filter's own (apo/mm_vst_chain.h mmchain_wait_ms): every value above five is five, including a
# DWORD that would read as a negative number, and only a zero or a missing value is automatic.
function WaitFromRaw($v) {
    if ($v -eq $null) { return 0 }
    $u = [long]$v
    if ($u -lt 0) { $u = $u + 4294967296 }
    if ($u -eq 0 -or $u -eq 4294967295) { return 0 }
    if ($u -gt 5) { return 5 }
    return [int]$u
}
function SplitText([long]$all, [int]$running) {
    if ($running -le 0) { return '' }
    if ($running -eq 1) { return (' One plugin gets the whole ' + (Ms1 $all) + '.') }
    if ($running -eq 2) { $n = 'Two' } elseif ($running -eq 3) { $n = 'Three' } elseif ($running -eq 4) { $n = 'Four' } else { $n = [string]$running }
    return (' ' + $n + ' plugins share it, ' + (Ms1 ([long][math]::Floor($all / $running))) + ' each; the last can have up to ' + (Ms1 $all) + '.')
}
function WaitSentence([int]$set, [int]$inUse, [int]$running, [int]$inUseSet) {
    if ($inUseSet -lt 0) {
        if ($set -eq 0) { return 'Wait budget: automatic, a third of a block up to 3 ms. The filter has not reported the value it is using yet.' }
        return ('Wait budget: ' + $set + ' ms, set by you. The filter has not reported the value it is using yet.')
    }
    if ($running -le 0) {
        if ($set -eq 0) { return 'Wait budget: automatic. No plugin is running.' }
        return ('Wait budget: ' + $set + ' ms, set by you. No plugin is running.')
    }
    if ($inUseSet -ne $set) {
        if ($set -eq 0) { return ('Wait budget: automatic. Not picked up yet; still using ' + (Ms1 ([long]$inUse * 10)) + '.') }
        return ('Wait budget: ' + $set + ' ms. Not picked up yet; still using ' + (Ms1 ([long]$inUse * 10)) + '.')
    }
    if ($set -eq 0) { $head = ('Wait budget: automatic, ' + (Ms1 ([long]$inUse * 10)) + ' now.') }
    elseif ($inUse -eq $set) { $head = ('Wait budget: ' + $set + ' ms, in use.') }
    else { $head = ('Wait budget: ' + $set + ' ms set, using ' + (Ms1 ([long]$inUse * 10)) + ': half a block, with a 1 ms minimum.') }
    return ($head + (SplitText ([long]$inUse * 10) $running))
}
function RegVals([string]$path) {
    if (-not (Test-Path $path)) { Say ('MISSING: ' + $path); return }
    Say ('KEY: ' + $path)
    $k = Get-Item $path
    foreach ($n in $k.GetValueNames()) {
        $v = $k.GetValue($n); $kind = $k.GetValueKind($n)
        if ($v -is [array]) { $v = ($v -join ' ; ') }
        if ($kind -eq 'DWord') { $v = ('{0} (0x{1:X})' -f $v, [int]$v) }
        $nm = $n; if ($nm -eq '') { $nm = '(Default)' }
        Say ('   ' + $nm + ' [' + $kind + '] = ' + $v)
    }
}

Say ('SoundSetup diagnose report (read only). Made: ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
Say ('Run from folder: ' + $here)
$inPF = ($here -like "$env:ProgramFiles*") -or ($here -like "${env:ProgramFiles(x86)}*")

Sec 'Windows'
Try-Do 'Windows' {
    $os = Get-CimInstance Win32_OperatingSystem
    Say ($os.Caption + ' build ' + $os.BuildNumber + ' ' + $os.OSArchitecture + ', last start ' + $os.LastBootUpTime)
    $hv = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' -ErrorAction SilentlyContinue
    if ($hv) { Say ('Memory integrity (Core isolation) Enabled = ' + $hv.Enabled + '  (1 means on; Windows may then refuse unsigned drivers and some audio code)') } else { Say 'Memory integrity setting: not found' }
    Say ('PowerShell is 64-bit: ' + [Environment]::Is64BitProcess)
}

Sec 'Install state (SoundSetup settings key)'
$mt = 'HKLM:\SOFTWARE\JCFriesStudio\MicTune'
Try-Do 'SoundSetup key' { RegVals $mt }
$ep = $null
Try-Do 'endpoint' { $script:ep = (Get-ItemProperty $mt -ErrorAction SilentlyContinue).OwnApoEndpoint }
if ($ep) { $epB = '{' + $ep.Trim('{','}') + '}'; Say ('The filter was installed on microphone endpoint: ' + $epB) } else { $epB = $null; Say 'NO install marker (OwnApoEndpoint): the SoundSetup filter is NOT installed right now.' }

Sec 'Filter build and any staged update (1.7.3.59)'
Try-Do 'staged filter' {
    # 1.7.3.59 (review item R11): the next-start rename is the fallback for the filter swap, so a staged .new that is
    # still sitting there is the sign that the swap did not happen. It is also the answer to "is the new filter in place".
    $new = Join-Path $here 'MicTuneAPO.dll.new'
    if (Test-Path $new) {
        $st = Get-Item $new
        Say ('A newer filter is staged beside the old one (' + $new + ', ' + $st.Length + ' bytes, ' + $st.LastWriteTime + '). Windows puts it in place at the next restart. Until then the old filter is what runs.')
    } else { Say 'No staged filter is waiting: the installed filter is the one that ran.' }
    $dll = Join-Path $here 'MicTuneAPO.dll'
    if (Test-Path $dll) { $d = Get-Item $dll; Say ('Filter file on disk: ' + $dll + ', ' + $d.Length + ' bytes, written ' + $d.LastWriteTime) } else { Say ('The filter file is NOT beside diagnose.ps1 (' + $dll + '), so this copy of diagnose is looking at the wrong folder.') }
}

Sec 'Settings the filter reads (OwnApo) and what it wrote back (Live...)'
Try-Do 'OwnApo' { RegVals ($mt + '\OwnApo') }
Try-Do 'mono hint' {
    $oa = Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue
    if ($oa -and $oa.MonoOn -eq 1) {
        $wl = $oa.MonoWeightLeftX1000; $wr = $oa.MonoWeightRightX1000
        if ($oa.LiveMono -eq 2) {
            # 1.7.3.56: say what HIS weights do, worked out from the weights. The filter makes each sample
            # wl*left + wr*right (apo/mm_apo_glue.h:61), so 1000/0 copies the LEFT channel and 0/1000 copies the RIGHT.
            # The old line printed "1000/0 copies the left channel" after printing his own weights, which read as if it
            # described them.
            $what = 'a mix of both channels at those weights'
            if ($wl -ge 990 -and [math]::Abs($wr) -lt 10) { $what = 'the LEFT channel alone, copied to both sides' }
            elseif ([math]::Abs($wl) -lt 10 -and $wr -ge 990) { $what = 'the RIGHT channel alone, copied to both sides' }
            elseif ($wl -ge 490 -and $wl -le 510 -and $wr -ge 490 -and $wr -le 510) { $what = 'both channels averaged' }
            elseif ($wl -ge 490 -and $wl -le 510 -and $wr -le -490 -and $wr -ge -510) { $what = 'the two channels mixed with the right inverted' }
            Say ("MONO: active on a stream with 2 or more channels. Weights left " + $wl + ", right " + $wr + " (x1000): each sample is (" + $wl + "/1000 x left) + (" + $wr + "/1000 x right), so this takes " + $what + ".")
        }
        elseif ($oa.LiveMono -eq 1) { Say ("MONO: ON, but the open stream has ONE channel (LiveLockChannels " + $oa.LiveLockChannels + "). Nothing to mix: a one-channel stream is mono already. If sound still comes from one side only, the stereo split happens in the app or on another microphone, not in this filter.") }
        else { Say 'MONO: ON, but the filter has not seen a stream since this was read (no LiveMono). Open the app that uses the microphone, speak, and run diagnose again.' }
    }
}

Sec 'Stages the filter is running (1.7.3.29)'
Try-Do 'stage mask' {
    $oa = Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue
    if (-not $oa) { Say 'No OwnApo key yet: the filter has not read any settings on this computer.' }
    else {
        $st = $oa.Stages
        if ($null -eq $st) { Say 'There is no Stages value in the filter settings, so the filter runs every stage: mono, voice clean-up, and the equalizer with the S-boost and compressor.' }
        elseif (($st -band 7) -eq 7) { Say ('Stages ' + $st + ': mono, voice clean-up and the equalizer with the S-boost and compressor are all allowed. This is what SoundSetup writes.') }
        else {
            $off = ''
            if (($st -band 1) -eq 0) { $off = $off + 'MONO is switched off. ' }
            if (($st -band 2) -eq 0) { $off = $off + 'The voice clean-up is switched off. ' }
            if (($st -band 4) -eq 0) { $off = $off + 'The equalizer, S-boost and compressor are switched off. ' }
            Say ('MISMATCH: Stages ' + $st + ' switches part of the filter off, while the window shows everything on. ' + $off + 'SoundSetup writes Stages 7 with every change, so a wrong value here means the filter is reading a different key, or something else wrote to this one.')
        }
    }
}

Sec 'Mains hum removal (1.7.3.25)'
Try-Do 'hum canceler' {
    $oa = Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue
    if (-not $oa) { Say 'No OwnApo key yet: the filter has not read any settings on this computer.' }
    elseif ($oa.HumOn -ne 1) { Say ('Hum removal is OFF in SoundSetup (HumOn ' + $oa.HumOn + '), so there is nothing for the filter to do. Choose On, 60 Hz in the main window if the hum is there.') }
    else {
        Say ('SoundSetup has hum removal ON at ' + $oa.HumBase + ' Hz, and wrote it to the filter settings key.')
        if ($null -eq $oa.LiveHumOn) { Say 'The filter has not run since then (no LiveHumOn). Open the app that uses the microphone, speak for a few seconds, and run diagnose again.' }
        elseif ($oa.LiveHumOn -ne 1) { Say ('MISMATCH: the filter read hum removal as OFF (LiveHumOn ' + $oa.LiveHumOn + ') while SoundSetup has it on. The setting did not reach the key this filter reads.') }
        else {
            $hcSt = $oa.LiveHumCancelState
            $hcAtt = 0; $hcF = 0
            if ($null -ne $oa.LiveHumCancelAttenDbX10) { $hcAtt = [math]::Round($oa.LiveHumCancelAttenDbX10 / 10.0, 1) }
            if ($null -ne $oa.LiveHumCancelF0X100) { $hcF = [math]::Round($oa.LiveHumCancelF0X100 / 100.0, 2) }
            $hcN = $oa.LiveHumCancelHarmonics
            $hcWord = 'unknown state'
            if ($hcSt -eq 2) { $hcWord = 'locked on' } elseif ($hcSt -eq 1) { $hcWord = 'running, not locked on yet' } elseif ($hcSt -eq 0) { $hcWord = 'nothing heard yet' }
            Say ('The canceler reports LiveHumCancelState ' + $hcSt + ' (' + $hcWord + ') with ' + $hcAtt + ' dB taken out, on ' + $hcN + ' harmonics of ' + $hcF + ' Hz.')
            if ($hcSt -eq 2) { Say ('The canceler is LOCKED ON: about ' + $hcAtt + ' dB of hum taken out, on ' + $hcN + ' harmonics of ' + $hcF + ' Hz. If the hum is still audible, it is coming from somewhere this filter does not process, or it is not locked to the mains.') }
            elseif ($hcSt -eq 1) { Say ('The canceler is running but has NOT locked on yet: about ' + $hcAtt + ' dB taken out so far, ' + $hcN + ' harmonics of ' + $hcF + ' Hz. Speak for a few seconds and run diagnose again; if it stays near 0 dB, no sound is reaching this filter. A reading of 0 dB is normal and not a fault: the meter needs about a third of a second of hum before it can show anything, so it reads 0 right after the stream starts, right after a settings change, and whenever the microphone is silent at that moment. Run diagnose again while the microphone is in use and the hum can be heard.') }
            else { Say 'The canceler is ON in the filter but has not processed any sound yet (LiveHumCancelState 0). Open the app that uses the microphone, speak for a few seconds, and run diagnose again.' }
            if ($null -ne $oa.LiveHumCancelHarmonics -and $oa.LiveHumCancelHarmonics -eq 0) { Say 'It is set to 0 harmonics, which should not happen: the filter is off inside even though the setting says on.' }
        }
    }
}

Sec 'Installed microphones and the active one (1.5.8)'
Try-Do 'installed set' {
    $eps = (Get-ItemProperty $mt -ErrorAction SilentlyContinue).OwnApoEndpoint
    if ($eps) { Say ('The filter is installed on these microphone endpoints (comma separated): ' + $eps) }
    $act = (Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue).ActiveEndpoint
    if ($act) { Say ('The ACTIVE microphone is: ' + $act + ' (only this one is processed; the others pass sound through unchanged)') } else { Say 'No ActiveEndpoint value: every installed microphone is processed (1.5.7 behavior).' }
    # 1.7.3.56: the filter prefers OwnApo\Devices\<its own endpoint guid> over the global key when that key exists
    # (apo/MicTuneAPO.cpp LoadSnap), so the profile it reads has to be in this report in full, not only by name. The
    # filter also logs the key it read as "settings key read: ..." so the two can be compared.
    $dev = Get-Item ($mt + '\OwnApo\Devices') -ErrorAction SilentlyContinue
    if ($dev) {
        foreach ($sub in Get-ChildItem ($mt + '\OwnApo\Devices')) {
            $isActive = $false
            if ($act) { $isActive = $act -like ('*' + $sub.PSChildName + '*') }
            if ($isActive) { Say ('Per-microphone settings profile: ' + $sub.PSChildName + '  <-- the ACTIVE microphone: its filter reads THIS key instead of the global one above, in full:') }
            else { Say ('Per-microphone settings profile: ' + $sub.PSChildName + '  (not the active microphone: its filter passes sound through, so this key changes nothing right now)') }
            RegVals ($mt + '\OwnApo\Devices\' + $sub.PSChildName)
        }
        if (-not $act) { Say 'There is no ActiveEndpoint value, so every installed microphone is processed and each one reads its own profile key above; one with no key of its own reads the global key.' }
    } else { Say 'No per-microphone settings profiles yet (they are written when a microphone is chosen and a setting changes).' }
}
Sec 'Microphones on this computer (the filter is on the one marked)'
$cap = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture'
Try-Do 'microphones' {
    foreach ($d in Get-ChildItem $cap -ErrorAction SilentlyContinue) {
        $st = (Get-ItemProperty $d.PSPath -ErrorAction SilentlyContinue).DeviceState
        $pr = Get-ItemProperty ($d.PSPath + '\Properties') -ErrorAction SilentlyContinue
        $name = $pr.'{a45c254e-df1c-4efd-8020-67d146a850e0},2'; $name2 = $pr.'{b3f8fa53-0004-438e-9003-51a46e139bfc},6'
        $fx = Get-ItemProperty ($d.PSPath + '\FxProperties') -ErrorAction SilentlyContinue
        $mine = $false; $eapo = $false
        if ($fx) { foreach ($p in $fx.PSObject.Properties) { if ($p.Value -is [string]) { if ($p.Value -like "*$clsid*") { $mine = $true }; if ($p.Value -like '*EACD2258-FCAC-4FF4-B36D-419E924A6D79*' -or $p.Value -like '*EC1CC9CE-FAED-4822-828A-82A81A6F018F*') { $eapo = $true } } } }
        $stText = switch ($st) { 1 { 'ACTIVE' } 2 { 'disabled' } 4 { 'not present' } 8 { 'unplugged' } default { 'state ' + $st } }
        $mark = ''; if ($mine) { $mark += '   <== SoundSetup filter is attached here' }; if ($eapo) { $mark += '   (Equalizer APO is attached here)' }
        Say ($d.PSChildName + '  ' + $stText + '  ' + $name + ' / ' + $name2 + $mark)
    }
}
if ($epB) { Say ''; Say ('The install used this endpoint: ' + $epB + '. Compare it with the ACTIVE microphone you speak into: if the marked line is not that microphone, the filter is on the wrong one.') }

Sec 'Filter properties on that microphone (FxProperties)'
if ($epB) { Try-Do 'FxProperties' { RegVals ($cap + '\' + $epB + '\FxProperties') } } else { Say '(no install marker)' }

Sec 'Filter health per microphone (1.6.2): is it still attached, is Windows bypassing it'
Try-Do 'health' {
    $b = Get-Date; $os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
    if ($os) { Say ('Computer last started: ' + $os.LastBootUpTime + '   (now ' + $b.ToString('yyyy-MM-dd HH:mm:ss') + ')') }
    $eps = (Get-ItemProperty $mt -ErrorAction SilentlyContinue).OwnApoEndpoint
    if (-not $eps) { Say 'No install marker: nothing to check.' } else {
        foreach ($g in ($eps -split ',')) {
            $gb = '{' + $g.Trim('{','}') + '}'; $p = $cap + '\' + $gb
            $st = (Get-ItemProperty $p -ErrorAction SilentlyContinue).DeviceState
            $fx = Get-ItemProperty ($p + '\FxProperties') -ErrorAction SilentlyContinue
            $slot = $null; if ($fx) { $slot = $fx.'{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5' }
            $dis = $null; if ($fx) { $dis = $fx.'{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5' }
            $att = 'NO (the SFX slot is ' + $(if ($slot) { $slot } else { 'empty or the FxProperties key is gone' }) + ')'
            if ($slot -and $slot -like "*$clsid*") { $att = 'yes' }
            $enh = 'not set (enhancements allowed)'; if ($dis -and $dis -ne 0) { $enh = 'SET = Windows Audio enhancements are OFF for this microphone, so Windows skips the filter' }
            Say ($gb + '  device state ' + $st + '   filter attached: ' + $att + '   disable-enhancements: ' + $enh)
            if ($fx) { Say ('   FxProperties values on this microphone: ' + (($fx.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { $_.Name }) -join ' | ')) }
        }
    }
    $a = Get-Process audiodg -ErrorAction SilentlyContinue
    if ($a) { Say ('audiodg.exe started: ' + $a.StartTime + '. The filter is loaded into audiodg only while an app has the microphone open; before that there is nothing to see, and that is normal.') }
    $t = & tasklist /m MicTuneAPO.dll 2>&1; Say 'Is MicTuneAPO.dll loaded in a process right now (tasklist /m):'; $t | ForEach-Object { Say ('   ' + $_) }
    # 1.7.3.31: the app writes its health log in its own folder now, not in the old MicTune one.
    $hl = 'C:\ProgramData\SoundSetup\app-health.log'
    if (Test-Path $hl) { Say ('Last 40 lines of the SoundSetup app health log (' + $hl + '), written each time SoundSetup starts:'); Get-Content $hl -Tail 40 | ForEach-Object { Say ('   ' + $_) } } else { Say 'No app health log yet (SoundSetup 1.6.2 writes it at start).' }
    Say 'Sound drivers (name, version, date): a driver update after which the filter vanished points at the driver rewriting its settings.'
    Get-CimInstance Win32_PnPSignedDriver -ErrorAction SilentlyContinue | Where-Object { $_.DeviceClass -eq 'MEDIA' } | ForEach-Object { Say ('   ' + $_.DeviceName + ' | ' + $_.DriverVersion + ' | ' + $_.DriverDate + ' | ' + $_.Manufacturer) }
    Say 'Recent driver installs in Windows Update / setup (last 10 that mention audio or sound):'
    $wu = Get-WinEvent -FilterHashtable @{LogName='System'; ProviderName='Microsoft-Windows-WindowsUpdateClient'} -MaxEvents 80 -ErrorAction SilentlyContinue | Where-Object { $_.Message -match 'audio|sound|Realtek' } | Select-Object -First 10
    foreach ($e in $wu) { $m = ($e.Message -replace '\s+', ' '); if ($m.Length -gt 200) { $m = $m.Substring(0, 200) }; Say ('   ' + $e.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss') + ' ' + $m) }
}

Sec 'Neural noise removal (1.7.3.50)'
Try-Do 'neural suppressor' {
    $oa = Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue
    if (-not $oa) { Say 'No OwnApo key yet: the filter has not read any settings on this computer.' }
    else {
        $nn = $oa.NeuralNoise
        $nd = $oa.NoiseDbX10
        if ($nn -ne 1) {
            $ndb = 'not set'
            if ($null -ne $nd) { $ndb = ([math]::Round([double]([int]$nd) / 10.0, 1)).ToString() + ' dB' }
            Say ('Neural noise removal is OFF (NeuralNoise ' + $nn + '). The voice clean-up uses its dB noise reduction instead: NoiseDbX10 ' + $nd + ', that is ' + $ndb + '.')
        }
        else {
            Say ('Neural noise removal is ON (NeuralNoise 1): the filter runs RNNoise, the model built into MicTuneAPO.dll, instead of the dB noise reduction, so NoiseDbX10 (' + $nd + ') is not used.')
            # 1.7.3.50: what the FILTER ran, not what the app meant. 1.7.3.49 left the spectral reducer at the preset's
            # 4, 6 or 12 dB underneath the neural stage, and this line is how that shows.
            if ($null -ne $oa.LiveNeuralNoiseDbX10) {
                $ln = [math]::Round([double]([int]$oa.LiveNeuralNoiseDbX10) / 10.0, 1)
                if ($ln -gt 0.0) { Say ('MISMATCH: the filter ran the spectral reducer at ' + $ln + ' dB underneath the neural stage, which is the 1.7.3.49 fault: two suppressors on the same sound. The 1.7.3.50 filter takes it to zero.') }
                else { Say ('The filter confirms it: the spectral reducer was at ' + $ln + ' dB, so the neural stage was the only suppressor running.') }
            }
            else { Say 'The filter has not recorded what it ran yet (no LiveNeuralNoiseDbX10), so it may not have run since the update. Open the app that uses the microphone and run diagnose again.' }
            Say 'Its delay is one model frame: 480 samples at 48 kHz (10 ms) when the stream arrives in 480-sample blocks, which is what a 10 ms period at 48 kHz gives, and 960 samples (20 ms) with any other block size. At another sample rate the same figure is scaled to that rate, plus the resampler.'
            if ($null -ne $oa.Stages -and ($oa.Stages -band 2) -eq 0) { Say 'MISMATCH: Stages switches the voice clean-up off, and the neural stage belongs to the voice clean-up, so nothing is being removed even though it is ticked.' }
            if ($null -ne $oa.LiveNeural) {
                if ($oa.LiveNeural -eq 1) {
                    $rs = ''
                    if ($oa.LiveNeuralResampled -eq 1) { $rs = ', with the resampler (the stream was not 48 kHz)' }
                    Say ('The filter ran the stage on its last stream and added ' + $oa.LiveNeuralDelay + ' samples of delay' + $rs + '.')
                }
                else { Say 'The filter has run since this was ticked and did NOT run the stage (LiveNeural 0): the setting had not reached it yet, or the voice clean-up is switched off.' }
            }
            # 1.7.3.50: the three facts he asked for, in one line, from the filter's own report rather than from the app's intent.
            $st = 'not recorded yet'
            if ($null -ne $oa.LiveNeural) { if ($oa.LiveNeural -eq 1) { $st = 'on' } else { $st = 'off' } }
            $db = 'not recorded yet'
            if ($null -ne $oa.LiveNeuralNoiseDbX10) { $db = ([math]::Round([double]([int]$oa.LiveNeuralNoiseDbX10) / 10.0, 1)).ToString() + ' dB' }
            $dl = 'not recorded yet'
            if ($null -ne $oa.LiveNeuralDelay) { $dl = [string]$oa.LiveNeuralDelay + ' samples' }
            Say ('What the filter is actually running: neural stage ' + $st + '; the spectral reducer at ' + $db + '; delay in force ' + $dl + '.')
            # 1.7.3.56: three facts that used to be one field, published every two seconds while the stream is open.
            if ($null -ne $oa.LiveLoadedOn -or $null -ne $oa.LiveNeuralRunning) {
                $told = 'not recorded'; $doing = 'not recorded'; $loadedOn = 'not recorded'
                if ($null -ne $oa.LiveNeural) { if ($oa.LiveNeural -eq 1) { $told = 'on' } else { $told = 'off' } }
                if ($null -ne $oa.LiveNeuralRunning) { if ($oa.LiveNeuralRunning -eq 1) { $doing = 'RUNNING on the sound now' } else { $doing = 'not running' } }
                if ($null -ne $oa.LiveLoadedOn) { if ($oa.LiveLoadedOn -eq 1) { $loadedOn = 'on' } else { $loadedOn = 'off' } }
                Say ('Told / running / loaded: the filter was last TOLD the neural stage is ' + $told + '; the stage is ' + $doing + '; the voice clean-up it loaded is ' + $loadedOn + '. These are read every two seconds while the microphone is open, so they describe the stream you have open now, not the last one that ended.')
                if ($told -eq 'on' -and $doing -eq 'not running') { Say 'MISMATCH: the filter was told to run the neural stage and is not running it. Either the voice clean-up it loaded is on (the stage only runs while the clean-up is Off), or the stream is not open at this moment.' }
                if ($told -eq 'on' -and $doing -ne 'not recorded' -and $oa.LiveNeuralRunning -eq 1 -and $oa.NoiseDbX10 -eq 0) { Say 'The stage is running now, so any remaining noise is what the model did not remove, not a setting that did not arrive.' }
            }
            Say ('The noise reduction box in Customize shows 0 while this is ticked, which is what the filter runs; the amount saved in the settings (NoiseDbX10 ' + $nd + ') is kept and comes back when the box is unticked.')
            $lv = $oa.FilterVersion
            if ($lv) { Say ('The filter that last ran reports version ' + $lv + '. The neural stage exists from 1.7.3.49: a filter older than that has no such stage and ignores NeuralNoise, so the sound would be exactly as before.') }
            else { Say 'The filter has not written its version yet (FilterVersion is empty), so it may not have run since the update. Open the app that uses the microphone and run diagnose again.' }
        }
    }
}

Sec 'VST host (1.7.0.5, experimental)'
Try-Do 'vst' {
    $o = Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue
    Say ('VstHostOn (1 = VST switched on in SoundSetup): ' + $o.VstHostOn + '   plugin file chosen: ' + $o.VstPlugin)
    # 1.7.3.43: 5 is the give-up that does not try again, and 3 is only the pause between tries now. The old text said a
    # new try always follows, which stopped being true the moment the filter gave up for good.
    Say ('LiveVstState (0 off, 1 a slot is running, 3 a slot stopped and a new try follows (3 s, then 30 s after six in a row), 4 a slot could not start, 5 a slot stopped for good: its VST host crashed three times without a minute of clean running between them, 6 the host for a slot could not run at all, usually because it is from another build of SoundSetup than the filter; unticking and reticking the slot, choosing the plugin again, or Try again clears either, and a mismatch needs Setup run again): ' + $o.LiveVstState + '   (the share of blocks that went through unprocessed is on its own line below)')
    # 1.7.3.48: the wait budget he can set, what the filter is really using, and how it is shared out between the slots.
    $wset = WaitFromRaw $o.VstWaitMs
    $wsetlive = -1
    if ($o.LiveVstWaitMsSet -ne $null) { $wsetlive = [int](Unsigned32 $o.LiveVstWaitMsSet) }
    Say (WaitSentence $wset (Unsigned32 $o.LiveVstWaitMsEff) (Unsigned32 $o.LiveVstRunning) $wsetlive)
    # 1.7.3.47: how many blocks went through unprocessed, in the same sentence the VST window shows on its status line.
    # Integer tenths, so it reads the same everywhere: 27939 of 1254484 is 2.2 percent, rounded down.
    $bl = 0; $ms = 0
    if ($o.LiveVstBlocks -ne $null) { $bl = Unsigned32 $o.LiveVstBlocks }
    if ($o.LiveVstMisses -ne $null) { $ms = Unsigned32 $o.LiveVstMisses }
    if ($bl -le 0) { Say ('No blocks have gone through the plugins yet.') }
    elseif ($ms -eq 0) { Say ('None of the ' + (N0 $bl) + ' blocks went through unprocessed.') }
    else {
        if ($ms -gt $bl) { $ms = $bl }
        $tenths = [long][math]::Floor(($ms * 1000) / $bl)
        if ($tenths -eq 0) { $share = 'less than 0.1' } else { $share = ([string][math]::Floor($tenths / 10)) + '.' + ([string]($tenths % 10)) }
        if ($tenths -ge 50) { $tail = 'which is a lot of the sound and means the plugin is too heavy for the block size this app runs' }
        elseif ($tenths -ge 10) { $tail = 'which can be heard as roughness in the sound' }
        else { $tail = 'which is normally not audible' }
        Say ('Of ' + (N0 $bl) + ' blocks through the plugins, ' + (N0 $ms) + ', ' + $share + ' percent, went through unprocessed because a plugin did not answer in time, ' + $tail + '.')
    }
    $hostExe = Join-Path $here 'MicTuneVstHost.exe'; Say ('MicTuneVstHost.exe beside this script: ' + (Test-Path $hostExe))
    # 1.7.3.43: the 32-bit host was never checked, so a missing MicTuneVstHost32.exe was invisible here. The filter picks
    # the host by reading the plugin's own PE header, so this reads it too and says which one this plugin needs.
    $host32 = Join-Path $here 'MicTuneVstHost32.exe'; Say ('MicTuneVstHost32.exe beside this script: ' + (Test-Path $host32))
    # 1.7.3.43: every slot in the chain is checked, not slot 1 alone (a 32-bit plugin in slot 3 was invisible here), and a
    # header that cannot be read says so in words instead of printing an empty machine value.
    $pd0 = 'C:\ProgramData\MicTune\plugins'
    for ($sn = 1; $sn -le 4; $sn++) {
        $pn = $o.('VstPlugin' + $sn)
        if (-not $pn -and $sn -eq 1) { $pn = $o.VstPlugin }   # slot 1 falls back to the old single-plugin value
        if (-not $pn) { Say ('Slot ' + $sn + ' plugin bitness: no plugin in this slot.'); continue }
        $chosen = Join-Path $pd0 $pn
        if (-not (Test-Path $chosen)) { Say ('Slot ' + $sn + ' plugin bitness: the file ' + $chosen + ' is not in the plugin folder, so no host can load it.'); continue }
        $machine = -1
        try {
            $fs = [System.IO.File]::OpenRead($chosen); $br = New-Object System.IO.BinaryReader($fs)
            $fs.Position = 0x3C; $lfanew = $br.ReadInt32()
            if ($lfanew -gt 0 -and $lfanew -lt 0x1000) { $fs.Position = $lfanew + 4; $machine = $br.ReadUInt16() }
            $br.Close(); $fs.Close()
        } catch { $machine = -1 }
        if ($machine -eq 0x014c) { Say ('Slot ' + $sn + ' plugin bitness: 32-bit (PE machine 0x014c), so the filter needs MicTuneVstHost32.exe; that file is ' + (Test-Path $host32)) }
        elseif ($machine -eq 0x8664) { Say ('Slot ' + $sn + ' plugin bitness: 64-bit (PE machine 0x8664), so the filter needs MicTuneVstHost.exe; that file is ' + (Test-Path $hostExe)) }
        elseif ($machine -eq -1) { Say ('Slot ' + $sn + ' plugin bitness: the PE header of ' + $chosen + ' could not be read, so the filter assumes 64-bit and uses MicTuneVstHost.exe.') }
        else { Say ('Slot ' + $sn + ' plugin bitness: ' + $chosen + ' has PE machine 0x' + ('{0:x4}' -f $machine) + ', which is neither 32-bit nor 64-bit x86, so the filter assumes 64-bit and uses MicTuneVstHost.exe.') }
    }
    # 1.7.3.43: only the filter for the ACTIVE microphone writes this, and only while VST is on, and it starts at 1, so 0
    # with VST on means the settings thread never ran for this microphone; before, every installed filter wrote it twice a
    # second for the life of the filter and it started at 0.
    # 1.7.3.43: each slot's state as the filter sees it, which is the only place a slot that stopped (5) or whose host
    # could not run (6) is visible in this file.
    Say ('VST host warm window (LiveVstWarm: 1 = the stream ended and the hosts are kept warm for a few seconds, so the next stream reuses them and nothing is reloaded; 0 = a stream is live now, so the hosts in use belong to it): ' + $o.LiveVstWarm)
    # 1.7.3.47: how long each slot's answers really take, measured on the sound thread and published every ten seconds.
    # Approximate by construction: 32 buckets, and a percentile is reported as that bucket's upper bound. Say "about".
    $p50 = @($o.LiveVstP50Slot1, $o.LiveVstP50Slot2, $o.LiveVstP50Slot3, $o.LiveVstP50Slot4)
    $p99 = @($o.LiveVstP99Slot1, $o.LiveVstP99Slot2, $o.LiveVstP99Slot3, $o.LiveVstP99Slot4)
    $msl = @($o.LiveVstMissSlot1, $o.LiveVstMissSlot2, $o.LiveVstMissSlot3, $o.LiveVstMissSlot4)
    $ltl = @($o.LiveVstLateSlot1, $o.LiveVstLateSlot2, $o.LiveVstLateSlot3, $o.LiveVstLateSlot4)
    $bsl = @($o.LiveVstBusySlot1, $o.LiveVstBusySlot2, $o.LiveVstBusySlot3, $o.LiveVstBusySlot4)
    $at = @()
    for ($i = 0; $i -lt 4; $i++) {
        $lo = Unsigned32 $p50[$i]; $hi = Unsigned32 $p99[$i]
        $mi = Unsigned32 $msl[$i]; $la = Unsigned32 $ltl[$i]; $bu = Unsigned32 $bsl[$i]
        if ($lo -gt 0 -or $hi -gt 0) {
            $one = 'slot ' + ($i + 1) + ': about ' + (MsText $lo) + ' for half the blocks, ' + (MsText $hi) + ' for 99 percent of them'
            $one += (MissText $mi $la $bu)
            $at += $one
        }
    }
    if ($at.Count -eq 0) { Say ('Answer times: nothing measured yet. They are published every ten seconds while the chain is on and an app is using the microphone.') }
    else { Say ('Answer times, last ten seconds, approximate: ' + ($at -join '; ') + '.') }
    Say ('Slot states (0 off, 1 running, 3 between tries, 4 could not start, 5 stopped for good, 6 host could not run): slot 1 = ' + $o.LiveVstSlot1 + ', slot 2 = ' + $o.LiveVstSlot2 + ', slot 3 = ' + $o.LiveVstSlot3 + ', slot 4 = ' + $o.LiveVstSlot4)
    Say ('Filter worker heartbeat (LiveVstWorkerTicks, written only by the filter for the active microphone and only while VST is on, twice a second, counting from 1: 0 with VST on means that filter never started its settings thread; a number that never changes means the thread has stopped): ' + $o.LiveVstWorkerTicks)
    $pd = 'C:\ProgramData\MicTune\plugins'; Say ('Plugin folder ' + $pd + ' exists: ' + (Test-Path $pd))
    if (Test-Path $pd) { Get-ChildItem $pd -ErrorAction SilentlyContinue | ForEach-Object { Say ('   ' + $_.Name + '  ' + $_.Length + ' bytes  ' + $_.LastWriteTime) } }
    $ip = 'C:\ProgramData\MicTune\vst-info.txt'
    if (Test-Path $ip) { Say 'vst-info.txt (what the VST host reported; the chunk line is the plugin saved state and is cut short here):'; Get-Content $ip | ForEach-Object { if ($_.Length -gt 120) { $_ = $_.Substring(0, 120) + ' ...' }; Say ('   ' + $_) } } else { Say 'No vst-info.txt: the VST host never started or never loaded a plugin.' }
    $cp = 'C:\ProgramData\MicTune\vst-crash.txt'; if (Test-Path $cp) { Say ('CRASH MARKER (plugin|count; 2 means blocked): ' + (Get-Content $cp -Raw)) }
    $hl = 'C:\ProgramData\MicTune\vst-host.log'
    if (Test-Path $hl) { Say 'Last 40 lines of vst-host.log:'; Get-Content $hl -Tail 40 | ForEach-Object { Say ('   ' + $_) } } else { Say 'No vst-host.log.' }
    # 1.7.3.43: the host and the filter have to be from the same SoundSetup build. A host from another build refuses the
    # block it is given (exit code 3 or 4), and the filter then shows the slot as "could not start"; this line is what
    # tells that apart from a plugin that will not load.
    if (Test-Path $hl) {
        $hv = @(Get-Content $hl | Where-Object { $_ -match 'host [0-9.]+ started' } | Select-Object -Last 1)
        $hostVer = 'no host has started yet'
        if ($hv.Count -gt 0 -and ($hv[0] -match 'host ([0-9.]+) started')) { $hostVer = $Matches[1] }
        $filterVer = $o.FilterVersion
        Say ('Build check: filter ' + $filterVer + ', VST host ' + $hostVer + $(if ($filterVer -and $hostVer -ne 'no host has started yet' -and $hostVer -ne $filterVer) { ' - THEY DIFFER: run Setup again so the host matches the filter' } else { '' }))
    }
    if (Test-Path $hl) { $pl = @(Get-Content $hl -Tail 400 | Where-Object { $_ -match 'saved parameter|no saved parameters' } | Select-Object -Last 20); if ($pl.Count -gt 0) { Say 'Saved-parameter lines of vst-host.log (what was applied when the host started or when a value changed, and what the plugin read back):'; $pl | ForEach-Object { Say ('   ' + $_) } } else { Say 'No saved-parameter lines in vst-host.log yet.' } }
    $o2 = Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue; Say ('Saved parameter values (registry VstParams, what SoundSetup keeps): ' + $o2.VstParams + '   change counter VstParamSeq: ' + $o2.VstParamSeq)
    if (Test-Path $hl) { $cl = @(Get-Content $hl | Where-Object { $_ -match 'CRASH' } | Select-Object -Last 20); if ($cl.Count -gt 0) { Say 'CRASH lines of vst-host.log (they say which step the host was in; this block is separate so other lines never push it out):'; $cl | ForEach-Object { Say ('   ' + $_) } } else { Say 'No CRASH lines in vst-host.log.' } }
    $t = & tasklist /fi 'imagename eq MicTuneVstHost.exe' 2>&1; Say 'Is MicTuneVstHost.exe running now:'; $t | ForEach-Object { Say ('   ' + $_) }
}

Sec 'COM registration of the SoundSetup filter'
$reg = $null
Try-Do 'CLSID' {
    $k = 'HKLM:\SOFTWARE\Classes\CLSID\' + $clsid + '\InprocServer32'
    RegVals ($k)
    $script:reg = (Get-ItemProperty $k -ErrorAction SilentlyContinue).'(default)'
    if (-not $script:reg) { $script:reg = (Get-Item $k -ErrorAction SilentlyContinue).GetValue('') }
}
Try-Do 'APO key' { RegVals ('HKLM:\SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\' + $clsid) }
Try-Do 'audio key' {
    $v = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Audio' -ErrorAction SilentlyContinue).DisableProtectedAudioDG
    if ($v -eq $null) { Say 'DisableProtectedAudioDG: NOT SET (Windows may refuse an unsigned filter)' } else { Say ('DisableProtectedAudioDG = ' + $v + '  (1 is what SoundSetup sets)') }
}

Sec 'The filter file (MicTuneAPO.dll)'
Try-Do 'dll' {
    Say ('Registered path: ' + $reg)
    $p = $reg; if (-not $p) { $p = Join-Path $here 'MicTuneAPO.dll' }
    if (Test-Path $p) {
        $f = Get-Item $p; Say ('File exists: ' + $f.FullName + ', ' + $f.Length + ' bytes, changed ' + $f.LastWriteTime)
        $isPF = ($f.FullName -like "$env:ProgramFiles*") -or ($f.FullName -like "${env:ProgramFiles(x86)}*")
        Say ('Inside Program Files: ' + $isPF + '  (outside Program Files, the Windows audio account may not be allowed to read it)')
        $sig = Get-AuthenticodeSignature $p; Say ('Digital signature: ' + $sig.Status + '  (NotSigned is expected)')
        Say 'Who may read it (icacls):'; (& icacls $f.FullName) | ForEach-Object { Say ('   ' + $_) }
        Say 'Who may read its folder (icacls):'; (& icacls $f.DirectoryName) | ForEach-Object { Say ('   ' + $_) }
    } else { Say ('FILE NOT FOUND: ' + $p) }
}

Sec 'Did Windows load it? (log written by the filter itself)'
$log = 'C:\ProgramData\MicTune\apo-load.log'
Try-Do 'log' {
    if (Test-Path $log) { Say ('Log file: ' + $log); Say 'Interface questions and answers (a=0x00000000 means yes; a=0x80004002 means NO, E_NOINTERFACE) and every step the filter reached:'; $all = Get-Content $log -Tail 400
        $all | Where-Object { $_ -match 'QueryInterface|CreateInstance|DllGetClassObject|GetRegistrationProperties|Initialize|FormatSupported|format check|accepted|suggested|opposite|LockForProcess|first block|LockServer|Unlock|refused|CRASH|object created|object destroyed|GetInputChannelCount' } | Select-Object -Last 120 | ForEach-Object { Say ('   ' + $_) }
        Say ''; Say 'Last 40 lines of the log (newest at the bottom):'; $all | Select-Object -Last 40 | ForEach-Object { Say ('   ' + $_) } }
    else { Say 'NO LOG FILE. Either Windows never loaded the filter, or the audio service was not allowed to write the log (the folder C:\ProgramData\MicTune is made by Install).'; Say ('Folder exists: ' + (Test-Path 'C:\ProgramData\MicTune')) }
}

Sec 'Windows audio service'
Try-Do 'services' {
    Get-Service Audiosrv, AudioEndpointBuilder | ForEach-Object { Say ($_.Name + ': ' + $_.Status) }
    $a = Get-Process audiodg -ErrorAction SilentlyContinue; if ($a) { Say ('audiodg.exe started: ' + $a.StartTime) } else { Say 'audiodg.exe is not running' }
    $t = & tasklist /m MicTuneAPO.dll 2>&1; Say 'Programs that have MicTuneAPO.dll loaded (tasklist /m):'; $t | ForEach-Object { Say ('   ' + $_) }
}

Sec 'Windows audio events (last 40, System log)'
Try-Do 'events' {
    $ev = Get-WinEvent -FilterHashtable @{LogName='System'; ProviderName='Microsoft-Windows-Audio','AudioSrv','Microsoft-Windows-Kernel-PnP','audiodg'} -MaxEvents 40 -ErrorAction SilentlyContinue
    if (-not $ev) { Say '(no events found, or this needs Run as administrator)' }
    foreach ($e in $ev) { $m = ($e.Message -replace '\s+', ' '); if ($m.Length -gt 220) { $m = $m.Substring(0, 220) }; Say ($e.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss') + ' ' + $e.ProviderName + ' id ' + $e.Id + ' ' + $m) }
}
Try-Do 'crashes' {
    $ev = Get-WinEvent -FilterHashtable @{LogName='Application'; ProviderName='Application Error'} -MaxEvents 30 -ErrorAction SilentlyContinue | Where-Object { $_.Message -like '*audiodg*' -or $_.Message -like '*SoundSetup*' }
    if (-not $ev) { Say 'No audiodg or SoundSetup crash events in the Application log.' }
    foreach ($e in $ev) { $m = ($e.Message -replace '\s+', ' '); if ($m.Length -gt 300) { $m = $m.Substring(0, 300) }; Say ($e.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss') + ' CRASH ' + $m) }
}

Sec 'Windows microphone level (1.7.0.5, experimental): SoundSetup cannot repair sound that already clips before it'
Try-Do 'input level' {
    Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
namespace MtLvl {
  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
  [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int a, out IntPtr ps); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
  [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface IAudioEndpointVolume {
    [PreserveSig] int RegisterControlChangeNotify(IntPtr p); [PreserveSig] int UnregisterControlChangeNotify(IntPtr p); [PreserveSig] int GetChannelCount(out int n);
    [PreserveSig] int SetMasterVolumeLevel(float f, ref Guid g); [PreserveSig] int SetMasterVolumeLevelScalar(float f, ref Guid g);
    [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float s);
    [PreserveSig] int SetChannelVolumeLevel(uint c, float f, ref Guid g); [PreserveSig] int SetChannelVolumeLevelScalar(uint c, float f, ref Guid g);
    [PreserveSig] int GetChannelVolumeLevel(uint c, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(uint c, out float s);
    [PreserveSig] int SetMute(bool m, ref Guid g); [PreserveSig] int GetMute(out bool m);
  }
  public static class Reader {
    public static string[] Read() {
      var res = new System.Collections.Generic.List<string>();
      var en = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
      IMMDeviceCollection col; if (en.EnumAudioEndpoints(1, 1, out col) != 0) return new string[] { "could not list microphones" };
      int n; col.GetCount(out n);
      for (int i = 0; i < n; i++) {
        IMMDevice d; col.Item(i, out d); string id; d.GetId(out id);
        object o; Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) { res.Add(id + " | level not readable"); continue; }
        var v = (IAudioEndpointVolume)o; float sc, db; bool mute; v.GetMasterVolumeLevelScalar(out sc); v.GetMasterVolumeLevel(out db); v.GetMute(out mute);
        res.Add(id + " | level " + Math.Round(sc * 100) + " percent (" + Math.Round(db, 1) + " dB) | muted: " + mute);
      }
      return res.ToArray();
    }
  }
}
'@
    foreach ($l in [MtLvl.Reader]::Read()) {
        $name = ''
        if ($l -match '\{0\.0\.1\.00000000\}\.(\{[0-9A-Fa-f-]+\})') {
            $k = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\' + $Matches[1] + '\Properties'
            $pr = Get-ItemProperty $k -ErrorAction SilentlyContinue
            if ($pr) { $name = ($pr.'{a45c254e-df1c-4efd-8020-67d146a850e0},2') + ' on ' + ($pr.'{b3f8fa53-0004-438e-9003-51a46e139bfc},6') }
        }
        Say ('   ' + $name + ' | ' + $l)
    }
    Say 'Hint: if your recording shows the loudest peaks at the very top (0 dBFS, flat tops) while SoundSetup is off, the Windows microphone level (Sound settings, Input, Properties) or a driver boost is too high. Lower it until loud speech peaks stay under about -6 dB. SoundSetup only sees sound after the driver, so it cannot repair clipping that happened before. The driver Microphone Boost (Realtek) is NOT read here: check it in Sound settings, Properties, Levels.'
}

# summary at the top
$sum = New-Object System.Collections.Generic.List[string]
$sum.Add('SUMMARY (one line each)')
$sum.Add('Install marker present: ' + [bool]$epB)
$sum.Add('Filter file exists and is registered: ' + [bool]($reg -and (Test-Path $reg)))
$sum.Add('Windows wrote a load log: ' + (Test-Path $log))
$sum.Add('The filter reached Initialize (Windows used it): ' + [bool]((Test-Path $log) -and (Select-String -Path $log -Pattern 'Initialize called' -Quiet)))
$sum.Add('audiodg crash records in the log (CRASH-EXCEPTION lines): ' + [bool]((Test-Path $log) -and (Select-String -Path $log -Pattern 'CRASH-EXCEPTION' -Quiet)))
$sum.Add('Live values from the filter present: ' + [bool](Get-ItemProperty ($mt + '\OwnApo') -ErrorAction SilentlyContinue).LiveClassObjectCount)
$all = @(); $all += $sum; $all += ''; $all += $script:lines
$all | Set-Content -Path $out -Encoding UTF8
Write-Host ''
Write-Host ('The report is saved on your Desktop as: ' + $out + ' . Send me that file.')

# 1.7.3.22: which build of the microphone filter the Windows audio service actually loaded.
try {
  $fv = (Get-ItemProperty -Path 'HKLM:\SOFTWARE\JCFriesStudio\MicTune\OwnApo' -Name 'FilterVersion' -ErrorAction Stop).FilterVersion
  Write-Output "Microphone filter build loaded by Windows: $fv"
} catch {
  Write-Output "Microphone filter build loaded by Windows: none yet (the filter has not run since it was installed)"
}
