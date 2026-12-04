// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

public sealed class SuperIoModule : IPawnSensorModule
{
    private readonly Func<ISuperIoBus?> _openBus;
    private readonly BoardIdentity _board;
    private readonly bool _useMutex;
    private readonly List<(ISuperIoBus Bus, NuvotonReader? Nuvoton, IteReader? Ite, WinbondReader? Winbond, FintekReader? Fintek)> _devices = [];
    private readonly Dictionary<string, double?> _activated = new(StringComparer.Ordinal);
    private HardwareDto? _snapshot;

    public SuperIoModule() : this(() => PawnIoModule.TryLoad("LpcIO") is { } pawn ? new PawnSuperIoBus(pawn) : null, HostInfo.Board, true) { }

    public SuperIoModule(Func<ISuperIoBus?> openBus, BoardIdentity board, bool useMutex = false)
    {
        _openBus = openBus;
        _board = board;
        _useMutex = useMutex;
    }

    public string Id => "superio";

    public bool TryOpen()
    {
        Dispose();
        using var gate = _useMutex ? new SuperIoBusMutex(100) : null;
        if (gate is { Acquired: false }) return false;
        for (int slot = 0; slot < 2; slot++)
        {
            ISuperIoBus? bus = null;
            try
            {
                bus = _openBus();
                if (bus is null) break;
                var device = SuperIoDetector.Detect(bus, slot, _board);
                if (device is not null)
                    _devices.Add((bus, new NuvotonReader(bus, device), null, null, null));
                else
                {
                    var (winbond, fintek) = WinbondFintekDetector.Detect(bus, slot);
                    if (winbond is not null)
                        _devices.Add((bus, null, null, new WinbondReader(bus, winbond), null));
                    else if (fintek is not null)
                        _devices.Add((bus, null, null, null, new FintekReader(bus, fintek)));
                    else if (IteDetector.Detect(bus, slot) is { } ite)
                        _devices.Add((bus, null, new IteReader(bus, ite), null, null));
                    else bus.Dispose();
                }
            }
            catch
            {
                bus?.Dispose();
            }
        }
        if (_devices.Count != 0) _snapshot = BuildSnapshot();
        return _devices.Count != 0;
    }

    public void Update()
    {
        using var gate = _useMutex ? new SuperIoBusMutex(10) : null;
        if (gate is { Acquired: false }) return;
        foreach (var (_, nuvoton, ite, winbond, fintek) in _devices)
        {
            nuvoton?.Update();
            ite?.Update();
            winbond?.Update();
            fintek?.Update();
        }
        _snapshot = BuildSnapshot();
    }

    public IReadOnlyList<HardwareDto> Snapshot() => _snapshot is null ? [] : [_snapshot];

    private HardwareDto? BuildSnapshot()
    {
        if (_devices.Count == 0) return null;
        string manufacturer = CanonicalManufacturer(_board.Manufacturer);
        string boardName = string.IsNullOrWhiteSpace(_board.Product) ? manufacturer :
            string.IsNullOrWhiteSpace(manufacturer) ? _board.Product : manufacturer + " " + _board.Product;
        var board = new HardwareDto { Identifier = "/motherboard", Type = "motherboard", Name = boardName };
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, nuvoton, ite, winbond, fintek) in _devices)
        {
            string chipId = nuvoton?.Device.Chip.Id ?? ite?.Device.Chip.Id ?? winbond?.Device.Chip.Id ?? fintek!.Device.Chip.Id;
            string chipName = nuvoton?.Device.Chip.Name ?? ite?.Device.Chip.Name ?? winbond?.Device.Chip.Name ?? fintek!.Device.Chip.Name;
            indices.TryGetValue(chipId, out int index);
            indices[chipId] = index + 1;
            string id = $"/lpc/{chipId}/{index}";
            var node = new HardwareDto { Identifier = id, Parent = "/motherboard", Type = "superio", Name = chipName };
            var layout = nuvoton is not null ? SuperIoLayout.For(nuvoton.Device.Chip, _board, index) :
                ite is not null ? SuperIoLayout.For(ite.Device.Chip, _board, index) :
                winbond is not null ? SuperIoLayout.For(winbond.Device.Chip, _board, index) :
                SuperIoLayout.For(fintek!.Device.Chip, _board, index);
            Append(node, "Control", layout.Controls, nuvoton?.Controls ?? ite?.Controls ?? winbond?.Controls ?? fintek!.Controls);
            Append(node, "Voltage", layout.Voltages, nuvoton?.Voltages ?? ite?.Voltages ?? winbond?.Voltages ?? fintek!.Voltages);
            Append(node, "Temperature", layout.Temperatures, nuvoton?.Temperatures ?? ite?.Temperatures ?? winbond?.Temperatures ?? fintek!.Temperatures);
            Append(node, "Fan", layout.Fans, nuvoton?.Fans ?? ite?.Fans ?? winbond?.Fans ?? fintek!.Fans);
            board.SubHardware.Add(node);
        }
        return board;
    }

    private static string CanonicalManufacturer(string name)
    {
        if (name.Equals("ASRock", StringComparison.OrdinalIgnoreCase)) return "ASRock";
        if (name.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase) || name.StartsWith("ASUS ", StringComparison.OrdinalIgnoreCase)) return "ASUS";
        if (name.StartsWith("Micro-Star International", StringComparison.OrdinalIgnoreCase) || name.Equals("MSI", StringComparison.OrdinalIgnoreCase)) return "MSI";
        if (name.StartsWith("Gigabyte", StringComparison.OrdinalIgnoreCase)) return "Gigabyte";
        if (name.StartsWith("Supermicro", StringComparison.OrdinalIgnoreCase)) return "Supermicro";
        return name;
    }

    private void Append(HardwareDto node, string type, IEnumerable<SuperIoChannel> channels, double?[] values)
    {
        foreach (var channel in channels)
        {
            if ((uint)channel.Index >= values.Length) continue;
            string id = $"{node.Identifier}/{type.ToLowerInvariant()}/{channel.Index}";
            double? raw = values[channel.Index];
            // LHM activates a Control during construction; all other channels need a valid first reading.
            double? value = type == "Voltage" && raw.HasValue ?
                raw + (raw - channel.Vf) * channel.Ri / channel.Rf : raw;
            if (!raw.HasValue)
            {
                if (type != "Control" && !_activated.TryGetValue(id, out value)) continue;
                if (type == "Control") _activated.TryGetValue(id, out value);
            }
            else _activated[id] = value;
            node.Sensors.Add(new SensorDto
            {
                Identifier = id,
                Parent = node.Identifier, Type = type, Name = channel.Name, Value = value
            });
        }
    }

    public void Dispose()
    {
        foreach (var (bus, _, _, _, _) in _devices) bus.Dispose();
        _devices.Clear();
        _activated.Clear();
        _snapshot = null;
    }
}
