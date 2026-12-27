namespace SoundSetup;

/// <summary>
/// 1.7.3.51: how a microphone's own profile is read back, in one place so the tests can drive it without a registry.
///
/// The profile stored values and an on/off bit but not which preset they came from, so LoadProfile had to rebuild the
/// preset and always said Custom (or Off), even when the values were untouched: switching microphone turned every
/// named preset into Custom. 1.7.3.51 writes the preset names into the profile next to the values, and reads them back
/// here. A profile from an older build has no name, and then the old rule still applies: on means Custom, off means Off.
/// </summary>
public static class ProfileMap
{
    /// <summary>The voice clean-up preset: the stored name when it is a real one, else the old on/off rule.</summary>
    public static VoicePreset Voice(int? preset, int onBit) =>
        preset is int v && Enum.IsDefined(typeof(VoicePreset), v) ? (VoicePreset)v : (onBit == 1 ? VoicePreset.Custom : VoicePreset.Off);

    /// <summary>The equalizer preset: the stored name when it is a real one, else on means Custom and off means Natural.</summary>
    public static EqPreset Eq(int? preset, int onBit) =>
        preset is int v && Enum.IsDefined(typeof(EqPreset), v) ? (EqPreset)v : (onBit == 1 ? EqPreset.Custom : EqPreset.Natural);

    /// <summary>The compressor preset: the stored name when it is a real one, else on means Custom and off means Off.</summary>
    public static CompPreset Comp(int? preset, int onBit) =>
        preset is int v && Enum.IsDefined(typeof(CompPreset), v) ? (CompPreset)v : (onBit == 1 ? CompPreset.Custom : CompPreset.Off);

    /// <summary>The S-boost preset: the stored name when it is a real one, else on means Custom and off means Off.</summary>
    public static SBoostPreset SBoost(int? preset, int onBit) =>
        preset is int v && Enum.IsDefined(typeof(SBoostPreset), v) ? (SBoostPreset)v : (onBit == 1 ? SBoostPreset.Custom : SBoostPreset.Off);

    /// <summary>
    /// 1.7.3.52: whether a microphone's profile is to be loaded. The app's settings belong to one microphone
    /// (Settings.DeviceId): switching back to that one keeps them, switching to another one loads its own profile when
    /// it has one. A timestamp cannot decide this, because every save of the app's settings stamps it to now, including
    /// the save that runs immediately before the comparison, so a "newer wins" test is never true.
    /// </summary>
    public static bool LoadProfile(bool settingsBelongToThisMic, bool profileExists) => !settingsBelongToThisMic && profileExists;
}
