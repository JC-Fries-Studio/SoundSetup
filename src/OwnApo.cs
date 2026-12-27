// OwnApo.cs (1.4.0): install MicTuneAPO.dll as the microphone's own audio processing object,
// without Equalizer APO. Registry changes run in an elevated helper copy of this app
// (ApoSetup.RunElevated -> the --ownapo-install / --ownapo-remove handlers in Program.cs).
// Safety rules (from the user): never touch an endpoint where Equalizer APO is attached,
// keep a byte-exact backup of FxProperties, and leave recovery files that work without this app.
using Microsoft.Win32;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SoundSetup;

public static class OwnApo
{
    public const string ClsidText = "{A3F1C2E4-7B5D-4A96-8E2C-1D0F9B8A7C65}";
    public const string FriendlyName = "SoundSetup APO";
    public const string DllFileName = "MicTuneAPO.dll";
    // SFX slot value name on a capture endpoint's FxProperties key (same slot table Equalizer APO uses).
    public const string SfxSlotValue = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5";
    public const string CaptureDevicesPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture";
    public const string AudioKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Audio";
    public const string ParamsPath = ApoSetup.RegPath + @"\OwnApo";

    // Equalizer APO's pre-mix and post-mix effect GUIDs (from its helpers/RegistryHelper.h).
    public static readonly string[] EqualizerApoGuids =
        { "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}" };

    // ---------- pure logic (unit tested on Linux) ----------

