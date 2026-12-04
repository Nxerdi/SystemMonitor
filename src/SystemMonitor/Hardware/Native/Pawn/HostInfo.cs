using System.Runtime.Intrinsics.X86;
using System.Text;
using Microsoft.Win32;

namespace SystemMonitor.Hardware.Native.Pawn;

/// <summary>Что за процессор (CPUID) и плата (SMBIOS-значения из реестра) — по этому модули решают, их ли это железо.</summary>
public sealed record CpuIdentity(string Vendor, string Brand, int Family, int Model, int Stepping, int LogicalProcessors)
{
    public bool IsIntel => Vendor == "GenuineIntel";
    public bool IsAmd => Vendor == "AuthenticAMD";
}

public sealed record BoardIdentity(string Manufacturer, string Product, string SystemManufacturer, string SystemProduct);

public static class HostInfo
{
    private static readonly Lazy<CpuIdentity> CpuLazy = new(ReadCpu);
    private static readonly Lazy<BoardIdentity> BoardLazy = new(ReadBoard);

    public static CpuIdentity Cpu => CpuLazy.Value;
    public static BoardIdentity Board => BoardLazy.Value;

    private static CpuIdentity ReadCpu()
    {
        if (!X86Base.IsSupported)
            return new CpuIdentity("", "", 0, 0, 0, Environment.ProcessorCount);

        var leaf0 = X86Base.CpuId(0, 0);
        var vendor = Ascii(leaf0.Ebx, leaf0.Edx, leaf0.Ecx);

        var leaf1 = X86Base.CpuId(1, 0);
        var baseFamily = (leaf1.Eax >> 8) & 0xF;
        var baseModel = (leaf1.Eax >> 4) & 0xF;
        var family = (int)(baseFamily == 0xF ? baseFamily + ((leaf1.Eax >> 20) & 0xFF) : baseFamily);
        var model = (int)(baseFamily is 0x6 or 0xF ? baseModel | (((leaf1.Eax >> 16) & 0xF) << 4) : baseModel);
        var stepping = (int)(leaf1.Eax & 0xF);

        var brand = "";
        if ((uint)X86Base.CpuId(unchecked((int)0x80000000), 0).Eax >= 0x80000004)
        {
            var sb = new StringBuilder();
            for (var leaf = 0x80000002; leaf <= 0x80000004; leaf++)
            {
                var r = X86Base.CpuId(unchecked((int)leaf), 0);
                sb.Append(Ascii(r.Eax, r.Ebx, r.Ecx, r.Edx));
            }
            brand = sb.ToString().Trim('\0', ' ');
        }

        return new CpuIdentity(vendor, brand, family, model, stepping, Environment.ProcessorCount);
    }

    private static BoardIdentity ReadBoard()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        string V(string name) => (key?.GetValue(name) as string)?.Trim() ?? "";
        return new BoardIdentity(V("BaseBoardManufacturer"), V("BaseBoardProduct"), V("SystemManufacturer"), V("SystemProductName"));
    }

    private static string Ascii(params int[] registers)
    {
        var bytes = new List<byte>();
        foreach (var r in registers) bytes.AddRange(BitConverter.GetBytes(r));
        return Encoding.ASCII.GetString(bytes.ToArray()).TrimEnd('\0');
    }
}
