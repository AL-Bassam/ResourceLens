using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>The battery at one moment, as shown live and stored with each sample (all null on a PC without one).</summary>
/// <param name="Percent">Charge, 0-100.</param>
/// <param name="State">0 = on battery, 1 = plugged in (not charging), 2 = plugged in and charging.</param>
/// <param name="RateMw">Power flowing into (+) or out of (-) the battery in milliwatts; null when the battery does not report it.</param>
public sealed record BatteryReading(double? Percent, int? State, int? RateMw);

/// <summary>
/// Battery charge and power from the power manager's own cached state: GetSystemPowerStatus (the percentage Windows
/// shows) and CallNtPowerInformation(SystemBatteryState) (charging / discharging and the rate). Both are documented,
/// need no rights, and read what Windows already keeps; no battery device is opened and no IOCTL is sent from here.
/// </summary>
internal static class Battery
{
    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_BATTERY_STATE
    {
        public byte AcOnLine, BatteryPresent, Charging, Discharging;
        public byte Spare1, Spare2, Spare3, Tag;
        public uint MaxCapacity, RemainingCapacity;
        public int Rate; // DWORD in the header; documented as signed (charging > 0), 0x80000000 = unknown
        public uint EstimatedTime, DefaultAlert1, DefaultAlert2;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    [DllImport("powrprof.dll")]
    static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputSize, out SYSTEM_BATTERY_STATE output, uint outputSize);

    const int SystemBatteryState = 5;
    const int UnknownRate = unchecked((int)0x80000000); // BATTERY_UNKNOWN_RATE

    /// <summary>The battery now, or null when the PC has none (or Windows cannot say).</summary>
    public static BatteryReading? Read()
    {
        if (!GetSystemPowerStatus(out var st) || (st.BatteryFlag & 128) != 0 || st.BatteryFlag == 255) return null;
        SYSTEM_BATTERY_STATE bs = default;
        bool haveState = CallNtPowerInformation(SystemBatteryState, IntPtr.Zero, 0, out bs, (uint)Marshal.SizeOf<SYSTEM_BATTERY_STATE>()) == 0 && bs.BatteryPresent != 0;
        return From(st.ACLineStatus, st.BatteryFlag, st.BatteryLifePercent,
            haveState, bs.AcOnLine != 0, bs.Charging != 0, bs.MaxCapacity, bs.RemainingCapacity, bs.Rate);
    }

    /// <summary>The decision itself, apart from the system calls (tested in --selftest with made-up values).</summary>
    internal static BatteryReading From(byte acLine, byte flag, byte lifePercent, bool haveState, bool acOnLine, bool charging,
        uint maxCapacity, uint remaining, int rate)
    {
        double? pct = lifePercent <= 100 ? lifePercent
            : haveState && maxCapacity > 0 ? Math.Round(Math.Min(100.0, remaining * 100.0 / maxCapacity), 1) : null;
        bool? ac = acLine == 1 ? true : acLine == 0 ? false : haveState ? acOnLine : null;
        bool isCharging = (flag & 8) != 0 || (haveState && charging);
        int? state = ac is null ? null : ac.Value ? (isCharging ? 2 : 1) : 0;
        // The rate is in mW only when capacities are in mWh; a battery that reports relative capacity (<= 100) has no
        // meaningful rate here.
        int? mw = haveState && rate != UnknownRate && maxCapacity > 100 && Math.Abs((long)rate) < 1_000_000 ? rate : null;
        return new BatteryReading(pct, state, mw);
    }
}