    public static bool MentionsEqualizerApo(string value)
    {
        foreach (string g in EqualizerApoGuids)
            if (value.Contains(g, StringComparison.OrdinalIgnoreCase) ||
                value.Contains(g.Trim('{', '}'), StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>True when any value of an endpoint's FxProperties key points at Equalizer APO.</summary>
    public static bool HasEqualizerApo(IEnumerable<string> fxValues) => fxValues.Any(MentionsEqualizerApo);

    /// <summary>The registry names an endpoint with braces, {guid}. The app's own GUID text has none, so add them.</summary>
    public static string Braced(string guid) => "{" + guid.Trim().Trim('{', '}') + "}";

    public static string EndpointKeyPath(string endpointGuid) => CaptureDevicesPath + "\\" + Braced(endpointGuid);

    public static string FxPropertiesKeyPath(string endpointGuid) => EndpointKeyPath(endpointGuid) + "\\FxProperties";

    /// <summary>Per-microphone settings profile (1.5.8): the filter reads this key when it runs on that microphone.</summary>
    public static string ProfilePath(string endpointGuid) => ParamsPath + "\\Devices\\" + endpointGuid.Trim().Trim('{', '}').ToLowerInvariant();

    /// <summary>Registry value under OwnApo that names the active microphone (bare guid, lowercase). Written without admin, the filter picks it up live.</summary>
    public const string ActiveEndpointValue = "ActiveEndpoint";

    /// <summary>Per-endpoint backup file name (1.5.8). The 1.5.7 and older name was backup-FxProperties.reg.</summary>
    public static string BackupName(string endpointGuid) => "backup-FxProperties-" + endpointGuid.Trim().Trim('{', '}').ToLowerInvariant() + ".reg";

    /// <summary>Registry value that remembers whether this endpoint had an FxProperties key before the install.</summary>
    public static string HadFxValueName(string endpointGuid) => "OwnApoHadFx-" + endpointGuid.Trim().Trim('{', '}').ToLowerInvariant();

    /// <summary>Comma-separated install marker to a clean guid list.</summary>
    public static string[] SplitGuids(string? text) => string.IsNullOrWhiteSpace(text)
        ? Array.Empty<string>()
        : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
              .Select(g => g.Trim('{', '}').ToLowerInvariant()).ToArray();

    /// <summary>Text of the prior DisableProtectedAudioDG state, kept in the registry: "absent" or the number.</summary>
    public static string PriorAudioDgText(object? prior) => prior is int v ? v.ToString() : "absent";

    /// <summary>
    /// Recovery script that puts the endpoint back without this app. Run as administrator.
    /// priorAudioDg is the value DisableProtectedAudioDG had before the install (null = it did not exist).
    /// It checks every step, prints FAILED and exits with 1 if one failed, and clears the install marker only on full success.
    /// </summary>
    public static string RecoveryBatText(IReadOnlyList<(string guid, bool hadFx)> endpoints, int? priorAudioDg)
    {
        string audioKey = "HKLM\\" + AudioKeyPath;
        string restoreAudio = priorAudioDg is int v
            ? "reg add \"" + audioKey + "\" /v DisableProtectedAudioDG /t REG_DWORD /d " + v + " /f >nul || set FAIL=1"
            : "reg query \"" + audioKey + "\" /v DisableProtectedAudioDG >nul 2>&1 && (reg delete \"" + audioKey + "\" /v DisableProtectedAudioDG /f >nul || set FAIL=1)";
        var need = endpoints.Where(e => e.hadFx)
            .Select(e => "if not exist \"%HERE%" + BackupName(e.guid) + "\" (echo FAILED: " + BackupName(e.guid) + " is missing next to this file. Nothing was changed. & pause & exit /b 1)").ToList();
        string needBackup = need.Count > 0
            ? string.Join("\r\n", need)
            : "rem No microphone had an FxProperties key before the install, so there are no backup files: recovery removes the keys.";
        string echoKeys = string.Join("\r\n", endpoints.Select(e =>
            "echo Microphone key: HKLM\\" + EndpointKeyPath(e.guid)));
        var restoreLines = new List<string>();
        foreach (var (guid, hadFx) in endpoints)
        {
            string key = EndpointKeyPath(guid), fx = FxPropertiesKeyPath(guid);
            string ps1 = "powershell -NoProfile -ExecutionPolicy Bypass -File \"%HERE%own-key.ps1\" -Sub \"" + key + "\"";
            restoreLines.Add(ps1 + " >\"%TMPF%\" 2>&1");
            restoreLines.Add("set PSRC=%errorlevel%");
            restoreLines.Add("type \"%TMPF%\"");
            restoreLines.Add("if not \"%PSRC%\"==\"0\" (echo WARNING: taking ownership of the microphone key did not work, see above. & set FAIL=1)");
            restoreLines.Add("reg query \"HKLM\\" + fx + "\" >nul 2>&1 && (reg delete \"HKLM\\" + fx + "\" /f >\"%TMPF%\" 2>&1 || (echo FAILED: could not delete the filter settings from the microphone. reg.exe said: & type \"%TMPF%\" & set FAIL=1))");
            if (hadFx)
            {
                restoreLines.Add("reg import \"%HERE%" + BackupName(guid) + "\" >\"%TMPF%\" 2>&1");
                restoreLines.Add("if errorlevel 1 (echo FAILED: could not restore the microphone settings from the backup. reg.exe said: & type \"%TMPF%\" & set FAIL=1)");
            }
        }
        string firstKey = EndpointKeyPath(endpoints[0].guid);
        string ps = "powershell -NoProfile -ExecutionPolicy Bypass -File \"%HERE%own-key.ps1\" -Sub \"" + firstKey + "\"";
        var markerLines = new List<string>
        {
            "reg query \"HKLM\\" + ApoSetup.RegPath + "\" /v OwnApoEndpoint >nul 2>&1 && (reg delete \"HKLM\\" + ApoSetup.RegPath + "\" /v OwnApoEndpoint /f >nul || set FAIL=1)",
            "reg query \"HKLM\\" + ApoSetup.RegPath + "\" /v OwnApoPriorAudioDg >nul 2>&1 && (reg delete \"HKLM\\" + ApoSetup.RegPath + "\" /v OwnApoPriorAudioDg /f >nul || set FAIL=1)",
        };
        markerLines.AddRange(endpoints.Select(e =>
            "reg query \"HKLM\\" + ApoSetup.RegPath + "\" /v " + HadFxValueName(e.guid) + " >nul 2>&1 && (reg delete \"HKLM\\" + ApoSetup.RegPath + "\" /v " + HadFxValueName(e.guid) + " /f >nul || set FAIL=1)"));
        markerLines.Add("reg query \"HKLM\\" + ApoSetup.RegPath + "\" /v OwnApoHadFx >nul 2>&1 && (reg delete \"HKLM\\" + ApoSetup.RegPath + "\" /v OwnApoHadFx /f >nul || set FAIL=1)");
        return string.Join("\r\n",
            new[]
            {
                "@echo off",
                "rem SoundSetup APO recovery. Puts the microphone(s) back the way they were. Run as administrator.",
                "set \"HERE=%~dp0\"",
                "set \"TMPF=%TEMP%\\micTune-reg.txt\"",
                "set FAIL=0",
                "if /i \"%~1\"==\"/system\" goto :system",
                "net session >nul 2>&1 || (echo FAILED: run this file as administrator. Nothing was changed. & pause & exit /b 1)",
                needBackup,
                "echo SoundSetup recovery.",
                echoKeys,
                "echo --- before: owner and permissions of the first microphone key ---",
                ps + " -ShowOnly",
                "echo --- step 1: restore as administrator ---",
                "call :restore",
                "if \"%FAIL%\"==\"0\" goto :restored",
                "echo --- step 2: the same, but run by Windows as the SYSTEM account (a one-time scheduled task) ---",
                "set FAIL=0",
                "del \"%HERE%system-fix.log\" >nul 2>&1",
                "schtasks /create /tn MicTuneRecovery /tr \"\\\"%HERE%recovery.bat\\\" /system\" /sc once /st 00:00 /ru SYSTEM /rl HIGHEST /f >\"%TMPF%\" 2>&1",
                "if errorlevel 1 (echo FAILED: could not create the SYSTEM task. schtasks said: & type \"%TMPF%\" & set FAIL=1 & goto :sysdone)",
                "schtasks /run /tn MicTuneRecovery >nul 2>&1",
                "set N=0",
                ":wait",
                "findstr /c:\"RESULT=\" \"%HERE%system-fix.log\" >nul 2>&1 && goto :sysread",
                "set /a N+=1",
                "if %N% GEQ 60 (echo FAILED: the SYSTEM task did not finish in 60 seconds. & set FAIL=1 & goto :sysdone)",
                "ping -n 2 127.0.0.1 >nul",
                "goto :wait",
                ":sysread",
                "type \"%HERE%system-fix.log\"",
                "findstr /c:\"RESULT=OK\" \"%HERE%system-fix.log\" >nul 2>&1 || set FAIL=1",
                ":sysdone",
                "schtasks /delete /tn MicTuneRecovery /f >nul 2>&1",
                ":restored",
                "echo --- after: owner and permissions of the first microphone key ---",
                ps + " -ShowOnly",
                "reg query \"HKCR\\CLSID\\" + ClsidText + "\" >nul 2>&1 && (reg delete \"HKCR\\CLSID\\" + ClsidText + "\" /f >nul || set FAIL=1)",
                "reg query \"HKCR\\AudioEngine\\AudioProcessingObjects\\" + ClsidText + "\" >nul 2>&1 && (reg delete \"HKCR\\AudioEngine\\AudioProcessingObjects\\" + ClsidText + "\" /f >nul || set FAIL=1)",
                restoreAudio,
                "if \"%FAIL%\"==\"1\" (echo FAILED: some steps did not work. The install marker was kept. Do not reinstall until this is fixed. Send the text above to the SoundSetup builder. & pause & exit /b 1)",
            }
            .Concat(markerLines)
            .Concat(new[]
            {
                "reg query \"HKLM\\" + ParamsPath + "\" >nul 2>&1 && (reg delete \"HKLM\\" + ParamsPath + "\" /f >nul || set FAIL=1)",
                "if \"%FAIL%\"==\"1\" (echo FAILED: could not clear the install marker. & pause & exit /b 1)",
                "net stop audiosrv /y >nul 2>&1",
                "net start audiosrv >nul 2>&1 || (echo FAILED: the Windows audio service did not start. Restart the computer. & pause & exit /b 1)",
                "echo Done. The microphone settings were restored from the backup and the install marker was cleared.",
                "pause",
                "exit /b 0",
                "",
                ":restore",
            })
            .Concat(restoreLines)
            .Concat(new[]
            {
                "exit /b 0",
                "",
                ":system",
                "call :restore >\"%HERE%system-fix.log\" 2>&1",
                "if \"%FAIL%\"==\"1\" (echo RESULT=FAIL>>\"%HERE%system-fix.log\" & exit /b 1)",
                "echo RESULT=OK>>\"%HERE%system-fix.log\"",
                "exit /b 0",
                "",
            }));
    }

    /// <summary>PowerShell helper that recovery.bat runs: takes ownership of the microphone key and its subkeys, gives Administrators full control, and prints what each step returned. With -ShowOnly it only prints the owner and permissions.</summary>
    public static string OwnKeyPs1Text => string.Join("\r\n",
        "param([Parameter(Mandatory=$true)][string]$Sub, [switch]$ShowOnly)",
        "$ErrorActionPreference = 'Stop'",
        "function Show($p) {",
        "  try { $a = Get-Acl ('Registry::HKEY_LOCAL_MACHINE\\' + $p); Write-Host ('  key: HKLM\\' + $p); Write-Host ('  owner: ' + $a.Owner)",
        "    foreach ($r in $a.Access) { Write-Host ('  ' + $r.IdentityReference + ' ' + $r.AccessControlType + ' ' + $r.RegistryRights) } }",
        "  catch { Write-Host ('  cannot read ' + $p + ': ' + $_.Exception.Message) }",
        "}",
        "if ($ShowOnly) { Show $Sub; Show ($Sub + '\\FxProperties'); exit 0 }",
        "$code = @\"",
        "using System; using System.Runtime.InteropServices; using System.Security.AccessControl; using System.Security.Principal; using Microsoft.Win32;",
        "public static class MtOwn {",
        "  [DllImport(\"advapi32.dll\", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool LookupPrivilegeValue(string s, string n, out long l);",
        "  [DllImport(\"advapi32.dll\", SetLastError=true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool d, ref TP tp, int len, IntPtr p, IntPtr r);",
        "  [DllImport(\"advapi32.dll\", SetLastError=true)] static extern bool OpenProcessToken(IntPtr h, int a, out IntPtr t);",
        "  [StructLayout(LayoutKind.Sequential, Pack=4)] struct TP { public int Count; public long Luid; public int Attr; }",
        "  static string Priv(string n) { IntPtr t; if (!OpenProcessToken(System.Diagnostics.Process.GetCurrentProcess().Handle, 0x28, out t)) return n + \": OpenProcessToken failed \" + Marshal.GetLastWin32Error(); long l; if (!LookupPrivilegeValue(null, n, out l)) return n + \": lookup failed \" + Marshal.GetLastWin32Error(); TP tp = new TP(); tp.Count = 1; tp.Luid = l; tp.Attr = 2; AdjustTokenPrivileges(t, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero); int e = Marshal.GetLastWin32Error(); return n + (e == 0 ? \": enabled\" : \": NOT enabled (Windows error \" + e + \")\"); }",
        "  public static void Take(string sub) {",
        "    SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);",
        "    Console.WriteLine(\"  \" + Priv(\"SeTakeOwnershipPrivilege\")); Console.WriteLine(\"  \" + Priv(\"SeRestorePrivilege\"));",
        "    try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(sub, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.TakeOwnership)) {",
        "      if (k == null) throw new Exception(\"key not found\");",
        "      RegistrySecurity o = new RegistrySecurity(); o.SetOwner(admins); k.SetAccessControl(o); }",
        "      Console.WriteLine(\"  take ownership of \" + sub + \": OK\"); }",
        "    catch (Exception e) { Console.WriteLine(\"  take ownership of \" + sub + \": FAILED \" + e.GetType().Name + \": \" + e.Message); throw; }",
        "    try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(sub, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ChangePermissions | RegistryRights.ReadPermissions)) {",
        "      RegistrySecurity sec = k.GetAccessControl();",
        "      sec.AddAccessRule(new RegistryAccessRule(admins, RegistryRights.FullControl, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));",
        "      k.SetAccessControl(sec); }",
        "      Console.WriteLine(\"  give Administrators full control of \" + sub + \": OK\"); }",
        "    catch (Exception e) { Console.WriteLine(\"  give Administrators full control of \" + sub + \": FAILED \" + e.GetType().Name + \": \" + e.Message); throw; }",
        "  }",
        "}",
        "\"@",
        "try {",
        "  Add-Type -TypeDefinition $code",
        "  [MtOwn]::Take($Sub)",
        "  if (Test-Path ('HKLM:\\' + $Sub + '\\FxProperties')) {",
        "    [MtOwn]::Take($Sub + '\\FxProperties')",
        "    foreach ($c in Get-ChildItem ('HKLM:\\' + $Sub + '\\FxProperties') -ErrorAction SilentlyContinue) { [MtOwn]::Take($Sub + '\\FxProperties\\' + $c.PSChildName) }",
        "  }",
        "  exit 0",
        "} catch { Write-Host ('Taking ownership failed: ' + $_.Exception.Message); exit 1 }",
        "");

    /// <summary>Command line for the elevated install helper; values are the clean-up preset.</summary>
    public static string InstallArgs(string endpointGuid, VoiceParams p) =>
        string.Join(' ', "--ownapo-install", endpointGuid, p.On ? 1 : 0, p.HighPassHz,
            (int)Math.Round(p.NoiseReductionDb * 10), p.GateOn ? 1 : 0, (int)Math.Round(p.GateDb * 10),
            (int)Math.Round(p.GateRangeDb * 10), p.DeClick ? 1 : 0);

    // ---------- state reads (no admin needed) ----------

    /// <summary>Every endpoint GUID our APO is installed on (1.5.8: can be several; the marker is comma-separated).</summary>
    public static string[] InstalledEndpoints()
    {
        using var k = Registry.LocalMachine.OpenSubKey(ApoSetup.RegPath);
        return SplitGuids(k?.GetValue("OwnApoEndpoint") as string);
    }

    /// <summary>The first endpoint our APO is installed on, or null when it is installed nowhere.</summary>
    public static string? InstalledEndpoint() => InstalledEndpoints().FirstOrDefault();

    /// <summary>1.6.2: true when Windows' "Audio enhancements" switch is off for this microphone. The filter is still registered, but Windows then
    /// bypasses it. (Sound settings, a driver or another program can set this; Setup and Install clear it.)</summary>
    public static bool EnhancementsOff(string endpointGuid)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(FxPropertiesKeyPath(endpointGuid));
            return k?.GetValue(DisableEnhancements) is int v && v != 0;
        }
        catch { return false; }
    }

    /// <summary>1.6.2: the filter is missing from this microphone's FxProperties (a driver update, Windows or a new USB port) or switched off by
    /// Windows' Audio enhancements setting. Install (Alt+J / Alt+S) attaches it again.</summary>
    public static bool NeedsAttach(string endpointGuid) => !IsInstalledOn(endpointGuid) || EnhancementsOff(endpointGuid);

    public static bool IsInstalledOn(string endpointGuid)
    {
        using var k = Registry.LocalMachine.OpenSubKey(FxPropertiesKeyPath(endpointGuid));
        return string.Equals(k?.GetValue(SfxSlotValue) as string, ClsidText, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when Equalizer APO is attached to this endpoint (install must refuse).</summary>
    public static bool EndpointHasEqualizerApo(string endpointGuid)
    {
        using var k = Registry.LocalMachine.OpenSubKey(FxPropertiesKeyPath(endpointGuid));
        if (k == null) return false;
        return HasEqualizerApo(k.GetValueNames().Select(n => k.GetValue(n)?.ToString() ?? ""));
    }

    public static bool GetSafeMode()
    {
        using var k = Registry.LocalMachine.OpenSubKey(ParamsPath);
        return k?.GetValue("SafeMode") is int v && v != 0;
    }

    // ---------- state writes (work without admin: install relaxes the key's permissions) ----------

    public static bool SetSafeMode(bool on)
    {
        try { using var k = Registry.LocalMachine.CreateSubKey(ParamsPath); k.SetValue("SafeMode", on ? 1 : 0, RegistryValueKind.DWord); return true; }
        catch { return false; }
    }

    /// <summary>Write values to one settings key; false when it cannot be opened.</summary>
    static bool WriteToKey(string path, Action<RegistryKey> write)
    {
        try { using var k = Registry.LocalMachine.CreateSubKey(path); write(k); return true; }
        catch { return false; }
    }

    /// <summary>The active microphone the filter processes (1.5.8). Empty/absent = every installed microphone is active.</summary>
    public static bool SetActiveEndpoint(string endpointGuid) =>
        WriteToKey(ParamsPath, k => k.SetValue(ActiveEndpointValue, endpointGuid.Trim().Trim('{', '}').ToLowerInvariant(), RegistryValueKind.String));

    /// <summary>1.7.3.42: how many times the filter has started since it was installed. The filter counts itself at every
    /// Initialize, so a change here means Windows created the filter again (a volume or mute change in Windows, an audio
    /// service restart, a stream restart). 0 means it has never run.</summary>
    public static long LiveInitCount()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(ParamsPath);
            return k?.GetValue("LiveInitCount") is int v ? v : 0;
        }
        catch { return 0; }
    }

    /// <summary>1.7.3.42: whether the filter has started again since the settings were last pushed to it. A new instance
    /// reads the settings itself, but it reads them from the key it can find: a microphone whose endpoint id changed, an
    /// instance Windows did not tell its endpoint id, or a value that failed to write earlier all leave it on its
    /// defaults while the app still shows the settings. When this says yes, the app pushes them again.</summary>
    public static bool NeedsRepush(long lastInitCount, long nowInitCount)
        => nowInitCount > 0 && nowInitCount != lastInitCount;

    public static string? GetActiveEndpoint()
    {
        using var k = Registry.LocalMachine.OpenSubKey(ParamsPath);
        return k?.GetValue(ActiveEndpointValue) as string;
    }

    /// <summary>All DWORD values of one microphone's profile key, or null when it has none (1.5.8).</summary>
    public static Dictionary<string, int>? ReadProfile(string endpointGuid)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(ProfilePath(endpointGuid));
            if (k == null) return null;
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string n in k.GetValueNames()) if (k.GetValue(n) is int v) d[n] = v;
            return d;
        }
        catch { return null; }
    }

    /// <summary>Equalizer, S-boost and compressor values the APO applies (same names and encoding as the old plugin).
    /// With a microphone guid (1.5.8) they go to that microphone's profile AND to the global key (the global key is the fallback for a filter that cannot read its endpoint id).</summary>
    public static bool WriteEnhance(EnhanceParams e, string? profileGuid = null)
    {
        void W(RegistryKey k)
        {
            foreach (var (name, value) in ApoSetup.EnhanceValues(e)) k.SetValue(name, value, RegistryValueKind.DWord);
            /* 1.7.3.51: the preset names, for the same reason as the voice clean-up's (see WriteParams). */
            k.SetValue("EqPreset", (int)e.Eq, RegistryValueKind.DWord);
            k.SetValue("CompPreset", (int)e.Comp, RegistryValueKind.DWord);
            k.SetValue("SBoostPreset", (int)e.SBoost, RegistryValueKind.DWord);
            k.SetValue("SavedUnix", Stamp(), RegistryValueKind.DWord);
        }
        bool ok = WriteToKey(ParamsPath, W);
        if (profileGuid != null) ok &= WriteToKey(ProfilePath(profileGuid), W);
        return ok;
    }

    /// <summary>1.7.3.51: now, in Unix seconds, as a DWORD, written next to the values in a microphone's profile. Since
    /// 1.7.3.53 it is information only: which profile to load is decided by which microphone the app's settings belong to
    /// (ProfileMap.LoadProfile), because every save of the app's settings moves this stamp.</summary>
    static int Stamp() => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Mono mix-down inside the APO. Weights come from the mono mode (Best quality uses its weights, without its delay: a guess that is close, not identical).</summary>
    public static bool WriteMono(bool on, MonoMode mode, BestParams best, int gainPercent, string? profileGuid = null)
    {
        var (l, r) = MonoMixer.Factors(mode, best);
        void W(RegistryKey k)
        {
            k.SetValue("MonoOn", on ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("MonoWeightLeftX1000", (int)Math.Round(l * 1000), RegistryValueKind.DWord);
            k.SetValue("MonoWeightRightX1000", (int)Math.Round(r * 1000), RegistryValueKind.DWord);
            // 1.7.3.30: the volume, which the own mic filter never applied: the slider reached the cable path only.
            k.SetValue("GainPercent", gainPercent, RegistryValueKind.DWord);
        }
        bool ok = WriteToKey(ParamsPath, W);
        if (profileGuid != null) ok &= WriteToKey(ProfilePath(profileGuid), W);
        return ok;
    }

    /// <summary>1.7.3.22: the mains hum stage, in the filter's own names. Same two keys as the other parameters: the
    /// microphone's profile and the global key the filter falls back to. 1.7.3.25: the filter cancels the hum
    /// adaptively, and these are still the two values it reads: on, and which mains frequency.</summary>
    public static bool WriteHum(bool on, int baseHz, string? profileGuid = null)
    {
        int b = baseHz == 50 ? 50 : 60;
        void W(RegistryKey k)
        {
            k.SetValue("HumOn", on ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("HumBase", b, RegistryValueKind.DWord);
        }
        bool ok = WriteToKey(ParamsPath, W);
        if (profileGuid != null) ok &= WriteToKey(ProfilePath(profileGuid), W);
        return ok;
    }

    /// <summary>1.7.3.49: the neural noise suppressor, the voice clean-up's other noise mode. Same two keys as the other
    /// parameters: the microphone's profile and the global key the filter falls back to. Off, the filter uses the
    /// spectral reducer and sounds exactly as it did before this build.</summary>
    public static bool WriteNeural(bool on, int mixPercent, string? profileGuid = null)
    {
        void W(RegistryKey k)
        {
            k.SetValue("NeuralNoise", on ? 1 : 0, RegistryValueKind.DWord);
            /* 1.7.3.51: the wet/dry mix (percent of the original signal mixed back). 0 is the model alone. */
            k.SetValue("NeuralMix", VoiceParams.NeuralMixClamped(mixPercent), RegistryValueKind.DWord);
            k.SetValue("SavedUnix", Stamp(), RegistryValueKind.DWord);
        }
        bool ok = WriteToKey(ParamsPath, W);
        if (profileGuid != null) ok &= WriteToKey(ProfilePath(profileGuid), W);
        return ok;
    }

    /// <summary>1.7.3.22: which build of MicTuneAPO.dll the audio service actually loaded, as it writes it at start.
    /// Empty when the filter has never run, which is also worth knowing.</summary>
    public static string LoadedFilterVersion()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(ParamsPath);
            return k?.GetValue("FilterVersion") as string ?? "";
        }
        catch { return ""; }
    }

    /// <summary>The clean-up settings the APO applies, read by MicTuneAPO.dll when the audio engine starts.</summary>
    public static bool WriteParams(VoiceParams p, string? profileGuid = null)
    {
        void W(RegistryKey k)
        {
            k.SetValue("On", p.On ? 1 : 0, RegistryValueKind.DWord);
            /* 1.7.3.51: which preset these values came from. Without it a microphone switch had to guess, and it always
               guessed Custom, so every named preset came back as Custom. */
            k.SetValue("Preset", (int)p.Preset, RegistryValueKind.DWord);
            k.SetValue("SavedUnix", Stamp(), RegistryValueKind.DWord);
            k.SetValue("HighpassHz", p.HighPassHz, RegistryValueKind.DWord);
            k.SetValue("NoiseDbX10", (int)Math.Round(p.NoiseReductionDb * 10), RegistryValueKind.DWord);
            k.SetValue("GateOn", p.GateOn ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("GateDbX10", (int)Math.Round(p.GateDb * 10), RegistryValueKind.DWord);
            k.SetValue("GateRangeDbX10", (int)Math.Round(p.GateRangeDb * 10), RegistryValueKind.DWord);
            k.SetValue("Declick", p.DeClick ? 1 : 0, RegistryValueKind.DWord);
            // 1.7.3.29: the limiter switch. Until this build the filter worked it out from the equalizer and the
            // compressor, so unticking this row changed nothing on the own mic filter. Absent, the old rule still applies.
            k.SetValue("LimitOn", p.Limiter ? 1 : 0, RegistryValueKind.DWord);
        }
        bool ok = WriteToKey(ParamsPath, W);
        if (profileGuid != null) ok &= WriteToKey(ProfilePath(profileGuid), W);
        return ok;
    }

    // ---------- elevated workers (run in the helper copy started by ApoSetup.RunElevated) ----------

    static string RecoveryFolder => Path.Combine(AppContext.BaseDirectory, "recovery");
    static string BackupFile => Path.Combine(RecoveryFolder, "backup-FxProperties.reg");
    static string BackupFileFor(string endpointGuid) => Path.Combine(RecoveryFolder, BackupName(endpointGuid));
    const string DefaultProcessingMode = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}";
    const string ProcessingModesSfx = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},5";
    const string DisableEnhancements = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
    // IAudioProcessingObject, the interface Equalizer APO lists too (the DLL reports the same one).
    const string ApoInterface0 = "{FD7F2B29-24D0-4B5C-B177-592C39F9CA10}";

    static bool EndpointExists(string endpointGuid)
    {
        using var k = Registry.LocalMachine.OpenSubKey(EndpointKeyPath(endpointGuid));
        return k != null;
    }

    static bool FxPropertiesExists(string endpointGuid)
    {
        using var k = Registry.LocalMachine.OpenSubKey(FxPropertiesKeyPath(endpointGuid));
        return k != null;
    }

    // Windows keeps the microphone keys under TrustedInstaller. Like Equalizer APO, take ownership and give Administrators full control when a write is refused.
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    struct TokenPrivileges { public int Count; public long Luid; public int Attributes; }
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
    static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges tp, int len, IntPtr prev, IntPtr retLen);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);

    static void EnablePrivilege(string name)
    {
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x20 | 0x8, out IntPtr tok)) return;
        if (!LookupPrivilegeValue(null, name, out long luid)) return;
        var tp = new TokenPrivileges { Count = 1, Luid = luid, Attributes = 2 };
        AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
    }

    static void TakeOwnershipAndGrant(string subKeyPath)
    {
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        EnablePrivilege("SeTakeOwnershipPrivilege");
        EnablePrivilege("SeRestorePrivilege");
        using (var k = Registry.LocalMachine.OpenSubKey(subKeyPath, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.TakeOwnership))
        {
            if (k == null) throw new InvalidOperationException("Registry key not found: " + subKeyPath);
            var sec = new RegistrySecurity(); sec.SetOwner(admins);
            k.SetAccessControl(sec);
        }
        using (var k = Registry.LocalMachine.OpenSubKey(subKeyPath, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ChangePermissions | RegistryRights.ReadPermissions))
        {
            if (k == null) throw new InvalidOperationException("Registry key not found after taking ownership: " + subKeyPath);
            var sec = k.GetAccessControl();
            sec.AddAccessRule(new RegistryAccessRule(admins, RegistryRights.FullControl,
                InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
            k.SetAccessControl(sec);
        }
    }

    /// <summary>Run a registry write; if Windows refuses it, take ownership of the microphone's key and try once more.</summary>
    static void WithWritable(string endpointGuid, Action write)
    {
        try { write(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            TakeOwnershipAndGrant(EndpointKeyPath(endpointGuid));
            if (FxPropertiesExists(endpointGuid)) TakeOwnershipAndGrant(FxPropertiesKeyPath(endpointGuid));
            write();
        }
    }

    /// <summary>Install: attach the filter to the named microphones (comma-separated GUIDs, 1.5.8). A microphone that already has the
    /// filter is kept as it is, with its original backup. On the very first install the COM registration, the audio-service setting and
    /// safe mode are set up; adding a second microphone later only backs up and attaches that microphone.</summary>
    public static int ElevatedInstall(string endpointGuids, VoiceParams p, string errFile)
    {
        try
        {
            string dll = Path.Combine(AppContext.BaseDirectory, DllFileName);
            if (!File.Exists(dll)) return Fail(errFile, DllFileName + " is missing here: " + dll);
            var requested = SplitGuids(endpointGuids);
            if (requested.Length == 0) return Fail(errFile, "No microphone was named. Nothing was changed.");
            foreach (string g in requested)
            {
                if (!EndpointExists(g))
                    return Fail(errFile, "Windows has no microphone entry named " + Braced(g) + " (HKLM\\" + EndpointKeyPath(g) + "). Nothing was changed. Is this a microphone, and is it plugged in?");
                if (EndpointHasEqualizerApo(g))
                    return Fail(errFile, "Equalizer APO is attached to microphone " + Braced(g) + ". SoundSetup did not touch it. Remove Equalizer APO from this microphone in its own Configurator first.");
            }
            var installed = InstalledEndpoints().ToList();
            // new microphones, and installed ones that lost the filter or have Windows' Audio enhancements off (1.6.2: they are attached again)
            var add = requested.Where(g => !installed.Contains(g) || NeedsAttach(g)).ToList();
            if (add.Count == 0) return 0; // every named microphone already has the filter
            bool fresh = installed.Count == 0;

            Directory.CreateDirectory(RecoveryFolder);
            // remember DisableProtectedAudioDG as it was (first install only; it may not exist), so remove and recovery.bat can put it back
            if (fresh)
            {
                object? priorObj;
                using (var ak = Registry.LocalMachine.OpenSubKey(AudioKeyPath)) priorObj = ak?.GetValue("DisableProtectedAudioDG");
                int? prior = priorObj is int pv ? pv : null;
                using (var k = Registry.LocalMachine.CreateSubKey(ApoSetup.RegPath))
                    k.SetValue("OwnApoPriorAudioDg", PriorAudioDgText(prior));
            }
            // 1. byte-exact backup of every new endpoint's FxProperties, BEFORE any change (a microphone with no FxProperties key has nothing to back up)
            var hadFxMap = new Dictionary<string, bool>();
            foreach (var (g, hadFx) in installed.Select(g => (g, HadFxOf(g)))) hadFxMap[g] = hadFx;
            foreach (string g in add)
            {
                // only Audio enhancements was switched off: the filter is still attached, the original backup stays as it is
                if (installed.Contains(g) && IsInstalledOn(g)) continue;
                bool hadFx = FxPropertiesExists(g);
                hadFxMap[g] = hadFx;
                if (hadFx)
                {
                    var (rc, text) = RunTool("reg.exe", "export \"HKLM\\" + FxPropertiesKeyPath(g) + "\" \"" + BackupFileFor(g) + "\" /y");
                    if (rc != 0 || !File.Exists(BackupFileFor(g)))
                        return Fail(errFile, "Could not save the backup of microphone " + Braced(g) + ", so nothing was changed. reg.exe export exit code " + rc + ": " + text + " File: " + BackupFileFor(g));
                }
            }
            int? priorForBat = null;
            using (var k0 = Registry.LocalMachine.OpenSubKey(ApoSetup.RegPath))
                if (int.TryParse(k0?.GetValue("OwnApoPriorAudioDg") as string, out int pv0)) priorForBat = pv0;
            File.WriteAllText(Path.Combine(RecoveryFolder, "recovery.bat"),
                RecoveryBatText(installed.Union(add).Select(g => (g, hadFxMap[g])).ToList(), priorForBat));
            File.WriteAllText(Path.Combine(RecoveryFolder, "own-key.ps1"), OwnKeyPs1Text);

            if (fresh)
            {
                // 2. COM registration (own CLSID, never Equalizer APO's) plus the APO properties Windows reads from the registry
                using (var k = Registry.ClassesRoot.CreateSubKey(@"CLSID\" + ClsidText)) k.SetValue("", FriendlyName);
                using (var k = Registry.ClassesRoot.CreateSubKey(@"CLSID\" + ClsidText + @"\InprocServer32"))
                { k.SetValue("", dll); k.SetValue("ThreadingModel", "Both"); }
                using (var k = Registry.ClassesRoot.CreateSubKey(@"AudioEngine\AudioProcessingObjects\" + ClsidText))
                {
                    k.SetValue("FriendlyName", FriendlyName);
                    k.SetValue("Copyright", "Copyright (c) 2026 JC Fries Studio. All rights reserved.");
                    k.SetValue("MajorVersion", 1, RegistryValueKind.DWord);
                    k.SetValue("MinorVersion", 4, RegistryValueKind.DWord);
                    k.SetValue("Flags", 0xD, RegistryValueKind.DWord); // in place, frames per second and bits per sample must match
                    k.SetValue("MinInputConnections", 1, RegistryValueKind.DWord);
                    k.SetValue("MaxInputConnections", 1, RegistryValueKind.DWord);
                    k.SetValue("MinOutputConnections", 1, RegistryValueKind.DWord);
                    k.SetValue("MaxOutputConnections", 1, RegistryValueKind.DWord);
                    k.SetValue("MaxInstances", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord); // unlimited, as RegisterAPO writes it for Equalizer APO too
                    k.SetValue("NumAPOInterfaces", 1, RegistryValueKind.DWord);
                    k.SetValue("APOInterface0", ApoInterface0);
                }
                // 3. let an unsigned APO load in audiodg (weakens protected audio paths; the user was told)
                using (var k = Registry.LocalMachine.CreateSubKey(AudioKeyPath)) k.SetValue("DisableProtectedAudioDG", 1, RegistryValueKind.DWord);
                // 4. settings key: start in safe mode (sound untouched) until the user turns it off in the app;
                //    relax the key's permissions so safe mode, the active microphone and the profiles work without an admin prompt each time
                using (var k = Registry.LocalMachine.CreateSubKey(ParamsPath))
                {
                    var sec = k.GetAccessControl();
                    sec.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                        RegistryRights.FullControl, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                    k.SetAccessControl(sec);
                }
                // the filter's own log folder: the audio service (LocalService) must be able to write apo-load.log there
                try
                {
                    string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MicTune");
                    var di = Directory.CreateDirectory(logDir);
                    var ds = di.GetAccessControl();
                    ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Modify,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                    di.SetAccessControl(ds);
                }
                catch { /* only diagnostics: never fail the install for the log folder */ }
                WriteParams(p);
                SetSafeMode(true);
            }
            // 5. attach to each new microphone's SFX slot (the keys belong to TrustedInstaller, so ownership may be needed)
            foreach (string g in add)
            {
                WithWritable(g, () =>
                {
                    using var k = Registry.LocalMachine.CreateSubKey(FxPropertiesKeyPath(g));
                    k.SetValue(SfxSlotValue, ClsidText);
                    if (k.GetValue(ProcessingModesSfx) == null) k.SetValue(ProcessingModesSfx, new[] { DefaultProcessingMode }, RegistryValueKind.MultiString);
                    k.DeleteValue(DisableEnhancements, throwOnMissingValue: false); // force-enable enhancements, as Equalizer APO does
                });
                using (var k = Registry.LocalMachine.CreateSubKey(ApoSetup.RegPath)) k.SetValue(HadFxValueName(g), hadFxMap[g] ? 1 : 0, RegistryValueKind.DWord);
            }
            using (var k = Registry.LocalMachine.CreateSubKey(ApoSetup.RegPath))
                k.SetValue("OwnApoEndpoint", string.Join(",", installed.Union(add)));
            RestartAudio();
            return 0;
        }
        catch (Exception ex)
        {
            return Fail(errFile, ex.GetType().Name + ": " + ex.Message + " If the sound acts up, run recovery\\recovery.bat (next to SoundSetup.exe) as administrator.");
        }
    }

    /// <summary>The remembered had-FxProperties flag for an installed endpoint (legacy single-endpoint installs fall back to OwnApoHadFx).</summary>
    static bool HadFxOf(string guid)
    {
        using var k = Registry.LocalMachine.OpenSubKey(ApoSetup.RegPath);
        if (k?.GetValue(HadFxValueName(guid)) is int v) return v != 0;
        return k?.GetValue("OwnApoHadFx") is not int l || l != 0;
    }

    public static int ElevatedRemove(string errFile)
    {
        try
        {
            var guids = InstalledEndpoints();
            if (guids.Length == 0) return 0; // nothing recorded: nothing to do
            string ownNote = "";
            // Windows may have reset the owner of the microphone keys after the audio service restart: take it again before touching them.
            foreach (string g in guids)
            {
                try { TakeOwnershipAndGrant(EndpointKeyPath(g)); if (FxPropertiesExists(g)) TakeOwnershipAndGrant(FxPropertiesKeyPath(g)); }
                catch (Exception ex) { ownNote = " (taking ownership of a key said: " + ex.Message + ")"; }
            }
            foreach (string g in guids)
            {
                bool hadFx = HadFxOf(g);
                // the per-microphone backup (1.5.8), or the 1.5.7-and-older single backup file
                string? backup = File.Exists(BackupFileFor(g)) ? BackupFileFor(g) : (File.Exists(BackupFile) ? BackupFile : null);
                if (hadFx && backup == null)
                    return Fail(errFile, "The backup file for microphone " + Braced(g) + " is missing (" + BackupFileFor(g) + "), so the microphone cannot be restored byte for byte. The install marker was kept. Nothing was removed.");
                Step("delete the filter settings of microphone " + Braced(g), () => DeleteFx(g));
                if (hadFx)
                {
                    var (rc, text) = RunTool("reg.exe", "import \"" + backup + "\"");
                    if (rc != 0)
                        return Fail(errFile, "Could not restore the microphone settings from the backup (reg.exe import exit code " + rc + ": " + text + "). The install marker was kept." + ownNote + " Run recovery\\recovery.bat as administrator.");
                }
            }
            Step("remove the filter registration", () => { Registry.ClassesRoot.DeleteSubKeyTree(@"CLSID\" + ClsidText, throwOnMissingSubKey: false); Registry.ClassesRoot.DeleteSubKeyTree(@"AudioEngine\AudioProcessingObjects\" + ClsidText, throwOnMissingSubKey: false); });

            // put DisableProtectedAudioDG back the way it was (absent stays absent)
            string? prior;
            using (var k = Registry.LocalMachine.OpenSubKey(ApoSetup.RegPath)) prior = k?.GetValue("OwnApoPriorAudioDg") as string;
            if (prior != null) Step("put the audio service setting back", () =>
            {
                using var ak = Registry.LocalMachine.CreateSubKey(AudioKeyPath);
                if (int.TryParse(prior, out int pv)) ak.SetValue("DisableProtectedAudioDG", pv, RegistryValueKind.DWord);
                else ak.DeleteValue("DisableProtectedAudioDG", throwOnMissingValue: false);
            });

            using (var k = Registry.LocalMachine.CreateSubKey(ApoSetup.RegPath))
            {
                k.DeleteValue("OwnApoEndpoint", throwOnMissingValue: false);
                k.DeleteValue("OwnApoPriorAudioDg", throwOnMissingValue: false);
                k.DeleteValue("OwnApoHadFx", throwOnMissingValue: false);
                foreach (string g in guids) k.DeleteValue(HadFxValueName(g), throwOnMissingValue: false);
            }
            Step("delete SoundSetup's filter settings", () => Registry.LocalMachine.DeleteSubKeyTree(ParamsPath, throwOnMissingSubKey: false));
            RestartAudio();
            return 0;
        }
        catch (Exception ex)
        {
            return Fail(errFile, ex.GetType().Name + ": " + ex.Message + " Run recovery\\recovery.bat (next to SoundSetup.exe) as administrator instead.");
        }
    }

    /// <summary>Runs one step and says which step failed, so an error is never just "unauthorized".</summary>
    static void Step(string name, Action a)
    {
        try { a(); }
        catch (Exception ex) { throw new Exception("step \"" + name + "\": " + ex.GetType().Name + ": " + ex.Message, ex); }
    }

    static void TakeOwnershipTree(string subKeyPath)
    {
        TakeOwnershipAndGrant(subKeyPath);
        string[] kids;
        using (var k = Registry.LocalMachine.OpenSubKey(subKeyPath)) kids = k?.GetSubKeyNames() ?? new string[0];
        foreach (var kid in kids) TakeOwnershipTree(subKeyPath + "\\" + kid);
    }

    /// <summary>Deletes the microphone's FxProperties key: normal way, then after taking ownership of it and its subkeys, then with reg.exe. Names every failure.</summary>
    static void DeleteFx(string guid)
    {
        string path = FxPropertiesKeyPath(guid);
        var notes = new List<string>();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (attempt == 1) TakeOwnershipTree(EndpointKeyPath(guid));
                if (attempt == 1 && FxPropertiesExists(guid)) TakeOwnershipTree(path);
                if (attempt < 2) { Registry.LocalMachine.DeleteSubKeyTree(path, throwOnMissingSubKey: false); return; }
                var (rc, text) = RunTool("reg.exe", "delete \"HKLM\\" + path + "\" /f");
                if (rc == 0 || !FxPropertiesExists(guid)) return;
                notes.Add("reg.exe delete exit " + rc + ": " + text.Trim());
            }
            catch (Exception ex) { notes.Add((attempt == 0 ? "plain delete" : attempt == 1 ? "delete after taking ownership" : "reg.exe") + ": " + ex.GetType().Name + ": " + ex.Message); }
        }
        throw new Exception("could not delete HKLM\\" + path + ". " + string.Join(" | ", notes));
    }

    /// <summary>Elevated, run by Setup: rewrites recovery.bat and own-key.ps1 from the install marker, so an older recovery.bat is replaced by this version's.</summary>
    public static int ElevatedRefreshRecovery()
    {
        try
        {
            var guids = InstalledEndpoints();
            if (guids.Length == 0 || !Directory.Exists(RecoveryFolder)) return 0;
            string? prior = null;
            using (var k = Registry.LocalMachine.OpenSubKey(ApoSetup.RegPath)) prior = k?.GetValue("OwnApoPriorAudioDg") as string;
            File.WriteAllText(Path.Combine(RecoveryFolder, "recovery.bat"),
                RecoveryBatText(guids.Select(g => (g, HadFxOf(g))).ToList(), int.TryParse(prior, out int pv) ? pv : (int?)null));
            File.WriteAllText(Path.Combine(RecoveryFolder, "own-key.ps1"), OwnKeyPs1Text);
            return 0;
        }
        catch { return 1; }
    }

    /// <summary>1.7.3.15: the program moved to another folder (C:\Program Files\SoundSetup). The filter's COM
    /// registration still names the old copy, which is about to be cleared away, so point it at this copy. Nothing is
    /// touched when the filter was never installed, and nothing is written when it already names this copy.</summary>
    public static int ElevatedRepoint(string errFile)
    {
        try
        {
            string dll = Path.Combine(AppContext.BaseDirectory, DllFileName);
            if (!File.Exists(dll)) return Fail(errFile, DllFileName + " is missing here: " + dll);
            using var key = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + ClsidText + @"\InprocServer32", writable: true);
            if (key == null) return 0; // the filter was never installed: nothing to point anywhere
            string? was = key.GetValue("") as string;
            if (string.Equals(was, dll, StringComparison.OrdinalIgnoreCase)) return 0;
            key.SetValue("", dll);
            return 0;
        }
        catch (Exception ex)
        {
            return Fail(errFile, "Could not point the microphone filter at its new folder: " + ex.Message);
        }
    }

    static int Fail(string errFile, string message)
    {
        try { File.WriteAllText(errFile, message); } catch { }
        return 1;
    }

    static void RestartAudio()
    {
        // audiodg picks up APO and FxProperties changes only when the audio service restarts (a full restart of Windows is safest).
        try { RunTool("net.exe", "stop audiosrv /y"); } catch { }
        try { RunTool("net.exe", "start audiosrv"); } catch { }
    }

    /// <summary>Run a tool and return its exit code and what it printed (so an error shows the real reason).</summary>
    static (int code, string text) RunTool(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi);
        if (p == null) return (-1, "could not start " + exe);
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(15000)) return (-2, "timed out " + o.Trim());
        return (p.ExitCode, o.Trim().Replace("\r", " ").Replace("\n", " "));
    }
}
